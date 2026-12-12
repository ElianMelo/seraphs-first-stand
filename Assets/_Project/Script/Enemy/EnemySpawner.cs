using System;
using System.Collections;
using UnityEngine;

// Spawns the angel host in waves high above the player; they descend from the sky.
// Waves ramp from a handful of angels up to the late-game swarm (~500 angels, ~2000 orbs in
// the air) at lateGameWave. The player's firepower and the angels' threat scale with it, so
// early waves feel like the original small fights. Past lateGameWave the host keeps growing
// slowly up to the swarm's capacity.
public class EnemySpawner : MonoBehaviour
{
    public Transform player;

    [Header("Placement")]
    public Vector2 spawnHeight = new(45f, 90f);
    public Vector2 spawnRadius = new(80f, 140f);

    [Header("Waves")]
    public float firstWaveDelay = 1f;
    public float timeBetweenWaves = 4f;
    [Tooltip("The next wave starts once this fraction of the current wave is still alive.")]
    [Range(0f, 0.5f)] public float nextWaveRemaining = 0.1f;
    [Tooltip("Wave to start on (testing: set to lateGameWave to jump straight to the swarm).")]
    public int startWave = 1;

    [Header("Progression (first wave → late-game wave)")]
    [Tooltip("Wave at which the late-game values are reached.")]
    public int lateGameWave = 12;
    [Tooltip("Angels per wave. Grows geometrically, so early waves stay small.")]
    public Vector2Int angelCount = new(6, 500);
    [Tooltip("Extra angels per wave after the late-game wave (capped by the swarm's capacity).")]
    public int extraAngelsAfterLate = 25;
    [Tooltip("Angels spawned per second while a wave pours in. Grows geometrically.")]
    public Vector2 spawnRate = new(1.5f, 120f);

    [Header("Player firepower (first → late)")]
    public Vector2 playerFireRate = new(7f, 40f);
    public Vector2Int orbsPerVolley = new(1, 8);
    public Vector2 orbDamage = new(1f, 0.35f);

    [Header("Angel threat (first → late)")]
    [Tooltip("Lower late-game damage keeps hundreds of shooters survivable.")]
    public Vector2 angelShotDamage = new(5f, 1f);
    public Vector2 angelFireInterval = new(2.8f, 4f);
    public Vector2 angelAimSpread = new(1.8f, 4f);

    public int Wave { get; private set; }
    public int Kills { get; private set; }
    public int WaveSize { get; private set; }

    public event Action<int> OnWaveStarted;
    public event Action<int> OnKillsChanged;

    private void OnEnable() => AngelSwarm.OnAnyKilled += HandleKill;
    private void OnDisable() => AngelSwarm.OnAnyKilled -= HandleKill;

    private void Start()
    {
        if (!player)
        {
            var health = FindFirstObjectByType<PlayerHealth>();
            if (health) player = health.transform;
        }
        // Use the starting wave's tuning right away, not the late-game values saved in the scene.
        if (AngelSwarm.Instance) ApplyDifficulty(Mathf.Max(1, startWave), AngelSwarm.Instance);
        StartCoroutine(RunWaves());
    }

    private void HandleKill(Vector3 _)
    {
        Kills++;
        OnKillsChanged?.Invoke(Kills);
    }

    // 0 at the first wave, 1 at the late-game wave and beyond.
    private float Progress(int wave) =>
        lateGameWave <= 1 ? 1f : Mathf.Clamp01((wave - 1f) / (lateGameWave - 1f));

    private static float Geometric(float from, float to, float t) =>
        from <= 0f || to <= 0f ? Mathf.Lerp(from, to, t) : from * Mathf.Pow(to / from, t);

    public int AngelsInWave(int wave)
    {
        float t = Progress(wave);
        int count = Mathf.RoundToInt(Geometric(angelCount.x, angelCount.y, t));
        if (wave > lateGameWave) count += extraAngelsAfterLate * (wave - lateGameWave);
        return count;
    }

    private void ApplyDifficulty(int wave, AngelSwarm swarm)
    {
        float t = Progress(wave);

        var attack = PlayerAttackController.Instance;
        if (attack)
        {
            attack.fireRate = Mathf.Lerp(playerFireRate.x, playerFireRate.y, t);
            attack.orbsPerVolley = Mathf.Max(1, Mathf.RoundToInt(Mathf.Lerp(orbsPerVolley.x, orbsPerVolley.y, t)));
        }

        var shots = ProjectileSwarm.Instance;
        if (shots)
        {
            shots.orbDamage = Mathf.Lerp(orbDamage.x, orbDamage.y, t);
            shots.shotDamage = Mathf.Lerp(angelShotDamage.x, angelShotDamage.y, t);
        }

        swarm.fireInterval = Mathf.Lerp(angelFireInterval.x, angelFireInterval.y, t);
        swarm.aimSpread = Mathf.Lerp(angelAimSpread.x, angelAimSpread.y, t);
    }

    private IEnumerator RunWaves()
    {
        yield return new WaitForSeconds(firstWaveDelay);
        Wave = Mathf.Max(0, startWave - 1);
        while (true)
        {
            var swarm = AngelSwarm.Instance;
            if (!swarm) { yield return null; continue; }

            Wave++;
            ApplyDifficulty(Wave, swarm);
            WaveSize = Mathf.Min(AngelsInWave(Wave), swarm.Capacity);
            OnWaveStarted?.Invoke(Wave);

            float rate = Geometric(spawnRate.x, spawnRate.y, Progress(Wave));
            int toSpawn = WaveSize;
            float budget = 1f; // first angel appears immediately
            while (toSpawn > 0)
            {
                budget += rate * Time.deltaTime;
                while (budget >= 1f && toSpawn > 0 && swarm.AliveCount < swarm.Capacity)
                {
                    Spawn(swarm);
                    toSpawn--;
                    budget -= 1f;
                }
                budget = Mathf.Min(budget, 8f);
                yield return null;
            }

            int remaining = Mathf.FloorToInt(WaveSize * nextWaveRemaining);
            while (swarm.AliveCount > remaining) yield return null;
            yield return new WaitForSeconds(timeBetweenWaves);
        }
    }

    private void Spawn(AngelSwarm swarm)
    {
        if (!player) return;
        Vector2 ring = UnityEngine.Random.insideUnitCircle.normalized *
                       UnityEngine.Random.Range(spawnRadius.x, spawnRadius.y);
        Vector3 pos = player.position + new Vector3(ring.x, UnityEngine.Random.Range(spawnHeight.x, spawnHeight.y), ring.y);
        Vector3 face = player.position - pos;
        face.y = 0f;
        swarm.Spawn(pos, Quaternion.LookRotation(face));
    }
}
