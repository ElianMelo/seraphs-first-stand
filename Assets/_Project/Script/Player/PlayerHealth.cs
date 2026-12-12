using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayerHealth : MonoBehaviour
{
    public float maxHealth = 100f;
    public float invulnerableTime = 0.25f;

    public float Health { get; private set; }
    public bool IsDead { get; private set; }
    public Vector3 AimPoint => col ? col.bounds.center : transform.position + Vector3.up;

    public event Action<float, float> OnHealthChanged; // current, max
    public event Action OnDamaged;
    public event Action OnDeath;

    private Collider col;
    private float lastHitTime = -10f;

    private void Awake()
    {
        col = GetComponent<Collider>();
        Health = maxHealth;
        if (!GetComponent<PlayerExperience>()) gameObject.AddComponent<PlayerExperience>();
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || Time.time - lastHitTime < invulnerableTime) return;
        lastHitTime = Time.time;
        Health = Mathf.Max(0f, Health - amount);
        OnDamaged?.Invoke();
        OnHealthChanged?.Invoke(Health, maxHealth);
        if (Health <= 0f) Die();
    }

    private void Die()
    {
        IsDead = true;
        if (TryGetComponent(out PlayerAttackController attack)) attack.enabled = false;
        var spawner = FindFirstObjectByType<EnemySpawner>();
        if (spawner) spawner.enabled = false;
        OnDeath?.Invoke();
    }

    private void Update()
    {
        if (IsDead && Input.GetKeyDown(KeyCode.R))
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
