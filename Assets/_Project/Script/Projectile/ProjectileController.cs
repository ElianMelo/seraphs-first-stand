using UnityEngine;

public class ProjectileController : MonoBehaviour
{
    private Rigidbody rb;

    [Header("Movement")]
    public float speed = 15f;
    public float turnSpeed = 6f;
    public float curveDuration = 0.6f;

    [Header("Impact")]
    public GameObject impactPrefab;
    public float hitRadius = 1.5f;
    public float impactLifetime = 2f;
    public float trailFadeTime = 0.7f;

    private Transform target;
    private Vector3 currentDirection;
    private float timer;
    private bool hasHit;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }
    public void Init(Transform target)
    {
        this.target = target;

        // Random initial direction (gives the curve)
        currentDirection = Random.onUnitSphere;
        currentDirection.y = 0f; // optional: keep on ground plane
        currentDirection.Normalize();
    }
    void Update()
    {
        if (!target || hasHit) return;

        timer += Time.deltaTime;

        Vector3 toTarget = target.position - transform.position;
        if (toTarget.magnitude <= hitRadius + speed * Time.deltaTime)
        {
            Hit(transform.position + toTarget.normalized * Mathf.Min(toTarget.magnitude, hitRadius));
            return;
        }

        Vector3 targetDir = toTarget.normalized;

        if (timer < curveDuration)
        {
            // Smoothly rotate toward target (curved motion)
            currentDirection = Vector3.Slerp(
                currentDirection,
                targetDir,
                turnSpeed * Time.deltaTime
            );
        }
        else
        {
            // Lock direction (straight movement)
            currentDirection = targetDir;
        }

        transform.position += currentDirection * speed * Time.deltaTime;
        transform.forward = currentDirection;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!hasHit && collision.collider.GetComponentInParent<EnemyController>())
            Hit(collision.GetContact(0).point);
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
        if (rb) { rb.isKinematic = true; }
        if (TryGetComponent(out TrailRenderer trail)) trail.emitting = false;
        foreach (var ps in GetComponentsInChildren<ParticleSystem>())
            ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        foreach (var l in GetComponentsInChildren<Light>())
            l.enabled = false;

        Destroy(gameObject, trailFadeTime);
    }

}
