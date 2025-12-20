using UnityEngine;

public class ProjectileController : MonoBehaviour
{
    private Rigidbody rb;

    [Header("Movement")]
    public float speed = 15f;
    public float turnSpeed = 6f;
    public float curveDuration = 0.6f;

    private Transform target;
    private Vector3 currentDirection;
    private float timer;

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
        if (!target) return;

        timer += Time.deltaTime;

        Vector3 targetDir = (target.position - transform.position).normalized;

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

}
