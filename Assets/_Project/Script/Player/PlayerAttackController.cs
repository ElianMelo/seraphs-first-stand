using UnityEngine;

public class PlayerAttackController : MonoBehaviour
{
    public GameObject projectile;
    public Transform spawnPoint;

    private EnemyController enemyTarget;

    private void Start()
    {
        enemyTarget = FindFirstObjectByType<EnemyController>();
    }
    private void Update()
    {
        if(Input.GetKeyDown(KeyCode.Mouse0))
        {
            Vector3 spawnPos = GetRandomPointOnSphere(spawnPoint.position, 1f);
            var instance = Instantiate(projectile, spawnPos, Quaternion.identity);
            instance.transform.forward = spawnPoint.forward;
            ProjectileController projectileController = instance.GetComponent<ProjectileController>();
            projectileController.Init(enemyTarget.transform);
        }
    }

    Vector3 GetRandomPointOnSphere(Vector3 center, float radius)
    {
        return center + Random.onUnitSphere * radius;
    }
}
