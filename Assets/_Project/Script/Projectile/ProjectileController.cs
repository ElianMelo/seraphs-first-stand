using UnityEngine;

public class ProjectileController : MonoBehaviour
{
    private Rigidbody rb;

    [Header("Movement")]
    public float speed = 15f;
    public float turnSpeed = 6f;
    public float curveDuration = 0.6f;
    public float lifetime = 9f;

    [Header("Damage")]
    public float damage = 1f;
    public float castRadius = 0.3f;

    [Header("Impact")]
    public GameObject impactPrefab;
    public float hitRadius = 1.5f;
    public float impactLifetime = 2f;
    public float trailFadeTime = 0.7f;

    private EnemyController target;
    private bool homing;
    private Vector3 aimPoint;
    private Vector3 currentDirection;
    private float timer;
    private bool hasHit;
    private bool locked;
    private readonly RaycastHit[] hits = new RaycastHit[8];

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        // Movement and hits are handled by sweeps below; keep physics from shoving the orb around.
        if (rb) rb.isKinematic = true;
    }

    // Homes onto target when given; otherwise curves toward aimPoint and then flies straight.
    public void Init(EnemyController target, Vector3 aimPoint)
    {
        this.target = target;
        homing = target != null;
        this.aimPoint = aimPoint;

        // Random initial direction (gives the curve)
        currentDirection = Random.onUnitSphere;
        currentDirection.y = 0f;
        currentDirection.Normalize();
    }

    private void Update()
    {
        if (hasHit) return;

        timer += Time.deltaTime;
        if (timer > lifetime) { Hit(transform.position); return; }

        if (homing && !target) homing = false; // target died mid-flight: carry on straight

        Vector3 destination = homing ? target.AimPoint : aimPoint;
        Vector3 toTarget = destination - transform.position;

        if (homing && toTarget.magnitude <= hitRadius + speed * Time.deltaTime)
        {
            target.TakeDamage(damage);
            Hit(transform.position + toTarget.normalized * Mathf.Min(toTarget.magnitude, hitRadius));
            return;
        }

        if (!locked)
        {
            Vector3 targetDir = toTarget.normalized;
            if (timer < curveDuration)
            {
                // Smoothly rotate toward target (curved motion)
                currentDirection = Vector3.Slerp(currentDirection, targetDir, turnSpeed * Time.deltaTime);
            }
            else
            {
                currentDirection = targetDir;
                // Without a target, keep this heading instead of turning back at the aim point.
                if (!homing) locked = true;
            }
        }

        float step = speed * Time.deltaTime;
        if (Sweep(step)) return;

        transform.position += currentDirection * step;
        transform.forward = currentDirection;
    }

    private bool Sweep(float step)
    {
        int count = Physics.SphereCastNonAlloc(transform.position, castRadius, currentDirection, hits, step,
            ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        int bestIndex = -1;
        for (int i = 0; i < count; i++)
        {
            var c = hits[i].collider;
            if (c.transform.IsChildOf(transform) || c.GetComponentInParent<PlayerHealth>()) continue;
            if (hits[i].distance < best) { best = hits[i].distance; bestIndex = i; }
        }
        if (bestIndex < 0) return false;

        var hit = hits[bestIndex];
        var enemy = hit.collider.GetComponentInParent<EnemyController>();
        if (enemy) enemy.TakeDamage(damage);
        Hit(hit.distance > 0f ? hit.point : transform.position);
        return true;
    }

    private void Hit(Vector3 point)
    {
        hasHit = true;

        if (impactPrefab)
        {
            var impact = Instantiate(impactPrefab, point, Quaternion.LookRotation(-currentDirection));
            Destroy(impact, impactLifetime);
        }

        // Hide the orb but let the trail and particles fade out instead of popping.
        if (TryGetComponent(out MeshRenderer mesh)) mesh.enabled = false;
        if (TryGetComponent(out Collider col)) col.enabled = false;
        if (TryGetComponent(out TrailRenderer trail)) trail.emitting = false;
        foreach (var ps in GetComponentsInChildren<ParticleSystem>())
            ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        foreach (var l in GetComponentsInChildren<Light>())
            l.enabled = false;

        Destroy(gameObject, trailFadeTime);
    }
}
