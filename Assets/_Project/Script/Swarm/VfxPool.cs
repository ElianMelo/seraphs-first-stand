using System.Collections.Generic;
using UnityEngine;

// Fixed-size pool for one-shot particle prefabs. When every instance is busy the spawn is
// skipped, so a burst of hundreds of hits never turns into hundreds of particle systems.
public class VfxPool
{
    private readonly GameObject prefab;
    private readonly float lifetime;
    private readonly int max;
    private readonly Transform parent;
    private readonly List<(GameObject go, ParticleSystem[] systems, float until)> items = new();

    public VfxPool(GameObject prefab, int max, float lifetime, Transform parent)
    {
        this.prefab = prefab;
        this.max = max;
        this.lifetime = lifetime;
        this.parent = parent;
    }

    public void Spawn(Vector3 position, Quaternion rotation, float scale = 1f)
    {
        if (!prefab) return;
        float now = Time.time;
        int index = -1;
        for (int i = 0; i < items.Count; i++)
            if (items[i].until <= now) { index = i; break; }

        if (index < 0)
        {
            if (items.Count >= max) return;
            var go = Object.Instantiate(prefab, parent);
            items.Add((go, go.GetComponentsInChildren<ParticleSystem>(true), 0f));
            index = items.Count - 1;
        }

        var item = items[index];
        item.go.transform.SetPositionAndRotation(position, rotation);
        item.go.transform.localScale = Vector3.one * scale;
        item.go.SetActive(false); // re-trigger OnEnable on reuse
        item.go.SetActive(true);
        foreach (var ps in item.systems)
        {
            ps.Clear(false);
            ps.Play(false);
        }
        item.until = now + lifetime;
        items[index] = item;
    }
}
