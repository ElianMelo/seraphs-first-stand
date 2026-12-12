using System;
using System.Collections;
using UnityEngine;

// Spawns angels in waves high above the player; they descend from the sky.
public class EnemySpawner : MonoBehaviour
{
    public EnemyController angelPrefab;
    public Transform player;

    [Header("Placement")]
    public Vector2 spawnHeight = new(45f, 70f);
    public Vector2 spawnRadius = new(80f, 110f);

    [Header("Waves")]
    public int baseCount = 3;
    public int countPerWave = 2;
    public float spawnInterval = 2f;
    public int maxAlive = 8;
    public float firstWaveDelay = 1f;
    public float timeBetweenWaves = 4f;

    public int Wave { get; private set; }
    public int Kills { get; private set; }

    public event Action<int> OnWaveStarted;
    public event Action<int> OnKillsChanged;

    private void OnEnable() => EnemyController.OnAnyKilled += HandleKill;
    private void OnDisable() => EnemyController.OnAnyKilled -= HandleKill;

    private void Start()
    {
        if (!player)
        {
            var health = FindFirstObjectByType<PlayerHealth>();
            if (health) player = health.transform;
        }
        StartCoroutine(RunWaves());
    }

    private void HandleKill(EnemyController _)
    {
        Kills++;
        OnKillsChanged?.Invoke(Kills);
    }

    private IEnumerator RunWaves()
    {
        yield return new WaitForSeconds(firstWaveDelay);
        while (true)
        {
            Wave++;
            OnWaveStarted?.Invoke(Wave);

            int toSpawn = baseCount + countPerWave * (Wave - 1);
            while (toSpawn > 0)
            {
                if (EnemyController.Active.Count < maxAlive)
                {
                    Spawn();
                    toSpawn--;
                }
                yield return new WaitForSeconds(spawnInterval);
            }

            while (EnemyController.Active.Count > 0) yield return null;
            yield return new WaitForSeconds(timeBetweenWaves);
        }
    }

    private void Spawn()
    {
        if (!angelPrefab || !player) return;
        Vector2 ring = UnityEngine.Random.insideUnitCircle.normalized *
                       UnityEngine.Random.Range(spawnRadius.x, spawnRadius.y);
        Vector3 pos = player.position + new Vector3(ring.x, UnityEngine.Random.Range(spawnHeight.x, spawnHeight.y), ring.y);
        Vector3 face = player.position - pos;
        face.y = 0f;
        Instantiate(angelPrefab, pos, Quaternion.LookRotation(face));
    }
}
