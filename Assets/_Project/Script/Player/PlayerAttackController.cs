using UnityEngine;

// Hold left mouse to fire automatically. Any angel inside the scan circle in the middle of the
// screen is locked on (closest to centre wins); otherwise shots fly where the camera points.
public class PlayerAttackController : MonoBehaviour
{
    public GameObject projectile;
    public Transform spawnPoint;

    [Header("Fire")]
    public float fireRate = 7f;
    public float spawnJitter = 1f;

    [Header("Scan zone")]
    [Tooltip("Radius of the aim circle as a fraction of screen height.")]
    [Range(0.05f, 0.5f)] public float scanRadius = 0.25f;
    public float maxRange = 140f;

    public static PlayerAttackController Instance { get; private set; }
    public EnemyController CurrentTarget { get; private set; }
    public bool IsFiring { get; private set; }
    public float ScanRadiusPixels => scanRadius * Screen.height;

    private Camera cam;
    private float cooldown;

    private void Awake() => Instance = this;

    private void Start() => cam = Camera.main;

    private void Update()
    {
        if (!cam) cam = Camera.main;
        CurrentTarget = FindTarget();

        IsFiring = Input.GetKey(KeyCode.Mouse0);
        cooldown -= Time.deltaTime;
        if (IsFiring && cooldown <= 0f)
        {
            cooldown = 1f / fireRate;
            Fire();
        }
    }

    private void OnDisable()
    {
        IsFiring = false;
        CurrentTarget = null;
    }

    private EnemyController FindTarget()
    {
        if (!cam) return null;
        Vector2 centre = new(Screen.width * 0.5f, Screen.height * 0.5f);
        float radius = ScanRadiusPixels;
        EnemyController best = null;
        float bestDist = float.MaxValue;

        foreach (var enemy in EnemyController.Active)
        {
            if (enemy.CurrentState == EnemyController.State.Dead) continue;
            Vector3 sp = cam.WorldToScreenPoint(enemy.AimPoint);
            if (sp.z <= 0f || sp.z > maxRange) continue;
            float d = Vector2.Distance(sp, centre);
            if (d <= radius && d < bestDist)
            {
                bestDist = d;
                best = enemy;
            }
        }
        return best;
    }

    private void Fire()
    {
        Vector3 spawnPos = spawnPoint.position + Random.onUnitSphere * spawnJitter;
        var instance = Instantiate(projectile, spawnPos, Quaternion.identity);
        instance.transform.forward = spawnPoint.forward;
        instance.GetComponent<ProjectileController>().Init(CurrentTarget, FreeAimPoint());
    }

    // Point under the screen centre, ignoring the player itself.
    private Vector3 FreeAimPoint()
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        float best = maxRange;
        foreach (var hit in Physics.RaycastAll(ray, maxRange, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance < 2f || hit.distance >= best) continue;
            if (hit.collider.GetComponentInParent<PlayerHealth>()) continue;
            best = hit.distance;
        }
        return ray.GetPoint(best);
    }
}
