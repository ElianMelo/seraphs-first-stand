using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Pushes the sky-combat tuning into the saved prefab and scene values (serialized fields keep
// their old values when script defaults change).
public static class ApplySkyTuning
{
    public static string All()
    {
        var a = PrefabUtility.LoadPrefabContents("Assets/_Project/Prefabs/Angel.prefab");
        var ec = a.GetComponent<EnemyController>();
        ec.descendSpeed = 2.5f; ec.glideSpeed = 3.5f;
        ec.hoverHeightRange = new Vector2(10f, 18f); ec.attackRange = 24f;
        PrefabUtility.SaveAsPrefabAsset(a, "Assets/_Project/Prefabs/Angel.prefab");
        PrefabUtility.UnloadPrefabContents(a);

        var p = PrefabUtility.LoadPrefabContents("Assets/_Project/Prefabs/Projectile.prefab");
        p.GetComponent<ProjectileController>().lifetime = 9f;
        PrefabUtility.SaveAsPrefabAsset(p, "Assets/_Project/Prefabs/Projectile.prefab");
        PrefabUtility.UnloadPrefabContents(p);

        var sp = Object.FindFirstObjectByType<EnemySpawner>();
        sp.spawnHeight = new Vector2(45f, 70f); sp.spawnRadius = new Vector2(80f, 110f);
        sp.spawnInterval = 2f; sp.firstWaveDelay = 1f;
        EditorUtility.SetDirty(sp);

        var pac = Object.FindFirstObjectByType<PlayerAttackController>();
        pac.maxRange = 140f; pac.scanRadius = 0.2f;
        EditorUtility.SetDirty(pac);

        var rot = Object.FindFirstObjectByType<MouseRotator>();
        rot.startPitch = -22f; rot.minPitch = -65f; rot.maxPitch = 12f;
        EditorUtility.SetDirty(rot);

        // Smaller HUD: a larger reference resolution scales every panel and stroke down ~30%.
        var scaler = Object.FindFirstObjectByType<DaVinciHUD>().GetComponent<CanvasScaler>();
        scaler.referenceResolution = new Vector2(2740, 1540);
        EditorUtility.SetDirty(scaler);

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return "ok";
    }
}
