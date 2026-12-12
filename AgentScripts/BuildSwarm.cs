using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Sets up the data-oriented swarm: bolt material, AngelSwarm + ProjectileSwarm in SampleScene,
// a wave ramp that reaches ~500 angels / ~2000 projectiles by wave 12, and strips the deleted per-object scripts from
// the old prefabs. Safe to re-run.
public static class BuildSwarm
{
    const string MatPath = "Assets/_Project/VFX/Materials/M_SwarmBolt.mat";
    const string AngelPath = "Assets/_Project/Prefabs/Angel.prefab";
    const string ImpactPath = "Assets/_Project/Prefabs/PrismaticImpact.prefab";

    public static string All()
    {
        var log = new System.Text.StringBuilder();

        // Material for the procedural projectile draw.
        var shader = Shader.Find("Seraph/SwarmBolt");
        if (!shader) return "Seraph/SwarmBolt shader not found";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, MatPath); }
        mat.shader = shader;
        EditorUtility.SetDirty(mat);

        // Old prefabs referenced EnemyController / EnemyProjectile / ProjectileController.
        foreach (var path in new[] { AngelPath, "Assets/_Project/Prefabs/AngelShot.prefab", "Assets/_Project/Prefabs/Projectile.prefab" })
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            int removed = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            log.Append($"{System.IO.Path.GetFileName(path)}: removed {removed} missing scripts; ");
        }

        var angelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AngelPath);
        var impact = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactPath);

        var go = GameObject.Find("SkySwarm");
        if (!go) go = new GameObject("SkySwarm");
        if (!go.TryGetComponent(out AngelSwarm angels)) angels = go.AddComponent<AngelSwarm>();
        angels.visualPrefab = angelPrefab;
        angels.deathVfxPrefab = impact;
        angels.aimSpread = 4f;
        angels.attackRangeScale = new Vector2(0.8f, 2.2f);
        EditorUtility.SetDirty(angels);

        if (!go.TryGetComponent(out ProjectileSwarm shots)) shots = go.AddComponent<ProjectileSwarm>();
        shots.boltMaterial = mat;
        shots.impactPrefab = impact;
        shots.shotDamage = 1f;
        EditorUtility.SetDirty(shots);

        var spawner = Object.FindFirstObjectByType<EnemySpawner>();
        if (spawner)
        {
            spawner.spawnHeight = new Vector2(45f, 90f);
            spawner.spawnRadius = new Vector2(80f, 140f);
            spawner.startWave = 1;
            spawner.lateGameWave = 12;
            spawner.angelCount = new Vector2Int(6, 500);
            spawner.nextWaveRemaining = 0.1f;
            EditorUtility.SetDirty(spawner);
        }
        else log.Append("no EnemySpawner in scene; ");

        var attack = Object.FindFirstObjectByType<PlayerAttackController>();
        if (attack)
        {
            attack.fireRate = 40f;
            attack.orbsPerVolley = 8;
            attack.maxLockTargets = 64;
            EditorUtility.SetDirty(attack);
        }
        else log.Append("no PlayerAttackController in scene; ");

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return log.Append("ok").ToString();
    }
}
