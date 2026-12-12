using System;
using System.Collections;
using UnityEngine;

// Spawns the angel host in waves high above the player; they descend from the sky.
// Angels live in AngelSwarm (no GameObjects), so hundreds can be alive at once.
public class EnemySpawner : MonoBehaviour
{
    public Transform player;

    [Header("Placement")]
    public Vector2 spawnHeight = new(45f, 90f);
    public Vector2 spawnRadius = new(80f, 140f);

    [Header("Waves")]
    public int baseCount = 500;
    public int countPerWave = 50;
    [Tooltip("Angels spawned per second while a wave is pouring in.")]
    public float spawnRate = 120f;
    public int maxAlive = 550;
    public float firstWaveDelay = 1f;
    public float timeBetweenWaves = 4f;
    [Tooltip("Next wave starts once this few angels remain.")]
    public int nextWaveAt = 0;

    public int Wave { get; private set; }
    public int Kills { get; private set; }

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
        StartCoroutine(RunWaves());
    }

    private void HandleKill(Vector3 _)
    {
        Kills++;
        OnKillsChanged?.Invoke(Kills);
    }

    private IEnumerator RunWaves()
    {
        yield return new WaitForSeconds(firstWaveDelay);
        while (true)
        {
            var swarm = AngelSwarm.Instance;
            if (!swarm) { yield return null; continue; }

            Wave++;
            OnWaveStarted?.Invoke(Wave);

            int toSpawn = baseCount + countPerWave * (Wave - 1);
            float budget = 0f;
            while (toSpawn > 0)
            {
                budget += spawnRate * Time.deltaTime;
                while (budget >= 1f && toSpawn > 0 && swarm.AliveCount < Mathf.Min(maxAlive, swarm.Capacity))
                {
                    Spawn(swarm);
                    toSpawn--;
                    budget -= 1f;
                }
                budget = Mathf.Min(budget, 8f);
                yield return null;
            }

            while (swarm.AliveCount > nextWaveAt) yield return null;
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
