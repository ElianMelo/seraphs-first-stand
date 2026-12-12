using UnityEngine;

// Straight-flying angel shot. Sweeps a sphere each frame so it can't tunnel through the player.
public class EnemyProjectile : MonoBehaviour
{
    public float speed = 18f;
    public float damage = 5f;
    public float radius = 0.35f;
    public float lifetime = 6f;
    public GameObject impactPrefab;
    public float impactScale = 0.6f;

    private Vector3 direction;
    private float age;
    private readonly RaycastHit[] hits = new RaycastHit[8];

    public void Launch(Vector3 dir)
    {
        direction = dir.normalized;
        transform.forward = direction;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age > lifetime) { Destroy(gameObject); return; }

        float step = speed * Time.deltaTime;
        int count = Physics.SphereCastNonAlloc(transform.position, radius, direction, hits, step,
            ~0, QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        int bestIndex = -1;
        for (int i = 0; i < count; i++)
        {
            var c = hits[i].collider;
            if (c.transform.IsChildOf(transform) || c.GetComponentInParent<EnemyController>()) continue;
            if (hits[i].distance < best) { best = hits[i].distance; bestIndex = i; }
        }

        if (bestIndex >= 0)
        {
            var hit = hits[bestIndex];
            var health = hit.collider.GetComponentInParent<PlayerHealth>();
            if (health) health.TakeDamage(damage);
            Vector3 point = hit.distance > 0f ? hit.point : transform.position;
            Impact(point);
            return;
        }

        transform.position += direction * step;
    }

    private void Impact(Vector3 point)
    {
        if (impactPrefab)
        {
            var fx = Instantiate(impactPrefab, point, Quaternion.LookRotation(-direction));
            fx.transform.localScale = Vector3.one * impactScale;
            Destroy(fx, 2f);
        }
        Destroy(gameObject);
    }
}
