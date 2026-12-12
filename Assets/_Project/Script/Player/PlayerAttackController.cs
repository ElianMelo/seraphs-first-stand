using System.Collections.Generic;
using UnityEngine;

// Hold left mouse to fire volleys of prismatic orbs. Angels inside the scan circle in the middle
// of the screen are locked on (closest to centre first) and each volley spreads its orbs across
// them; with nothing locked, orbs fly where the camera points.
public class PlayerAttackController : MonoBehaviour
{
    public Transform spawnPoint;

    [Header("Fire")]
    public float fireRate = 40f;
    public int orbsPerVolley = 8;
    public float spawnJitter = 1f;
    [Tooltip("Fire continuously without holding the mouse (stress testing).")]
    public bool autoFire;

    [Header("Scan zone")]
    [Tooltip("Radius of the aim circle as a fraction of screen height.")]
    [Range(0.05f, 0.5f)] public float scanRadius = 0.25f;
    public float maxRange = 140f;
    [Tooltip("How many angels in the circle (closest to centre first) a volley can spread its orbs across.")]
    public int maxLockTargets = 64;
    [Tooltip("An angel stops receiving new orbs once the damage already flying at it reaches its health times this.")]
    public float overkill = 1.25f;

    public static PlayerAttackController Instance { get; private set; }
    public AngelHandle CurrentTarget { get; private set; } = AngelHandle.None;
    public bool IsFiring { get; private set; }
    public float ScanRadiusPixels => scanRadius * Screen.height;

    private Camera cam;
    private float cooldown;
    private int lockCursor;
    private readonly List<(float dist, AngelHandle handle)> locks = new();
    private readonly RaycastHit[] aimHits = new RaycastHit[16];

    private void Awake() => Instance = this;

    private void Start() => cam = Camera.main;

    private void Update()
    {
        if (!cam) cam = Camera.main;
        FindTargets();

        IsFiring = autoFire || Input.GetKey(KeyCode.Mouse0);
        cooldown -= Time.deltaTime;
        if (!IsFiring)
        {
            cooldown = Mathf.Max(cooldown, 0f);
            return;
        }

        var swarm = ProjectileSwarm.Instance;
        if (!swarm || !spawnPoint) return;
        Vector3 aim = FreeAimPoint();
        int guard = 4; // never more than a few volleys in one long frame
        while (cooldown <= 0f && guard-- > 0)
        {
            cooldown += 1f / fireRate;
            Fire(swarm, aim);
        }
        if (cooldown < 0f) cooldown = 0f;
    }

    private void OnDisable()
    {
        IsFiring = false;
        CurrentTarget = AngelHandle.None;
    }

    private void FindTargets()
    {
        locks.Clear();
        CurrentTarget = AngelHandle.None;
        var angels = AngelSwarm.Instance;
        if (!cam || !angels || angels.AliveCount == 0) return;

        // Project manually with one matrix instead of hundreds of WorldToScreenPoint calls.
        Matrix4x4 vp = cam.projectionMatrix * cam.worldToCameraMatrix;
        Vector3 camPos = cam.transform.position;
        Vector3 camFwd = cam.transform.forward;
        float halfW = Screen.width * 0.5f, halfH = Screen.height * 0.5f;
        float radius = ScanRadiusPixels;
        float r2 = radius * radius;

        for (int i = 0; i < angels.Capacity; i++)
        {
            if (!angels.IsAlive(i)) continue;
            Vector3 p = angels.AimPoint(i);
            float depth = Vector3.Dot(p - camPos, camFwd);
            if (depth <= 0f || depth > maxRange) continue;
            Vector4 clip = vp * new Vector4(p.x, p.y, p.z, 1f);
            float sx = clip.x / clip.w * halfW, sy = clip.y / clip.w * halfH;
            float d2 = sx * sx + sy * sy;
            if (d2 > r2) continue;
            locks.Add((d2, angels.HandleOf(i)));
        }

        if (locks.Count == 0) return;
        locks.Sort((a, b) => a.dist.CompareTo(b.dist));
        if (locks.Count > maxLockTargets) locks.RemoveRange(maxLockTargets, locks.Count - maxLockTargets);
        CurrentTarget = locks[0].handle;
    }

    private void Fire(ProjectileSwarm swarm, Vector3 aim)
    {
        Vector3 origin = spawnPoint.position;
        for (int k = 0; k < orbsPerVolley; k++)
        {
            var target = PickTarget(swarm);
            if (swarm.SpawnOrb(origin + Random.insideUnitSphere * spawnJitter, target, aim) && !target.IsNone)
                swarm.CommitDamage(target.Slot, swarm.orbDamage);
        }
    }

    // Next locked angel (closest to centre first) that still needs damage. If every lock is
    // already covered, keep cycling them; orbs whose target dies re-home in flight anyway.
    private AngelHandle PickTarget(ProjectileSwarm swarm)
    {
        if (locks.Count == 0) return AngelHandle.None;
        var angels = AngelSwarm.Instance;
        for (int n = 0; n < locks.Count; n++)
        {
            var h = locks[n].handle;
            if (!angels.IsAlive(h)) continue;
            if (swarm.IncomingDamage(h.Slot) < angels.Angels[h.Slot].health * overkill) return h;
        }
        lockCursor = (lockCursor + 1) % locks.Count;
        return locks[lockCursor].handle;
    }

    // Point under the screen centre, ignoring the player itself.
    private Vector3 FreeAimPoint()
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        float best = maxRange;
        int n = Physics.RaycastNonAlloc(ray, aimHits, maxRange, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var hit = aimHits[i];
            if (hit.distance < 2f || hit.distance >= best) continue;
            if (hit.collider.GetComponentInParent<PlayerHealth>()) continue;
            best = hit.distance;
        }
        return ray.GetPoint(best);
    }
}
