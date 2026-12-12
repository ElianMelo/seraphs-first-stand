using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildPrismaticProjectile
{
    const string MatDir = "Assets/_Project/VFX/Materials";
    const string PrefabPath = "Assets/_Project/Prefabs/Projectile.prefab";

    public static string All()
    {
        if (!AssetDatabase.IsValidFolder(MatDir))
            AssetDatabase.CreateFolder("Assets/_Project/VFX", "Materials");

        var coreShader = Shader.Find("Seraph/PrismaticCore");
        var partShader = Shader.Find("Seraph/PrismaticParticle");
        if (!coreShader || !partShader) return "shaders not found";

        var core = Mat("M_PrismaticCore", coreShader, m => { m.SetFloat("_CoreIntensity", 1.3f); m.SetFloat("_CorePower", 5f); m.SetFloat("_RimIntensity", 3.2f); m.SetFloat("_RimPower", 1.1f); m.SetFloat("_FilmBands", 1.6f); m.SetFloat("_Pastel", 0.05f); m.SetFloat("_SwirlStrength", 1.8f); });
        var glow = Mat("M_PrismGlow", partShader, m => { m.SetFloat("_Shape", 0); m.SetFloat("_Intensity", 0.9f); m.SetFloat("_Softness", 2.2f); m.SetFloat("_WhiteCore", 0.5f); });
        var sparkle = Mat("M_PrismSparkle", partShader, m => { m.SetFloat("_Shape", 1); m.SetFloat("_Intensity", 3f); m.SetFloat("_WhiteCore", 0.8f); });
        var ring = Mat("M_PrismRing", partShader, m => { m.SetFloat("_Shape", 2); m.SetFloat("_Intensity", 2.2f); m.SetFloat("_RingRadius", 0.72f); m.SetFloat("_RingWidth", 0.09f); m.SetFloat("_RainbowAmount", 0.85f); m.SetFloat("_RainbowTiling", 0f); m.SetFloat("_HueSpeed", 0.8f); m.SetFloat("_WhiteCore", 0.25f); });
        var trail = Mat("M_PrismTrail", partShader, m => { m.SetFloat("_Shape", 3); m.SetFloat("_Intensity", 4f); m.SetFloat("_Softness", 1.4f); m.SetFloat("_RainbowAmount", 1f); m.SetFloat("_RainbowTiling", 1.6f); m.SetFloat("_HueSpeed", 1.2f); m.SetFloat("_WhiteCore", 0.75f); });
        var ribbon = Mat("M_PrismRibbon", partShader, m => { m.SetFloat("_Shape", 3); m.SetFloat("_Intensity", 3.5f); m.SetFloat("_Softness", 1.2f); m.SetFloat("_RainbowAmount", 0.35f); m.SetFloat("_RainbowTiling", 1f); m.SetFloat("_WhiteCore", 0.5f); });

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            // Core orb
            var mr = root.GetComponent<MeshRenderer>();
            mr.sharedMaterial = core;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // Main rainbow trail
            var tr = root.GetComponent<TrailRenderer>();
            tr.sharedMaterial = trail;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.time = 0.6f;
            tr.minVertexDistance = 0.05f;
            tr.textureMode = LineTextureMode.Stretch;
            tr.widthMultiplier = 0.75f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0, 1, 0, -1.5f), new Keyframe(1, 0));
            tr.numCapVertices = 4;
            tr.colorGradient = Grad(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (1f, 0f), (0.8f, 0.4f), (0f, 1f) });

            for (int i = root.transform.childCount - 1; i >= 0; i--)
                if (root.transform.GetChild(i).name.StartsWith("VFX_")) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            BuildGlow(root.transform, glow);
            BuildHalo(root.transform, ring);
            BuildSwirl(root.transform, sparkle, ribbon);
            BuildSparkles(root.transform, sparkle);
            BuildLight(root.transform);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        return "ok";
    }

    // ---------------------------------------------------------------- systems

    static void BuildGlow(Transform parent, Material mat)
    {
        var ps = NewSystem(parent, "VFX_Glow", mat, ParticleSystemSimulationSpace.Local, out var r);
        var main = ps.main;
        main.startLifetime = 0.35f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.8f, 2.4f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.startColor = RandomRainbow(0.2f, 0.7f);
        main.maxParticles = 24;
        var em = ps.emission; em.rateOverTime = 20;
        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = Grad(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (0f, 0f), (1f, 0.3f), (0f, 1f) });
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.7f), new Keyframe(1, 1.1f)));
        r.sortingFudge = 10;
    }

    static void BuildHalo(Transform parent, Material mat)
    {
        var ps = NewSystem(parent, "VFX_HaloRing", mat, ParticleSystemSimulationSpace.Local, out var r);
        var main = ps.main;
        main.startLifetime = 0.45f;
        main.startSpeed = 0f;
        main.startSize = 1.6f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.startColor = new Color(1, 1, 1, 0.8f);
        main.maxParticles = 10;
        var em = ps.emission; em.rateOverTime = 6;
        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = Grad(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (0f, 0f), (1f, 0.2f), (0f, 1f) });
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.5f), new Keyframe(1, 1.5f)));
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
    }

    // Particles orbit the flight axis in local space while their ribbons are left
    // behind in world space, drawing a rainbow helix around the trail.
    static void BuildSwirl(Transform parent, Material sparkle, Material ribbon)
    {
        var ps = NewSystem(parent, "VFX_PrismSwirl", sparkle, ParticleSystemSimulationSpace.Local, out var r);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.6f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
        main.startColor = RandomRainbow(0.15f, 1f);
        main.maxParticles = 60;
        var em = ps.emission; em.rateOverTime = 28;
        var shape = ps.shape; shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.75f; shape.radiusThickness = 0f;
        var vel = ps.velocityOverLifetime; vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = 0; vel.y = 0; vel.z = 0;
        vel.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f); vel.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.orbitalZ = new ParticleSystem.MinMaxCurve(7f, 11f);
        vel.radial = new ParticleSystem.MinMaxCurve(-0.6f);
        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = Grad(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (0f, 0f), (1f, 0.15f), (0f, 1f) });
        var tr = ps.trails; tr.enabled = true;
        tr.mode = ParticleSystemTrailMode.PerParticle;
        tr.worldSpace = true;
        tr.lifetime = 0.55f;
        tr.minVertexDistance = 0.04f;
        tr.dieWithParticles = false;
        tr.inheritParticleColor = true;
        tr.sizeAffectsWidth = false;
        tr.widthOverTrail = new ParticleSystem.MinMaxCurve(0.18f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0)));
        tr.textureMode = ParticleSystemTrailTextureMode.Stretch;
        r.trailMaterial = ribbon;
    }

    static void BuildSparkles(Transform parent, Material mat)
    {
        var ps = NewSystem(parent, "VFX_Sparkles", mat, ParticleSystemSimulationSpace.World, out var r);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        main.startColor = RandomRainbow(0.2f, 1f);
        main.maxParticles = 200;
        var em = ps.emission; em.rateOverTime = 25; em.rateOverDistance = 4;
        var shape = ps.shape; shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.6f;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.2f), new Keyframe(0.15f, 1f), new Keyframe(1, 0)));
        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = Grad(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (1f, 0f), (1f, 0.6f), (0f, 1f) });
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.6f; noise.frequency = 1.2f;
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true; limit.dampen = 0.1f; limit.limit = 0.2f;
    }

    static void BuildLight(Transform parent)
    {
        var go = new GameObject("VFX_Light");
        go.transform.SetParent(parent, false);
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 5f;
        l.intensity = 3f;
        l.shadows = LightShadows.None;
        go.AddComponent<PrismaticLight>();
    }

    // ---------------------------------------------------------------- helpers

    static ParticleSystem NewSystem(Transform parent, string name, Material mat, ParticleSystemSimulationSpace space, out ParticleSystemRenderer r)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = space;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.playOnAwake = true;
        main.loop = true;
        main.prewarm = false;
        var shape = ps.shape; shape.enabled = false;
        r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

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

    static Gradient Grad((Color c, float t)[] cols, (float a, float t)[] alphas)
    {
        var g = new Gradient();
        var ck = new GradientColorKey[cols.Length];
        for (int i = 0; i < cols.Length; i++) ck[i] = new GradientColorKey(cols[i].c, cols[i].t);
        var ak = new GradientAlphaKey[alphas.Length];
        for (int i = 0; i < alphas.Length; i++) ak[i] = new GradientAlphaKey(alphas[i].a, alphas[i].t);
        g.SetKeys(ck, ak);
        return g;
    }

    // Start colour picked at random along a (slightly pastel) rainbow.
    static ParticleSystem.MinMaxGradient RandomRainbow(float pastel, float alpha)
    {
        var cols = new (Color, float)[7];
        for (int i = 0; i < 7; i++)
            cols[i] = (Color.Lerp(Color.HSVToRGB(i / 6f * 0.85f, 1f, 1f), Color.white, pastel), i / 6f);
        var g = Grad(cols, new[] { (alpha, 0f), (alpha, 1f) });
        return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
    }
}
