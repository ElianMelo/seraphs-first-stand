using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

// Every projectile in the game (the player's prismatic orbs, angel shots, hit flashes and XP motes) as
// structs in one slot array. Flight, homing and angel hits run in a Burst job; world and player
// hits come from one batched SpherecastCommand; everything is drawn in a single procedural
// GPU draw (see SwarmBolt.shader) from a structured buffer.
[DefaultExecutionOrder(-90)]
public class ProjectileSwarm : MonoBehaviour
{
    public static ProjectileSwarm Instance { get; private set; }

    public const int KindFree = 0, KindOrb = 1, KindAngelShot = 2, KindFlash = 3, KindXp = 4;

    [Header("Capacity")]
    public int capacity = 4096;

    [Header("Rendering")]
    public Material boltMaterial;

    [Header("Player orb")]
    public float orbSpeed = 15f;
    public float orbTurnSpeed = 6f;
    public float orbCurveDuration = 0.6f;
    public float orbLifetime = 6f;
    public float orbDamage = 0.35f;
    [Tooltip("Visual radius. The original orb was ~1m across with ~2m glow; this is 80% smaller.")]
    public float orbSize = 0.22f;
    public float orbTrailTime = 0.12f;
    public float orbCastRadius = 0.06f;
    [Tooltip("Homing orbs count as a hit once this close to the target's centre.")]
    public float orbHitRadius = 1.2f;
    [Tooltip("When an orb's target dies, it re-homes onto the best angel within this many metres.")]
    public float retargetRange = 18f;
    [Tooltip("Orbs flying without a target home onto an angel that comes within this many metres ahead of them.")]
    public float seekRange = 9f;

    [Header("Angel shot")]
    public float shotSpeed = 18f;
    [Tooltip("Kept low: with hundreds of angels firing, many shots land (PlayerHealth's invulnerability window caps hits per second).")]
    public float shotDamage = 1f;
    public float shotLifetime = 6f;
    public float shotSize = 0.3f;
    public float shotTrailTime = 0.3f;
    public float shotCastRadius = 0.3f;

    [Header("Experience motes")]
    [Tooltip("XP each fallen angel is worth, split across its motes.")]
    public float xpPerKill = 1f;
    public int motesPerKill = 3;
    [Tooltip("Above this many live motes, each kill drops a single mote (same total XP).")]
    public int moteSoftCap = 400;
    public Vector2 moteBurstSpeed = new(6f, 13f);
    [Tooltip("Seconds the motes scatter before they start flying to the player.")]
    public float moteScatterTime = 0.45f;
    public float moteDrag = 4f;
    public float moteAcceleration = 45f;
    public float moteMaxSpeed = 50f;
    public float motePickupRadius = 1.2f;
    public float moteSize = 0.16f;
    public float moteTrailTime = 0.05f;
    public float moteLifetime = 20f;

    [Header("Collision")]
    public LayerMask worldMask = ~0;

    [Header("Impacts")]
    public GameObject impactPrefab;
    public int maxImpactVfx = 12;
    [Tooltip("Minimum seconds between full impact prefabs; every other hit gets only the GPU flash.")]
    public float impactInterval = 0.06f;
    public float playerImpactInterval = 0.3f;
    public float flashSize = 0.9f;
    public float flashLifetime = 0.25f;

    public int AliveCount { get; private set; }
    public int OrbCount { get; private set; }
    public int ShotCount { get; private set; }
    public int MoteCount { get; private set; }
    // Running totals of how orbs ended, for the F3 overlay and debugging.
    public int OrbHitsAngel { get; private set; }
    public int OrbHitsWorld { get; private set; }
    public int OrbsExpired { get; private set; }

    public struct Projectile
    {
        public float3 position;
        public float3 direction;
        public float3 aimPoint;
        public float speed;
        public float age;
        public float lifetime;
        public float damage;
        public float size;
        public float trail;
        public float castRadius;
        public float seed;
        public int kind;
        public int targetSlot;
        public int targetGeneration;
        public int locked;
        public float curveEnd; // orb curves smoothly until this age, then homes straight in
    }

    // Matches the Bolt struct in SwarmBolt.shader (12 floats).
    private struct GpuBolt
    {
        public float3 position;
        public float size;
        public float3 direction;
        public float kind;
        public float age;
        public float seed;
        public float tail;
        public float life;
    }

    private enum HitType { Expire, HitAngel, HitPlayer, HitWorld, Collect }

    private struct HitEvent
    {
        public HitType type;
        public int slot;
        public int kind;
        public int angelSlot;
        public int angelGeneration;
        public float damage;
        public float3 point;
        public float3 direction;
    }

    private NativeArray<Projectile> projectiles;
    private NativeList<int> alive;
    private NativeArray<SpherecastCommand> casts;
    private NativeArray<RaycastHit> hits;
    private NativeList<EntityId> playerColliders;
    private NativeQueue<HitEvent> events;
    private NativeArray<GpuBolt> gpuData;
    private NativeReference<int> gpuCount;
    private GraphicsBuffer gpuBuffer;
    private MaterialPropertyBlock props;
    private readonly Stack<int> freeSlots = new();
    private VfxPool impactPool;
    private int playerCollidersFrame = -1000;
    private float nextImpactTime, nextPlayerImpactTime, nextCollectFlashTime;
    private NativeArray<AngelSwarm.Angel> noAngels;
    private NativeArray<float> incoming;   // damage of orbs currently homing on each angel slot
    private NativeArray<float> noIncoming;
    private NativeParallelMultiHashMap<int, int> noGrid;
    private const int MaxHits = 2;
    private static readonly int BoltsId = Shader.PropertyToID("_Bolts");

    private void Awake()
    {
        Instance = this;
        projectiles = new NativeArray<Projectile>(capacity, Allocator.Persistent);
        alive = new NativeList<int>(capacity, Allocator.Persistent);
        casts = new NativeArray<SpherecastCommand>(capacity, Allocator.Persistent);
        hits = new NativeArray<RaycastHit>(capacity * MaxHits, Allocator.Persistent);
        playerColliders = new NativeList<EntityId>(8, Allocator.Persistent);
        events = new NativeQueue<HitEvent>(Allocator.Persistent);
        gpuData = new NativeArray<GpuBolt>(capacity, Allocator.Persistent);
        gpuCount = new NativeReference<int>(Allocator.Persistent);
        gpuBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, sizeof(float) * 12);
        noAngels = new NativeArray<AngelSwarm.Angel>(1, Allocator.Persistent);
        noGrid = new NativeParallelMultiHashMap<int, int>(1, Allocator.Persistent);
        noIncoming = new NativeArray<float>(1, Allocator.Persistent);
        props = new MaterialPropertyBlock();
        for (int i = capacity - 1; i >= 0; i--) freeSlots.Push(i);
        impactPool = new VfxPool(impactPrefab, maxImpactVfx, 2f, transform);
    }

    private void OnEnable() => AngelSwarm.OnAnyKilled += DropMotes;
    private void OnDisable() => AngelSwarm.OnAnyKilled -= DropMotes;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (projectiles.IsCreated) projectiles.Dispose();
        if (alive.IsCreated) alive.Dispose();
        if (casts.IsCreated) casts.Dispose();
        if (hits.IsCreated) hits.Dispose();
        if (playerColliders.IsCreated) playerColliders.Dispose();
        if (events.IsCreated) events.Dispose();
        if (gpuData.IsCreated) gpuData.Dispose();
        if (gpuCount.IsCreated) gpuCount.Dispose();
        if (noAngels.IsCreated) noAngels.Dispose();
        if (noGrid.IsCreated) noGrid.Dispose();
        if (noIncoming.IsCreated) noIncoming.Dispose();
        if (incoming.IsCreated) incoming.Dispose();
        gpuBuffer?.Release();
    }

    // ------------------------------------------------------------------ spawning

    // Player orb: starts on a random sideways heading and curves onto the target (homing) or the
    // aim point (then flies straight on).
    public bool SpawnOrb(Vector3 position, AngelHandle target, Vector3 aimPoint)
    {
        Vector3 dir = UnityEngine.Random.onUnitSphere;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
        return Spawn(new Projectile
        {
            position = position,
            direction = dir.normalized,
            aimPoint = aimPoint,
            speed = orbSpeed,
            lifetime = orbLifetime,
            damage = orbDamage,
            size = orbSize,
            trail = orbTrailTime,
            castRadius = orbCastRadius,
            kind = KindOrb,
            targetSlot = target.Slot,
            targetGeneration = target.Generation,
            curveEnd = orbCurveDuration,
        });
    }

    public bool SpawnAngelShot(Vector3 origin, Vector3 target) => Spawn(new Projectile
    {
        position = origin,
        direction = math.normalizesafe((float3)(target - origin), new float3(0, 0, 1)),
        speed = shotSpeed,
        lifetime = shotLifetime,
        damage = shotDamage,
        size = shotSize,
        trail = shotTrailTime,
        castRadius = shotCastRadius,
        kind = KindAngelShot,
        targetSlot = -1,
    });

    public void SpawnFlash(Vector3 position, Vector3 direction, float size) => Spawn(new Projectile
    {
        position = position,
        direction = math.normalizesafe((float3)direction, new float3(0, 0, 1)),
        lifetime = flashLifetime,
        size = size,
        kind = KindFlash,
        targetSlot = -1,
    });

    // A small burst of XP motes where an angel fell; they scatter, then home on the player.
    private void DropMotes(Vector3 at)
    {
        int n = MoteCount >= moteSoftCap ? 1 : Mathf.Max(1, motesPerKill);
        float value = xpPerKill / n;
        for (int i = 0; i < n; i++)
        {
            Vector3 dir = (UnityEngine.Random.onUnitSphere + Vector3.up * 0.6f).normalized;
            bool spawned = Spawn(new Projectile
            {
                position = at,
                direction = dir,
                speed = UnityEngine.Random.Range(moteBurstSpeed.x, moteBurstSpeed.y),
                lifetime = moteLifetime,
                damage = value,
                size = moteSize,
                trail = moteTrailTime,
                kind = KindXp,
                targetSlot = -1,
                curveEnd = moteScatterTime * UnityEngine.Random.Range(0.8f, 1.2f),
            });
            // Out of slots: grant the XP directly so it is never lost.
            if (!spawned && PlayerExperience.Instance) PlayerExperience.Instance.AddXp(value);
        }
    }

    // Damage already on its way to an angel (orbs homing on it), so volleys can skip angels
    // that are as good as dead instead of piling more orbs onto them.
    public float IncomingDamage(int angelSlot) =>
        incoming.IsCreated && angelSlot >= 0 && angelSlot < incoming.Length ? incoming[angelSlot] : 0f;

    public void CommitDamage(int angelSlot, float amount)
    {
        if (incoming.IsCreated && angelSlot >= 0 && angelSlot < incoming.Length) incoming[angelSlot] += amount;
    }

    private void EnsureIncoming(AngelSwarm angels)
    {
        if (!angels || (incoming.IsCreated && incoming.Length == angels.Capacity)) return;
        if (incoming.IsCreated) incoming.Dispose();
        incoming = new NativeArray<float>(angels.Capacity, Allocator.Persistent);
    }

    private bool Spawn(Projectile p)
    {
        if (freeSlots.Count == 0) return false;
        int slot = freeSlots.Pop();
        p.seed = UnityEngine.Random.value;
        p.age = 0f;
        p.locked = 0;
        projectiles[slot] = p;
        AliveCount++;
        if (p.kind == KindOrb) OrbCount++;
        else if (p.kind == KindAngelShot) ShotCount++;
        else if (p.kind == KindXp) MoteCount++;
        return true;
    }

    private void Free(int slot)
    {
        var p = projectiles[slot];
        if (p.kind == KindFree) return;
        if (p.kind == KindOrb) OrbCount--;
        else if (p.kind == KindAngelShot) ShotCount--;
        else if (p.kind == KindXp) MoteCount--;
        p.kind = KindFree;
        projectiles[slot] = p;
        freeSlots.Push(slot);
        AliveCount--;
    }

    // ------------------------------------------------------------------ simulation

    private void Update()
    {
        var angels = AngelSwarm.Instance;
        var player = SwarmPlayer.Current;

        // Angel fire requests from this frame's angel update.
        if (angels)
            while (angels.FireRequests.TryDequeue(out var req))
                SpawnAngelShot(req.origin, req.target);

        EnsureIncoming(angels);
        if (AliveCount == 0)
        {
            if (incoming.IsCreated) new ClearJob { values = incoming }.Run();
            return;
        }

        float dt = Time.deltaTime;
        if (player != null && Time.frameCount - playerCollidersFrame > 60)
        {
            player.FillColliderIds(ref playerColliders);
            playerCollidersFrame = Time.frameCount;
        }

        new CollectJob { projectiles = projectiles, alive = alive }.Run();
        int count = alive.Length;

        var buildCasts = new BuildCastsJob
        {
            projectiles = projectiles,
            alive = alive.AsArray(),
            casts = casts,
            dt = dt,
            query = new QueryParameters(worldMask, false, QueryTriggerInteraction.Ignore, false),
        }.Schedule(count, 128);

        var castHandle = SpherecastCommand.ScheduleBatch(casts.GetSubArray(0, count),
            hits.GetSubArray(0, count * MaxHits), 64, MaxHits, buildCasts);

        events.Clear();
        bool hasAngels = angels && angels.AliveCount > 0;
        var job = new UpdateJob
        {
            projectiles = projectiles,
            alive = alive.AsArray(),
            hits = hits,
            playerColliders = playerColliders.AsArray(),
            angels = angels ? angels.Angels : noAngels,
            grid = angels ? angels.Grid : noGrid,
            hasAngels = hasAngels,
            cellSize = angels ? angels.CellSize : 1f,
            angelRadius = angels ? angels.Radius : 1f,
            aimOffset = angels ? angels.AimOffset : float3.zero,
            orbHitRadius = orbHitRadius,
            orbTurnSpeed = orbTurnSpeed,
            incoming = incoming.IsCreated ? incoming : noIncoming,
            retargetRange = retargetRange,
            seekRange = seekRange,
            hasPlayer = player != null && !player.Health.IsDead,
            playerAim = player != null ? (float3)player.AimPoint : float3.zero,
            moteDrag = moteDrag,
            moteAcceleration = moteAcceleration,
            moteMaxSpeed = moteMaxSpeed,
            motePickupRadius = motePickupRadius,
            dt = dt,
            events = events.AsParallelWriter(),
        }.Schedule(count, 64, castHandle);
        job.Complete();

        ProcessEvents(angels, player);

        if (incoming.IsCreated)
            new IncomingJob { projectiles = projectiles, incoming = incoming }.Run();
    }

    private void ProcessEvents(AngelSwarm angels, SwarmPlayer player)
    {
        while (events.TryDequeue(out var e))
        {
            Free(e.slot);
            if (e.kind == KindOrb)
            {
                if (e.type == HitType.HitAngel) OrbHitsAngel++;
                else if (e.type == HitType.HitWorld) OrbHitsWorld++;
                else if (e.type == HitType.Expire) OrbsExpired++;
            }
            switch (e.type)
            {
                case HitType.HitAngel:
                    if (angels) angels.Damage(e.angelSlot, e.angelGeneration, e.damage);
                    SpawnFlash(e.point, -e.direction, flashSize);
                    if (Time.time >= nextImpactTime)
                    {
                        nextImpactTime = Time.time + impactInterval;
                        impactPool.Spawn(e.point, Quaternion.LookRotation(-(Vector3)e.direction));
                    }
                    break;
                case HitType.HitPlayer:
                    if (player != null) player.Health.TakeDamage(e.damage);
                    SpawnFlash(e.point, -e.direction, flashSize * 0.5f);
                    if (Time.time >= nextPlayerImpactTime)
                    {
                        nextPlayerImpactTime = Time.time + playerImpactInterval;
                        impactPool.Spawn(e.point, Quaternion.LookRotation(-(Vector3)e.direction), 0.4f);
                    }
                    break;
                case HitType.HitWorld:
                    SpawnFlash(e.point, -e.direction, flashSize);
                    break;
                case HitType.Collect:
                    if (PlayerExperience.Instance) PlayerExperience.Instance.AddXp(e.damage);
                    if (Time.time >= nextCollectFlashTime)
                    {
                        nextCollectFlashTime = Time.time + 0.05f;
                        SpawnFlash(e.point, -e.direction, flashSize * 0.35f);
                    }
                    break;
                case HitType.Expire:
                    if (e.kind == KindOrb) SpawnFlash(e.point, -e.direction, flashSize * 0.6f);
                    break;
            }
        }
    }

    private void LateUpdate()
    {
        if (AliveCount == 0 || !boltMaterial) return;
        new PackJob { projectiles = projectiles, output = gpuData, count = gpuCount }.Run();
        int n = gpuCount.Value;
        if (n == 0) return;
        gpuBuffer.SetData(gpuData, 0, 0, n);
        props.SetBuffer(BoltsId, gpuBuffer);
        var center = SwarmPlayer.Current?.Position ?? Vector3.zero;
        var rp = new RenderParams(boltMaterial)
        {
            matProps = props,
            worldBounds = new Bounds(center, Vector3.one * 2000f),
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
            receiveShadows = false,
            layer = gameObject.layer,
        };
        Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, n);
    }

    [Header("Debug")]
    [Tooltip("Press F3 in play mode to toggle the swarm counter.")]
    public bool showStats;
    private float smoothedMs;

    private void OnGUI()
    {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.F3) showStats = !showStats;
        if (!showStats || Event.current.type != EventType.Repaint) return;
        smoothedMs = Mathf.Lerp(smoothedMs, Time.unscaledDeltaTime * 1000f, 0.05f);
        int angelCount = AngelSwarm.Instance ? AngelSwarm.Instance.AliveCount : 0;
        GUI.Label(new Rect(Screen.width * 0.5f - 230, Screen.height - 30, 460, 22),
            $"angels {angelCount}   orbs {OrbCount}   angel shots {ShotCount}   motes {MoteCount}   total bolts {AliveCount}   {smoothedMs:0.0} ms");
        GUI.Label(new Rect(Screen.width * 0.5f - 230, Screen.height - 52, 460, 22),
            $"orb hits {OrbHitsAngel}   world {OrbHitsWorld}   expired {OrbsExpired}");
    }

    public void ClearAll()
    {
        for (int i = 0; i < capacity; i++) Free(i);
    }

    // ------------------------------------------------------------------ jobs

    [BurstCompile]
    private struct CollectJob : IJob
    {
        [ReadOnly] public NativeArray<Projectile> projectiles;
        public NativeList<int> alive;

        public void Execute()
        {
            alive.Clear();
            for (int i = 0; i < projectiles.Length; i++)
            {
                int k = projectiles[i].kind;
                if (k != KindFree) alive.Add(i);
            }
        }
    }

    [BurstCompile]
    private struct BuildCastsJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Projectile> projectiles;
        [ReadOnly] public NativeArray<int> alive;
        [WriteOnly] public NativeArray<SpherecastCommand> casts;
        public float dt;
        public QueryParameters query;

        public void Execute(int i)
        {
            var p = projectiles[alive[i]];
            // Flashes and motes don't collide: a zero-length cast costs almost nothing.
            float dist = p.kind == KindFlash || p.kind == KindXp ? 0f : p.speed * dt;
            casts[i] = new SpherecastCommand(p.position, math.max(0.01f, p.castRadius), p.direction, query, dist);
        }
    }

    [BurstCompile]
    private struct UpdateJob : IJobParallelFor
    {
        [NativeDisableParallelForRestriction] public NativeArray<Projectile> projectiles;
        [ReadOnly] public NativeArray<int> alive;
        [ReadOnly] public NativeArray<RaycastHit> hits;
        [ReadOnly] public NativeArray<EntityId> playerColliders;
        [ReadOnly] public NativeArray<AngelSwarm.Angel> angels;
        [ReadOnly] public NativeParallelMultiHashMap<int, int> grid;
        public bool hasAngels;
        [ReadOnly] public NativeArray<float> incoming;
        public float cellSize, angelRadius, orbHitRadius, orbTurnSpeed, retargetRange, seekRange, dt;
        public float3 aimOffset;
        public bool hasPlayer;
        public float3 playerAim;
        public float moteDrag, moteAcceleration, moteMaxSpeed, motePickupRadius;
        public NativeQueue<HitEvent>.ParallelWriter events;

        public void Execute(int i)
        {
            int slot = alive[i];
            var p = projectiles[slot];
            p.age += dt;

            if (p.kind == KindFlash)
            {
                if (p.age > p.lifetime) Emit(HitType.Expire, slot, ref p, p.position);
                else projectiles[slot] = p;
                return;
            }

            if (p.age > p.lifetime) { Emit(HitType.Expire, slot, ref p, p.position); return; }

            if (p.kind == KindXp) { UpdateMote(slot, ref p); return; }

            float step = p.speed * dt;

            // World / player hit from the batched sphere cast.
            int bestHit = -1;
            float bestDist = float.MaxValue;
            bool bestIsPlayer = false;
            for (int h = 0; h < MaxHits; h++)
            {
                var hit = hits[i * MaxHits + h];
                EntityId id = hit.colliderEntityId;
                if (id == default(EntityId)) continue;
                bool isPlayer = false;
                for (int c = 0; c < playerColliders.Length; c++)
                    if (playerColliders[c] == id) { isPlayer = true; break; }
                if (isPlayer && p.kind == KindOrb) continue;
                if (hit.distance < bestDist) { bestDist = hit.distance; bestHit = i * MaxHits + h; bestIsPlayer = isPlayer; }
            }

            if (p.kind == KindAngelShot)
            {
                if (bestHit >= 0)
                {
                    var hit = hits[bestHit];
                    float3 point = hit.distance > 0f ? (float3)hit.point : p.position;
                    Emit(bestIsPlayer ? HitType.HitPlayer : HitType.HitWorld, slot, ref p, point);
                    return;
                }
                p.position += p.direction * step;
                projectiles[slot] = p;
                return;
            }

            // ---- player orb
            bool homing = p.targetSlot >= 0 && p.targetSlot < angels.Length;
            AngelSwarm.Angel target = default;
            if (homing)
            {
                target = angels[p.targetSlot];
                if (target.state == AngelSwarm.StateFree || target.generation != p.targetGeneration)
                {
                    // Target died mid-flight (usually to the rest of the volley): re-home onto
                    // the best nearby angel, or carry on straight if there is none.
                    if (hasAngels && FindRetarget(p.position, p.direction, retargetRange, false, out int newSlot))
                    {
                        target = angels[newSlot];
                        p.targetSlot = newSlot;
                        p.targetGeneration = target.generation;
                        p.curveEnd = p.age + 0.3f;
                        p.locked = 0;
                    }
                    else
                    {
                        homing = false;
                        p.targetSlot = -1;
                        p.aimPoint = p.position + p.direction * 500f;
                    }
                }
            }

            // Untargeted orbs (fired with nothing locked) pick up angels they pass close to.
            if (!homing && hasAngels && FindRetarget(p.position, p.direction, seekRange, true, out int seekSlot))
            {
                target = angels[seekSlot];
                homing = true;
                p.targetSlot = seekSlot;
                p.targetGeneration = target.generation;
                p.curveEnd = p.age + 0.25f;
                p.locked = 0;
            }

            float3 destination = homing ? target.position + math.mul(target.rotation, aimOffset) : p.aimPoint;
            float3 toTarget = destination - p.position;
            float distToTarget = math.length(toTarget);

            if (homing && distToTarget <= orbHitRadius + step)
            {
                float3 point = p.position + toTarget / math.max(distToTarget, 1e-4f) * math.min(distToTarget, orbHitRadius);
                Emit(HitType.HitAngel, slot, ref p, point, p.targetSlot, p.targetGeneration);
                return;
            }

            if (p.locked == 0)
            {
                float3 targetDir = distToTarget > 1e-4f ? toTarget / distToTarget : p.direction;
                if (p.age < p.curveEnd)
                    p.direction = math.normalizesafe(math.lerp(p.direction, targetDir, math.saturate(orbTurnSpeed * dt)), targetDir);
                else
                {
                    p.direction = targetDir;
                    if (!homing) p.locked = 1; // keep heading instead of turning back at the aim point
                }
            }

            if (bestHit >= 0 && bestDist <= step)
            {
                var hit = hits[bestHit];
                Emit(HitType.HitWorld, slot, ref p, hit.distance > 0f ? (float3)hit.point : p.position);
                return;
            }

            float3 next = p.position + p.direction * step;

            // Any angel the orb flies into, not just its target.
            if (hasAngels && HitAnyAngel(next, p.castRadius, out int angelSlot, out int gen, out float3 at))
            {
                p.position = next;
                Emit(HitType.HitAngel, slot, ref p, at, angelSlot, gen);
                return;
            }

            p.position = next;
            projectiles[slot] = p;
        }

        // Scatter outward with drag, then accelerate onto the player, turning harder the longer it flies.
        private void UpdateMote(int slot, ref Projectile p)
        {
            if (p.age >= p.curveEnd && hasPlayer)
            {
                float3 to = playerAim - p.position;
                float dist = math.length(to);
                if (dist <= motePickupRadius + p.speed * dt)
                {
                    Emit(HitType.Collect, slot, ref p, playerAim);
                    return;
                }
                float3 dir = to / math.max(dist, 1e-4f);
                float turn = math.saturate((5f + (p.age - p.curveEnd) * 15f) * dt);
                p.direction = math.normalizesafe(math.lerp(p.direction, dir, turn), dir);
                p.speed = math.min(moteMaxSpeed, p.speed + moteAcceleration * dt);
            }
            else
            {
                p.speed *= math.exp(-moteDrag * dt);
            }
            p.position += p.direction * p.speed * dt;
            projectiles[slot] = p;
        }

        // Nearest angel to the orb (optionally only ahead of it), preferring ones not already covered by incoming damage.
        private bool FindRetarget(float3 pos, float3 dir, float range, bool aheadOnly, out int best)
        {
            best = -1;
            float bestScore = float.MaxValue;
            float range2 = range * range;
            int reach = (int)math.ceil(range / cellSize);
            int3 c = AngelSwarm.Cell(pos, cellSize);
            for (int x = -reach; x <= reach; x++)
            for (int y = -reach; y <= reach; y++)
            for (int z = -reach; z <= reach; z++)
            {
                if (!grid.TryGetFirstValue(AngelSwarm.CellHash(c + new int3(x, y, z)), out int j, out var it)) continue;
                do
                {
                    var a = angels[j];
                    if (a.state == AngelSwarm.StateFree) continue;
                    float3 to = a.position + math.mul(a.rotation, aimOffset) - pos;
                    float d2 = math.lengthsq(to);
                    if (d2 > range2) continue;
                    float ahead = math.dot(to, dir);
                    if (aheadOnly && ahead < math.sqrt(d2) * 0.5f) continue; // within a ~60 degree cone
                    float score = d2;
                    if (ahead < 0f) score *= 3f;                           // behind: costly turn
                    if (j < incoming.Length && incoming[j] >= a.health) score *= 4f;   // already doomed
                    if (score < bestScore) { bestScore = score; best = j; }
                } while (grid.TryGetNextValue(out j, ref it));
            }
            return best >= 0;
        }

        private bool HitAnyAngel(float3 pos, float radius, out int slot, out int gen, out float3 point)
        {
            slot = -1; gen = 0; point = pos;
            int3 c = AngelSwarm.Cell(pos, cellSize);
            float r = angelRadius + radius;
            float r2 = r * r;
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
            {
                if (!grid.TryGetFirstValue(AngelSwarm.CellHash(c + new int3(x, y, z)), out int j, out var it)) continue;
                do
                {
                    var a = angels[j];
                    if (a.state == AngelSwarm.StateFree) continue;
                    float3 centre = a.position + math.mul(a.rotation, aimOffset);
                    if (math.distancesq(pos, centre) <= r2)
                    {
                        slot = j; gen = a.generation; point = pos;
                        return true;
                    }
                } while (grid.TryGetNextValue(out j, ref it));
            }
            return false;
        }

        private void Emit(HitType type, int slot, ref Projectile p, float3 point, int angelSlot = -1, int angelGen = 0)
        {
            events.Enqueue(new HitEvent
            {
                type = type,
                slot = slot,
                kind = p.kind,
                angelSlot = angelSlot,
                angelGeneration = angelGen,
                damage = p.damage,
                point = point,
                direction = p.direction,
            });
            projectiles[slot] = p;
        }
    }

    [BurstCompile]
    private struct ClearJob : IJob
    {
        public NativeArray<float> values;
        public void Execute() { for (int i = 0; i < values.Length; i++) values[i] = 0f; }
    }

    [BurstCompile]
    private struct IncomingJob : IJob
    {
        [ReadOnly] public NativeArray<Projectile> projectiles;
        public NativeArray<float> incoming;

        public void Execute()
        {
            for (int i = 0; i < incoming.Length; i++) incoming[i] = 0f;
            for (int i = 0; i < projectiles.Length; i++)
            {
                var p = projectiles[i];
                if (p.kind == KindOrb && p.targetSlot >= 0 && p.targetSlot < incoming.Length)
                    incoming[p.targetSlot] += p.damage;
            }
        }
    }

    [BurstCompile]
    private struct PackJob : IJob
    {
        [ReadOnly] public NativeArray<Projectile> projectiles;
        [WriteOnly] public NativeArray<GpuBolt> output;
        public NativeReference<int> count;

        public void Execute()
        {
            int n = 0;
            for (int i = 0; i < projectiles.Length; i++)
            {
                var p = projectiles[i];
                if (p.kind == KindFree) continue;
                output[n++] = new GpuBolt
                {
                    position = p.position,
                    size = p.size,
                    direction = p.direction,
                    kind = p.kind,
                    age = p.age,
                    seed = p.seed,
                    tail = p.speed * p.trail * math.saturate(p.age / math.max(p.trail, 1e-3f)),
                    life = p.lifetime,
                };
            }
            count.Value = n;
        }
    }
}
