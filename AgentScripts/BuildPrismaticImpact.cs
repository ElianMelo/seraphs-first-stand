using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Builds Assets/_Project/Prefabs/PrismaticImpact.prefab and wires it into the projectile.
// Run after BuildPrismaticProjectile (it reuses that builder's materials).
public static class BuildPrismaticImpact
{
    const string MatDir = "Assets/_Project/VFX/Materials";
    const string ImpactPath = "Assets/_Project/Prefabs/PrismaticImpact.prefab";
    const string ProjectilePath = "Assets/_Project/Prefabs/Projectile.prefab";

    public static string All()
    {
        var partShader = Shader.Find("Seraph/PrismaticParticle");
        if (!partShader) return "shader not found";

        var glow = Load("M_PrismGlow");
        var sparkle = Load("M_PrismSparkle");
        var ribbon = Load("M_PrismRibbon");
        var flash = Mat("M_PrismFlash", partShader, m => { m.SetFloat("_Shape", 0); m.SetFloat("_Intensity", 3f); m.SetFloat("_Softness", 1.6f); m.SetFloat("_WhiteCore", 1f); });
        var shock = Mat("M_PrismShockwave", partShader, m => { m.SetFloat("_Shape", 2); m.SetFloat("_Intensity", 3f); m.SetFloat("_RingRadius", 0.8f); m.SetFloat("_RingWidth", 0.07f); m.SetFloat("_RainbowAmount", 1f); m.SetFloat("_RainbowTiling", 0f); m.SetFloat("_HueSpeed", 0f); m.SetFloat("_WhiteCore", 0.35f); });
        var shard = Mat("M_PrismShard", partShader, m => { m.SetFloat("_Shape", 3); m.SetFloat("_Intensity", 4f); m.SetFloat("_Softness", 1.5f); m.SetFloat("_RainbowAmount", 0.3f); m.SetFloat("_WhiteCore", 0.7f); });
        if (!glow || !sparkle || !ribbon) return "run BuildPrismaticProjectile first";

        var root = new GameObject("PrismaticImpact");
        try
        {
            Flash(root.transform, flash);
            Shockwave(root.transform, shock);
            Shards(root.transform, shard);
            Sparkles(root.transform, sparkle);
            Swirls(root.transform, sparkle, ribbon);
            Glimmer(root.transform, glow);
            FlashLight(root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, ImpactPath);
        }
        finally { Object.DestroyImmediate(root); }

        var impact = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactPath);
        var proj = PrefabUtility.LoadPrefabContents(ProjectilePath);
        try
        {
            var so = new SerializedObject(proj.GetComponent<ProjectileController>());
            so.FindProperty("impactPrefab").objectReferenceValue = impact;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(proj, ProjectilePath);
        }
        finally { PrefabUtility.UnloadPrefabContents(proj); }

        AssetDatabase.SaveAssets();
        return "ok";
    }

    // White-hot pop at the contact point.
    static void Flash(Transform parent, Material mat)
    {
        var ps = NewBurst(parent, "VFX_Flash", mat, 2, out _);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.28f);
        main.startSize = new ParticleSystem.MinMaxCurve(3f, 4.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.startColor = RandomRainbow(0.7f, 1f);
        Size(ps, new AnimationCurve(new Keyframe(0, 0.3f), new Keyframe(0.25f, 1f), new Keyframe(1, 0.8f)));
        Fade(ps, 0f, 0.05f);
    }

    // Two rainbow rings expanding outward.
    static void Shockwave(Transform parent, Material mat)
    {
        var ps = NewBurst(parent, "VFX_Shockwave", mat, 1, out _);
        var em = ps.emission;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.08f, 1) });
        var main = ps.main;
        main.startLifetime = 0.5f;
        main.startSize = new ParticleSystem.MinMaxCurve(4.5f, 5.5f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.startColor = Color.white;
        Size(ps, new AnimationCurve(new Keyframe(0, 0.1f, 0, 4f), new Keyframe(1, 1f)));
        Fade(ps, 1f, 0.1f);
    }

    // Fast prismatic light-shard streaks flying outward.
    static void Shards(Transform parent, Material mat)
    {
        var ps = NewBurst(parent, "VFX_PrismShards", mat, 26, out var r);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 18f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
        main.startColor = RandomRainbow(0.15f, 1f);
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.15f;
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true; limit.limit = 1f; limit.dampen = 0.15f;
        Fade(ps, 1f, 0.5f);
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.lengthScale = 1f;
        r.velocityScale = 0.06f;
    }

    static void Sparkles(Transform parent, Material mat)
    {
        var ps = NewBurst(parent, "VFX_Sparkles", mat, 45, out _);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.6f);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        main.startColor = RandomRainbow(0.15f, 1f);
        main.gravityModifier = 0.15f;
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.3f;
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true; limit.limit = 0.5f; limit.dampen = 0.12f;
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.8f; noise.frequency = 1.5f;
        Size(ps, new AnimationCurve(new Keyframe(0, 0.2f), new Keyframe(0.1f, 1f), new Keyframe(1, 0)));
        Fade(ps, 1f, 0.7f);
    }

    // Curling rainbow ribbons bursting out.
    static void Swirls(Transform parent, Material head, Material ribbon)
    {
        var ps = NewBurst(parent, "VFX_RainbowSwirls", head, 12, out var r);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
        main.startColor = RandomRainbow(0.1f, 1f);
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.2f;
        var vel = ps.velocityOverLifetime; vel.enabled = true;
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f); vel.y = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.orbitalX = new ParticleSystem.MinMaxCurve(-5f, 5f);
        vel.orbitalY = new ParticleSystem.MinMaxCurve(-5f, 5f);
        vel.orbitalZ = new ParticleSystem.MinMaxCurve(-5f, 5f);
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true; limit.limit = 1f; limit.dampen = 0.08f;
        Fade(ps, 1f, 0.6f);
        var tr = ps.trails; tr.enabled = true;
        tr.mode = ParticleSystemTrailMode.PerParticle;
        tr.worldSpace = true;
        tr.lifetime = 0.5f;
        tr.minVertexDistance = 0.03f;
        tr.dieWithParticles = false;
        tr.inheritParticleColor = true;
        tr.sizeAffectsWidth = false;
        tr.widthOverTrail = new ParticleSystem.MinMaxCurve(0.16f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0)));
        tr.textureMode = ParticleSystemTrailTextureMode.Stretch;
        r.trailMaterial = ribbon;
    }

    // Soft pastel haze that lingers after the burst.
    static void Glimmer(Transform parent, Material mat)
    {
        var ps = NewBurst(parent, "VFX_Glimmer", mat, 10, out _);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.startColor = RandomRainbow(0.3f, 0.6f);
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.5f;
        Size(ps, new AnimationCurve(new Keyframe(0, 0.5f), new Keyframe(1, 1.3f)));
        Fade(ps, 0f, 0.15f);
    }

    static void FlashLight(Transform parent)
    {
        var go = new GameObject("VFX_Light");
        go.transform.SetParent(parent, false);
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 8f;
        l.intensity = 12f;
        l.shadows = LightShadows.None;
        go.AddComponent<PrismaticFlashLight>();
    }

    // ---------------------------------------------------------------- helpers

    static ParticleSystem NewBurst(Transform parent, string name, Material mat, int count, out ParticleSystemRenderer r)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 1f;
        main.loop = false;
        main.playOnAwake = true;
        main.startSpeed = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = Mathf.Max(count, 4);
        var em = ps.emission;
        em.rateOverTime = 0;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
        var shape = ps.shape; shape.enabled = false;
        r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static void Size(ParticleSystem ps, AnimationCurve c)
    {
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, c);
    }

    // Alpha over lifetime: startAlpha -> 1 at peakT -> 0.
    static void Fade(ParticleSystem ps, float startAlpha, float peakT)
    {
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                  new[] { new GradientAlphaKey(startAlpha, 0), new GradientAlphaKey(1, peakT), new GradientAlphaKey(0, 1) });
        col.color = g;
    }

    static Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{name}.mat");

    static Material Mat(string name, Shader shader, System.Action<Material> setup)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        setup(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static ParticleSystem.MinMaxGradient RandomRainbow(float pastel, float alpha)
    {
        var ck = new GradientColorKey[7];
        for (int i = 0; i < 7; i++)
            ck[i] = new GradientColorKey(Color.Lerp(Color.HSVToRGB(i / 6f * 0.85f, 1f, 1f), Color.white, pastel), i / 6f);
        var g = new Gradient();
        g.SetKeys(ck, new[] { new GradientAlphaKey(alpha, 0), new GradientAlphaKey(alpha, 1) });
        return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
    }
}
