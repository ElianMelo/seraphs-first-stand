using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = Unity.Mathematics.Random;

// Data-oriented angel host. Every angel is a struct in a fixed slot array, simulated by Burst
// jobs and drawn with GPU instancing; there are no per-angel GameObjects.
// Slots are reused, so outside code refers to an angel through an AngelHandle (slot + generation).
[DefaultExecutionOrder(-100)]
public class AngelSwarm : MonoBehaviour
{
    public static AngelSwarm Instance { get; private set; }
    public static event Action<Vector3> OnAnyKilled;

    public const int StateFree = 0, StateDescending = 1, StateApproaching = 2, StateAttacking = 3;

    [Header("Capacity")]
    public int capacity = 640;

    [Header("Visual")]
    [Tooltip("Prefab whose renderers are baked into instanced meshes (skinned meshes are baked in their bind pose).")]
    public GameObject visualPrefab;
    public bool castShadows;
    [Tooltip("Angels farther than this from the camera draw low-poly proxies for their heavy meshes.")]
    public float lodDistance = 45f;
    [Tooltip("Meshes with more indices than this get a low-poly ring proxy for the far LOD.")]
    public int heavyMeshIndices = 30000;

    [Header("Health")]
    public float maxHealth = 5f;

    [Header("Movement")]
    public float descendSpeed = 2.5f;
    public float glideSpeed = 3.5f;
    public float moveSpeed = 6f;
    public float turnSpeed = 4f;
    public Vector2 hoverHeightRange = new(10f, 28f);
    public float attackRange = 34f;
    [Tooltip("Each angel holds at attackRange times a random value in this range, so the host layers in depth.")]
    public Vector2 attackRangeScale = new(0.8f, 2.2f);
    public float orbitSpeed = 2f;
    public float separationRadius = 5f;
    public float bobAmplitude = 0.4f;
    public float bobFrequency = 1.3f;

    [Header("Attack")]
    public float fireInterval = 4f;
    public float firstShotDelay = 0.8f;
    public float aimSpread = 4f;

    [Header("Death")]
    public GameObject deathVfxPrefab;
    public float deathVfxScale = 2.5f;
    public int maxDeathVfx = 24;

    public struct Angel
    {
        public float3 position;
        public quaternion rotation;
        public float health;
        public float hoverHeight;
        public float fireTimer;
        public float orbitDir;
        public float bobPhase;
        public float glideSlope;
        public float range;
        public int state;
        public int generation;
    }

    public struct FireRequest
    {
        public float3 origin;
        public float3 target;
    }

    public int AliveCount { get; private set; }
    public int Capacity => capacity;
    public float Radius { get; private set; } = 1.5f;
    public NativeArray<Angel> Angels => angels;
    public NativeParallelMultiHashMap<int, int> Grid => grid;
    public float CellSize => cellSize;
    public float3 AimOffset => aimOffset;
    public NativeQueue<FireRequest> FireRequests => fireRequests;

    private NativeArray<Angel> angels;
    private NativeArray<float3> positionSnapshot;
    private NativeParallelMultiHashMap<int, int> grid;
    private NativeQueue<FireRequest> fireRequests;
    private NativeArray<float4x4> partMatrices;
    private NativeArray<int> partCounts;
    private NativeArray<int> partLods;
    private readonly Stack<int> freeSlots = new();

    private struct Part
    {
        public Mesh mesh;
        public int submesh;
        public Material material;
        public float4x4 local;
        public int lod; // LodAll, LodNear or LodFar
    }
    private const int LodAll = 0, LodNear = 1, LodFar = 2;
    private readonly List<Mesh> proxyMeshes = new();
    private Part[] parts = Array.Empty<Part>();
    private NativeArray<float4x4> partLocals;
    private float3 aimOffset = new(0f, 1.5f, 0f);
    private float3 muzzleOffset = new(0f, 1.5f, 1.5f);
    private float cellSize;
    private uint frameSeed = 1;
    private VfxPool deathPool;

    private void Awake()
    {
        Instance = this;
        angels = new NativeArray<Angel>(capacity, Allocator.Persistent);
        positionSnapshot = new NativeArray<float3>(capacity, Allocator.Persistent);
        grid = new NativeParallelMultiHashMap<int, int>(capacity, Allocator.Persistent);
        fireRequests = new NativeQueue<FireRequest>(Allocator.Persistent);
        for (int i = capacity - 1; i >= 0; i--) freeSlots.Push(i);
        cellSize = Mathf.Max(separationRadius, 4f);
        BuildVisual();
        partMatrices = new NativeArray<float4x4>(capacity * Mathf.Max(1, parts.Length), Allocator.Persistent);
        deathPool = new VfxPool(deathVfxPrefab, maxDeathVfx, 3f, transform);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (angels.IsCreated) angels.Dispose();
        if (positionSnapshot.IsCreated) positionSnapshot.Dispose();
        if (grid.IsCreated) grid.Dispose();
        if (fireRequests.IsCreated) fireRequests.Dispose();
        if (partMatrices.IsCreated) partMatrices.Dispose();
        if (partLocals.IsCreated) partLocals.Dispose();
        if (partCounts.IsCreated) partCounts.Dispose();
        if (partLods.IsCreated) partLods.Dispose();
        foreach (var m in proxyMeshes) Destroy(m);
        foreach (var p in parts) if (p.material) Destroy(p.material);
    }

    // ------------------------------------------------------------------ visual baking

    private void BuildVisual()
    {
        if (!visualPrefab)
        {
            partLocals = new NativeArray<float4x4>(0, Allocator.Persistent);
            partLods = new NativeArray<int>(0, Allocator.Persistent);
            partCounts = new NativeArray<int>(0, Allocator.Persistent);
            return;
        }

        // Instantiated under an inactive holder so no prefab scripts wake up.
        var holder = new GameObject("AngelVisualBake");
        holder.SetActive(false);
        var inst = Instantiate(visualPrefab, holder.transform);
        inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Matrix4x4 toRoot = inst.transform.worldToLocalMatrix;

        var list = new List<Part>();
        var matCache = new Dictionary<Material, Material>();
        Bounds bounds = default;
        bool hasBounds = false;

        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh;
            Matrix4x4 local;
            if (r is SkinnedMeshRenderer smr && smr.sharedMesh)
            {
                mesh = new Mesh { name = smr.sharedMesh.name + "_Baked" };
                smr.BakeMesh(mesh, true);
                local = toRoot * Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
            }
            else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh)
            {
                mesh = mf.sharedMesh;
                local = toRoot * r.transform.localToWorldMatrix;
            }
            else continue;

            long indices = 0;
            int mainSub = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                long n = mesh.GetIndexCount(s);
                indices += n;
                if (n > mesh.GetIndexCount(mainSub)) mainSub = s;
            }
            bool heavy = indices > heavyMeshIndices;

            var mats = r.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
            {
                if (!mats[s]) continue;
                list.Add(new Part { mesh = mesh, submesh = s, material = InstancedCopy(mats[s], matCache), local = local, lod = heavy ? LodNear : LodAll });
            }
            if (heavy && mainSub < mats.Length && mats[mainSub])
            {
                var proxy = RingProxy(mesh.bounds);
                proxyMeshes.Add(proxy);
                list.Add(new Part { mesh = proxy, submesh = 0, material = InstancedCopy(mats[mainSub], matCache), local = local, lod = LodFar });
            }

            Bounds wb = TransformBounds(mesh.bounds, local);
            if (hasBounds) bounds.Encapsulate(wb); else { bounds = wb; hasBounds = true; }
        }

        var col = inst.GetComponentInChildren<Collider>(true);
        if (col)
        {
            // Collider bounds are only valid on active objects, so compute from its local shape.
            Bounds cb = col switch
            {
                CapsuleCollider c => new Bounds(c.center, CapsuleSize(c)),
                SphereCollider s => new Bounds(s.center, Vector3.one * s.radius * 2f),
                BoxCollider b => new Bounds(b.center, b.size),
                _ => bounds
            };
            if (col is not MeshCollider) cb = TransformBounds(cb, toRoot * col.transform.localToWorldMatrix);
            bounds = cb;
            hasBounds = true;
        }
        if (hasBounds)
        {
            aimOffset = bounds.center;
            Radius = Mathf.Max(0.5f, bounds.extents.y);
        }

        var muzzle = inst.transform.Find("Muzzle") ?? FindDeep(inst.transform, "Muzzle");
        muzzleOffset = muzzle ? (float3)toRoot.MultiplyPoint3x4(muzzle.position) : aimOffset + new float3(0f, 0f, 1.5f);

        parts = list.ToArray();
        partLocals = new NativeArray<float4x4>(parts.Length, Allocator.Persistent);
        partLods = new NativeArray<int>(parts.Length, Allocator.Persistent);
        partCounts = new NativeArray<int>(parts.Length, Allocator.Persistent);
        for (int i = 0; i < parts.Length; i++)
        {
            partLocals[i] = parts[i].local;
            partLods[i] = parts[i].lod;
        }
        Destroy(holder);
    }

    private static Material InstancedCopy(Material source, Dictionary<Material, Material> cache)
    {
        if (!cache.TryGetValue(source, out var m))
        {
            m = new Material(source) { enableInstancing = true };
            cache[source] = m;
        }
        return m;
    }

    // Low-poly torus fitted to a ring mesh's bounds: its thinnest axis becomes the ring axis.
    private static Mesh RingProxy(Bounds b, int segments = 28, int sides = 6)
    {
        Vector3 e = b.extents;
        int axis = e.x <= e.y && e.x <= e.z ? 0 : (e.y <= e.z ? 1 : 2);
        int u = (axis + 1) % 3, v = (axis + 2) % 3;
        float outer = Mathf.Max(e[u], e[v]);
        float tube = Mathf.Clamp(e[axis], outer * 0.04f, outer * 0.2f);
        float major = outer - tube;

        var verts = new Vector3[segments * sides];
        var normals = new Vector3[verts.Length];
        var tris = new int[segments * sides * 6];
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 radial = default;
            radial[u] = Mathf.Cos(a);
            radial[v] = Mathf.Sin(a);
            Vector3 up = default;
            up[axis] = 1f;
            for (int j = 0; j < sides; j++)
            {
                float t = j * Mathf.PI * 2f / sides;
                Vector3 n = radial * Mathf.Cos(t) + up * Mathf.Sin(t);
                verts[i * sides + j] = b.center + radial * major + n * tube;
                normals[i * sides + j] = n;
            }
        }
        int k = 0;
        for (int i = 0; i < segments; i++)
        for (int j = 0; j < sides; j++)
        {
            int a0 = i * sides + j, a1 = i * sides + (j + 1) % sides;
            int b0 = (i + 1) % segments * sides + j, b1 = (i + 1) % segments * sides + (j + 1) % sides;
            tris[k++] = a0; tris[k++] = b0; tris[k++] = a1;
            tris[k++] = a1; tris[k++] = b0; tris[k++] = b1;
        }
        var mesh = new Mesh { name = "RingProxy", vertices = verts, normals = normals, triangles = tris };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector3 CapsuleSize(CapsuleCollider c)
    {
        Vector3 s = Vector3.one * c.radius * 2f;
        s[c.direction] = Mathf.Max(c.height, c.radius * 2f);
        return s;
    }

    private static Transform FindDeep(Transform t, string name)
    {
        foreach (Transform c in t)
        {
            if (c.name == name) return c;
            var f = FindDeep(c, name);
            if (f) return f;
        }
        return null;
    }

    private static Bounds TransformBounds(Bounds b, Matrix4x4 m)
    {
        Vector3 c = m.MultiplyPoint3x4(b.center);
        Vector3 e = b.extents;
        Vector3 ext = new(
            Mathf.Abs(m.m00) * e.x + Mathf.Abs(m.m01) * e.y + Mathf.Abs(m.m02) * e.z,
            Mathf.Abs(m.m10) * e.x + Mathf.Abs(m.m11) * e.y + Mathf.Abs(m.m12) * e.z,
            Mathf.Abs(m.m20) * e.x + Mathf.Abs(m.m21) * e.y + Mathf.Abs(m.m22) * e.z);
        return new Bounds(c, ext * 2f);
    }

    // ------------------------------------------------------------------ public API

    public AngelHandle Spawn(Vector3 position, Quaternion rotation)
    {
        if (freeSlots.Count == 0) return AngelHandle.None;
        int slot = freeSlots.Pop();
        var a = angels[slot];
        a.position = position;
        a.rotation = rotation;
        a.health = maxHealth;
        a.hoverHeight = UnityEngine.Random.Range(hoverHeightRange.x, hoverHeightRange.y);
        a.fireTimer = 0f;
        a.orbitDir = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        a.bobPhase = UnityEngine.Random.value * 10f;
        a.glideSlope = -1f;
        a.range = attackRange * UnityEngine.Random.Range(attackRangeScale.x, attackRangeScale.y);
        a.state = StateDescending;
        a.generation++;
        angels[slot] = a;
        AliveCount++;
        return new AngelHandle(slot, a.generation);
    }

    public bool IsAlive(AngelHandle h) =>
        h.Slot >= 0 && h.Slot < capacity && angels[h.Slot].state != StateFree && angels[h.Slot].generation == h.Generation;

    public bool IsAlive(int slot) => angels[slot].state != StateFree;

    public AngelHandle HandleOf(int slot) => new(slot, angels[slot].generation);

    public Vector3 AimPoint(int slot)
    {
        var a = angels[slot];
        return a.position + math.mul(a.rotation, aimOffset);
    }

    public bool TryGetAimPoint(AngelHandle h, out Vector3 point)
    {
        if (!IsAlive(h)) { point = default; return false; }
        point = AimPoint(h.Slot);
        return true;
    }

    // Returns true if this damage killed the angel.
    public bool Damage(int slot, int generation, float amount)
    {
        var a = angels[slot];
        if (a.state == StateFree || a.generation != generation) return false;
        a.health -= amount;
        if (a.health > 0f) { angels[slot] = a; return false; }

        Vector3 aim = a.position + math.mul(a.rotation, aimOffset);
        a.state = StateFree;
        angels[slot] = a;
        freeSlots.Push(slot);
        AliveCount--;
        deathPool.Spawn(aim, Quaternion.identity, deathVfxScale);
        OnAnyKilled?.Invoke(aim);
        return true;
    }

    public void KillAll()
    {
        for (int i = 0; i < capacity; i++)
            if (angels[i].state != StateFree) Damage(i, angels[i].generation, float.MaxValue);
    }

    // ------------------------------------------------------------------ simulation

    private void Update()
    {
        var player = SwarmPlayer.Current;
        fireRequests.Clear();
        grid.Clear();
        if (AliveCount == 0 || player == null) return;

        float dt = Time.deltaTime;

        var snapshot = new SnapshotJob
        {
            angels = angels,
            positions = positionSnapshot,
            grid = grid.AsParallelWriter(),
            cellSize = cellSize,
        }.Schedule(capacity, 64);

        frameSeed = frameSeed * 747796405u + 2891336453u;
        var update = new UpdateJob
        {
            angels = angels,
            positions = positionSnapshot,
            grid = grid,
            fire = fireRequests.AsParallelWriter(),
            cellSize = cellSize,
            dt = dt,
            time = Time.time,
            seed = frameSeed | 1u,
            playerPos = player.Position,
            playerAim = player.AimPoint,
            muzzleOffset = muzzleOffset,
            descendSpeed = descendSpeed,
            glideSpeed = glideSpeed,
            moveSpeed = moveSpeed,
            turnSpeed = turnSpeed,
            orbitSpeed = orbitSpeed,
            separationRadius = separationRadius,
            bobAmplitude = bobAmplitude,
            bobFrequency = bobFrequency,
            fireInterval = fireInterval,
            firstShotDelay = firstShotDelay,
            aimSpread = aimSpread,
        }.Schedule(capacity, 32, snapshot);
        update.Complete();

        // Rebuild the grid from final positions so projectiles test against where angels are now.
        grid.Clear();
        new SnapshotJob
        {
            angels = angels,
            positions = positionSnapshot,
            grid = grid.AsParallelWriter(),
            cellSize = cellSize,
        }.Schedule(capacity, 64).Complete();
    }

    private void LateUpdate()
    {
        if (AliveCount == 0 || parts.Length == 0) return;

        var cam = Camera.main;
        float3 camPos = cam ? cam.transform.position : (float3)(SwarmPlayer.Current?.Position ?? Vector3.zero);
        new MatrixJob
        {
            angels = angels,
            partLocals = partLocals,
            partLods = partLods,
            output = partMatrices,
            counts = partCounts,
            capacity = capacity,
            cameraPos = camPos,
            lodDistanceSq = lodDistance * lodDistance,
        }.Run();
        const int chunk = 1023;
        var matrices = partMatrices.Reinterpret<Matrix4x4>(); // same 64-byte layout
        for (int p = 0; p < parts.Length; p++)
        {
            var rp = new RenderParams(parts[p].material)
            {
                shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = true,
                layer = gameObject.layer,
                worldBounds = new Bounds(SwarmPlayer.Current?.Position ?? Vector3.zero, Vector3.one * 2000f),
            };
            int count = partCounts[p];
            int baseIndex = p * capacity;
            for (int start = 0; start < count; start += chunk)
                Graphics.RenderMeshInstanced(rp, parts[p].mesh, parts[p].submesh, matrices,
                    Mathf.Min(chunk, count - start), baseIndex + start);
        }
    }

    // ------------------------------------------------------------------ jobs

    public static int3 Cell(float3 p, float size) => (int3)math.floor(p / size);
    public static int CellHash(int3 c) => (int)math.hash(c);

    [BurstCompile]
    private struct SnapshotJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Angel> angels;
        [WriteOnly] public NativeArray<float3> positions;
        public NativeParallelMultiHashMap<int, int>.ParallelWriter grid;
        public float cellSize;

        public void Execute(int i)
        {
            var a = angels[i];
            positions[i] = a.position;
            if (a.state != StateFree) grid.Add(CellHash(Cell(a.position, cellSize)), i);
        }
    }

    [BurstCompile]
    private struct UpdateJob : IJobParallelFor
    {
        public NativeArray<Angel> angels;
        [ReadOnly] public NativeArray<float3> positions;
        [ReadOnly] public NativeParallelMultiHashMap<int, int> grid;
        public NativeQueue<FireRequest>.ParallelWriter fire;
        public float cellSize, dt, time;
        public uint seed;
        public float3 playerPos, playerAim, muzzleOffset;
        public float descendSpeed, glideSpeed, moveSpeed, turnSpeed, orbitSpeed;
        public float separationRadius, bobAmplitude, bobFrequency, fireInterval, firstShotDelay, aimSpread;

        public void Execute(int i)
        {
            var a = angels[i];
            if (a.state == StateFree) return;
            var rng = new Random(seed ^ (uint)(i * 9781 + 1));

            float3 pos = a.position;
            float3 toPlayer = playerPos - pos;
            float3 flat = new(toPlayer.x, 0f, toPlayer.z);
            float flatDist = math.length(flat);
            float3 forward = math.mul(a.rotation, new float3(0, 0, 1));
            float3 flatDir = flatDist > 0.01f ? flat / flatDist : forward;
            float targetY = playerPos.y + a.hoverHeight + math.sin((time + a.bobPhase) * bobFrequency) * bobAmplitude;

            float attackRange = a.range;
            float3 velocity = float3.zero;
            if (a.state == StateDescending || a.state == StateApproaching)
            {
                // Altitude falls along a straight slope from where the angel appeared, so it
                // reads as a slow descent in the distance rather than a drop.
                float aboveRange = math.max(0f, flatDist - attackRange);
                if (a.glideSlope < 0f)
                    a.glideSlope = aboveRange > 1f ? math.max(0f, pos.y - targetY) / aboveRange : 0f;
                float glideY = targetY + aboveRange * a.glideSlope;
                float speed = a.state == StateDescending ? glideSpeed : moveSpeed;
                velocity = flatDir * speed;
                velocity.y = math.clamp((glideY - pos.y) * 1.5f, -descendSpeed, descendSpeed);
                if (flatDist <= attackRange)
                {
                    a.state = StateAttacking;
                    a.fireTimer = firstShotDelay + rng.NextFloat(0f, fireInterval);
                }
            }
            else
            {
                float3 tangent = math.cross(new float3(0, 1, 0), flatDir) * a.orbitDir;
                float rangeError = flatDist - attackRange * 0.85f;
                velocity = tangent * orbitSpeed + flatDir * math.clamp(rangeError, -1f, 1f) * moveSpeed * 0.5f;
                velocity.y = (targetY - pos.y) * 2f;
                if (flatDist > attackRange * 1.4f) { a.state = StateApproaching; a.glideSlope = 0f; }

                a.fireTimer -= dt;
                if (a.fireTimer <= 0f)
                {
                    a.fireTimer = fireInterval * rng.NextFloat(0.85f, 1.15f);
                    float3 origin = pos + math.mul(a.rotation, muzzleOffset);
                    float3 aim = playerAim + rng.NextFloat3Direction() * rng.NextFloat(0f, aimSpread);
                    fire.Enqueue(new FireRequest { origin = origin, target = aim });
                }
            }

            velocity += Separation(i, pos) * moveSpeed;
            a.position = pos + velocity * dt;

            if (flatDist > 0.01f)
            {
                quaternion look = quaternion.LookRotationSafe(flatDir, new float3(0, 1, 0));
                a.rotation = math.slerp(a.rotation, look, math.saturate(turnSpeed * dt));
            }
            angels[i] = a;
        }

        private float3 Separation(int self, float3 pos)
        {
            float3 push = float3.zero;
            int3 c = Cell(pos, cellSize);
            float r2 = separationRadius * separationRadius;
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
            {
                if (!grid.TryGetFirstValue(CellHash(c + new int3(x, y, z)), out int j, out var it)) continue;
                do
                {
                    if (j == self) continue;
                    float3 d = pos - positions[j];
                    float m2 = math.lengthsq(d);
                    if (m2 < r2 && m2 > 1e-6f)
                    {
                        float m = math.sqrt(m2);
                        push += d / m * (1f - m / separationRadius);
                    }
                } while (grid.TryGetNextValue(out j, ref it));
            }
            push.y *= 0.3f;
            return push;
        }
    }

    [BurstCompile]
    private struct MatrixJob : IJob
    {
        [ReadOnly] public NativeArray<Angel> angels;
        [ReadOnly] public NativeArray<float4x4> partLocals;
        [ReadOnly] public NativeArray<int> partLods;
        public NativeArray<float4x4> output;
        public NativeArray<int> counts;
        public int capacity;
        public float3 cameraPos;
        public float lodDistanceSq;

        public void Execute()
        {
            for (int p = 0; p < counts.Length; p++) counts[p] = 0;
            for (int i = 0; i < angels.Length; i++)
            {
                var a = angels[i];
                if (a.state == StateFree) continue;
                bool near = math.distancesq(a.position, cameraPos) < lodDistanceSq;
                float4x4 world = float4x4.TRS(a.position, a.rotation, new float3(1f));
                for (int p = 0; p < partLocals.Length; p++)
                {
                    int lod = partLods[p];
                    if (lod == LodNear && !near || lod == LodFar && near) continue;
                    int n = counts[p];
                    output[p * capacity + n] = math.mul(world, partLocals[p]);
                    counts[p] = n + 1;
                }
            }
        }
    }
}

public readonly struct AngelHandle : IEquatable<AngelHandle>
{
    public readonly int Slot;
    public readonly int Generation;
    public static readonly AngelHandle None = new(-1, 0);

    public AngelHandle(int slot, int generation) { Slot = slot; Generation = generation; }
    public bool IsNone => Slot < 0;
    public bool IsValid => AngelSwarm.Instance && AngelSwarm.Instance.IsAlive(this);
    public bool Equals(AngelHandle o) => Slot == o.Slot && Generation == o.Generation;
    public override bool Equals(object obj) => obj is AngelHandle o && Equals(o);
    public override int GetHashCode() => Slot * 397 ^ Generation;
}
