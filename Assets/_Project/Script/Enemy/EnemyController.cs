using System;
using System.Collections.Generic;
using UnityEngine;

// Angel enemy: appears high and far away, glides slowly down toward the player along a long
// slope, then hovers in the sky at range and fires.
public class EnemyController : MonoBehaviour
{
    public static readonly List<EnemyController> Active = new();
    public static event Action<EnemyController> OnAnyKilled;

    public enum State { Descending, Approaching, Attacking, Dead }

    [Header("Health")]
    public float maxHealth = 5f;

    [Header("Movement")]
    [Tooltip("Max vertical speed while gliding down from the spawn height.")]
    public float descendSpeed = 2.5f;
    [Tooltip("Horizontal speed while gliding in from the distance.")]
    public float glideSpeed = 3.5f;
    public float moveSpeed = 6f;
    public float turnSpeed = 4f;
    public Vector2 hoverHeightRange = new(10f, 18f);
    public float attackRange = 24f;
    public float orbitSpeed = 2f;
    public float separationRadius = 5f;
    public float bobAmplitude = 0.4f;
    public float bobFrequency = 1.3f;

    [Header("Attack")]
    public EnemyProjectile projectilePrefab;
    public Transform muzzle;
    public float fireInterval = 2.8f;
    public float firstShotDelay = 0.8f;
    public float aimSpread = 1.8f;

    [Header("Death")]
    public GameObject deathVfxPrefab;
    public float deathVfxScale = 2.5f;

    public State CurrentState { get; private set; } = State.Descending;
    public float Health { get; private set; }
    public Vector3 AimPoint => col ? col.bounds.center : transform.position;
    public float Radius => col ? col.bounds.extents.y : 1f;

    private Transform player;
    private Collider col;
    private float hoverHeight;
    private float fireTimer;
    private float orbitDir;
    private float bobPhase;
    private float glideSlope = -1f;

    private void Awake()
    {
        col = GetComponentInChildren<Collider>();
        Health = maxHealth;
        hoverHeight = UnityEngine.Random.Range(hoverHeightRange.x, hoverHeightRange.y);
        orbitDir = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        bobPhase = UnityEngine.Random.value * 10f;
    }

    private void OnEnable() => Active.Add(this);
    private void OnDisable() => Active.Remove(this);

    private void Start()
    {
        var health = FindFirstObjectByType<PlayerHealth>();
        if (health) player = health.transform;
    }

    private void Update()
    {
        if (CurrentState == State.Dead || !player) return;

        Vector3 pos = transform.position;
        Vector3 toPlayer = player.position - pos;
        Vector3 flat = new(toPlayer.x, 0f, toPlayer.z);
        float flatDist = flat.magnitude;
        Vector3 flatDir = flatDist > 0.01f ? flat / flatDist : transform.forward;
        float groundY = player.position.y;
        float targetY = groundY + hoverHeight + Mathf.Sin((Time.time + bobPhase) * bobFrequency) * bobAmplitude;

        Vector3 velocity = Vector3.zero;
        switch (CurrentState)
        {
            case State.Descending:
            case State.Approaching:
                // Altitude falls along a straight slope from where the angel appeared, so it is
                // visible as a slow descent in the distance rather than a drop.
                float aboveRange = Mathf.Max(0f, flatDist - attackRange);
                if (glideSlope < 0f)
                    glideSlope = aboveRange > 1f ? Mathf.Max(0f, pos.y - targetY) / aboveRange : 0f;
                float glideY = targetY + aboveRange * glideSlope;
                float speed = CurrentState == State.Descending ? glideSpeed : moveSpeed;
                velocity = flatDir * speed;
                velocity.y = Mathf.Clamp((glideY - pos.y) * 1.5f, -descendSpeed, descendSpeed);
                if (flatDist <= attackRange)
                {
                    CurrentState = State.Attacking;
                    fireTimer = firstShotDelay;
                }
                break;

            case State.Attacking:
                Vector3 tangent = Vector3.Cross(Vector3.up, flatDir) * orbitDir;
                float rangeError = flatDist - attackRange * 0.85f;
                velocity = tangent * orbitSpeed + flatDir * Mathf.Clamp(rangeError, -1f, 1f) * moveSpeed * 0.5f;
                velocity.y = (targetY - pos.y) * 2f;
                if (flatDist > attackRange * 1.4f) { CurrentState = State.Approaching; glideSlope = 0f; }

                fireTimer -= Time.deltaTime;
                if (fireTimer <= 0f)
                {
                    fireTimer = fireInterval * UnityEngine.Random.Range(0.85f, 1.15f);
                    Fire();
                }
                break;
        }

        velocity += Separation() * moveSpeed;
        transform.position = pos + velocity * Time.deltaTime;

        if (flatDist > 0.01f)
        {
            Quaternion look = Quaternion.LookRotation(flatDir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, turnSpeed * Time.deltaTime);
        }
    }

    private Vector3 Separation()
    {
        Vector3 push = Vector3.zero;
        foreach (var other in Active)
        {
            if (other == this) continue;
            Vector3 d = transform.position - other.transform.position;
            float m = d.magnitude;
            if (m < separationRadius && m > 0.001f)
                push += d / m * (1f - m / separationRadius);
        }
        push.y *= 0.3f;
        return push;
    }

    private void Fire()
    {
        if (!projectilePrefab) return;
        Vector3 origin = muzzle ? muzzle.position : AimPoint + transform.forward * 1.5f;
        var health = player.GetComponent<PlayerHealth>();
        Vector3 aim = (health ? health.AimPoint : player.position) + UnityEngine.Random.insideUnitSphere * aimSpread;
        var shot = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(aim - origin));
        shot.Launch(aim - origin);
    }

    public void TakeDamage(float amount)
    {
        if (CurrentState == State.Dead) return;
        Health -= amount;
        if (Health <= 0f) Die();
    }

    private void Die()
    {
        CurrentState = State.Dead;
        if (deathVfxPrefab)
        {
            var vfx = Instantiate(deathVfxPrefab, AimPoint, Quaternion.identity);
            vfx.transform.localScale = Vector3.one * deathVfxScale;
            Destroy(vfx, 3f);
        }
        OnAnyKilled?.Invoke(this);
        Destroy(gameObject);
    }
}
