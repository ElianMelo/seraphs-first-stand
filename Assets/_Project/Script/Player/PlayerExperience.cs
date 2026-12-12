using System;
using UnityEngine;

// Level and experience. Fallen angels drop XP motes (see ProjectileSwarm) that fly to the
// player; each one collected calls AddXp. The XP needed for the next level grows with level.
public class PlayerExperience : MonoBehaviour
{
    public static PlayerExperience Instance { get; private set; }

    [Header("Curve: required = baseXp + growth * (level - 1) ^ exponent")]
    public float baseXp = 5f;
    public float growth = 4f;
    public float exponent = 1.4f;

    [Header("Level-up effect")]
    public float levelUpFlashSize = 4f;

    public int Level { get; private set; } = 1;
    public float Xp { get; private set; }
    public float XpToNext => Required(Level);

    public event Action<float, float, int> OnXpChanged; // xp, xp to next, level
    public event Action<int> OnLevelUp;                 // new level

    private PlayerHealth health;

    private void Awake()
    {
        Instance = this;
        health = GetComponent<PlayerHealth>();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public float Required(int level) => baseXp + growth * Mathf.Pow(Mathf.Max(0, level - 1), exponent);

    public void AddXp(float amount)
    {
        if (amount <= 0f || (health && health.IsDead)) return;
        Xp += amount;
        int gained = 0;
        while (Xp >= Required(Level))
        {
            Xp -= Required(Level);
            Level++;
            gained++;
        }
        OnXpChanged?.Invoke(Xp, XpToNext, Level);
        if (gained == 0) return;

        var swarm = ProjectileSwarm.Instance;
        if (swarm)
        {
            Vector3 at = health ? health.AimPoint : transform.position + Vector3.up;
            swarm.SpawnFlash(at, Vector3.up, levelUpFlashSize);
            swarm.SpawnFlash(at, Vector3.up, levelUpFlashSize * 0.6f);
        }
        OnLevelUp?.Invoke(Level);
    }
}
