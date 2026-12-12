using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Builds the angel + enemy shot prefabs, the wave spawner, player health and the Da Vinci HUD
// into SampleScene. Safe to re-run: it replaces what it created before.
public static class BuildCombat
{
    const string PrefabDir = "Assets/_Project/Prefabs";
    const string MatDir = "Assets/_Project/VFX/Materials";
    const string AngelPath = PrefabDir + "/Angel.prefab";
    const string ShotPath = PrefabDir + "/AngelShot.prefab";
    const string ImpactPath = PrefabDir + "/PrismaticImpact.prefab";

    static readonly Color Ink = new(0.30f, 0.19f, 0.09f, 0.92f);
    static readonly Color Chalk = new(0.62f, 0.2f, 0.12f, 0.9f);

    public static string All()
    {
        var impact = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactPath);
        var shot = BuildShot(impact);
        var angel = BuildAngel(shot, impact);
        if (!angel) return "Angel (1) not found and no existing prefab";

        var player = GameObject.Find("PlayerVeilWoman");
        if (!player.GetComponent<PlayerHealth>()) player.AddComponent<PlayerHealth>();

        foreach (var n in new[] { "Angel", "Angel (1)", "Angel (2)" })
        {
            var g = GameObject.Find(n);
            if (g) Object.DestroyImmediate(g);
        }

        var old = GameObject.Find("AngelSpawner");
        if (old) Object.DestroyImmediate(old);
        var spawnerGo = new GameObject("AngelSpawner");
        var spawner = spawnerGo.AddComponent<EnemySpawner>();
        spawner.angelPrefab = angel;
        spawner.player = player.transform;

        BuildHud();

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return "ok";
    }

    static EnemyProjectile BuildShot(GameObject impact)
    {
        var core = Mat("M_AngelShotCore", "Universal Render Pipeline/Unlit", m =>
            m.SetColor("_BaseColor", new Color(2.4f, 1.1f, 0.35f)));
        var trailMat = Mat("M_AngelShotTrail", "Sprites/Default", m => m.color = Color.white);

        var root = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        root.name = "AngelShot";
        Object.DestroyImmediate(root.GetComponent<Collider>());
        root.transform.localScale = Vector3.one * 0.5f;
        var mr = root.GetComponent<MeshRenderer>();
        mr.sharedMaterial = core;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var trail = root.AddComponent<TrailRenderer>();
        trail.sharedMaterial = trailMat;
        trail.time = 0.35f;
        trail.widthMultiplier = 0.4f;
        trail.widthCurve = AnimationCurve.EaseInOut(0, 1, 1, 0);
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.85f, 0.5f), 0), new GradientColorKey(new Color(0.8f, 0.3f, 0.1f), 1) },
            new[] { new GradientAlphaKey(0.9f, 0), new GradientAlphaKey(0f, 1) });
        trail.colorGradient = g;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(root.transform, false);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.6f, 0.25f);
        light.range = 4f;
        light.intensity = 3f;

        var proj = root.AddComponent<EnemyProjectile>();
        proj.impactPrefab = impact;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, ShotPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<EnemyProjectile>();
    }

    static EnemyController BuildAngel(EnemyProjectile shot, GameObject impact)
    {
        var source = GameObject.Find("Angel (1)");
        if (!source) return AssetDatabase.LoadAssetAtPath<EnemyController>(AngelPath);

        var root = Object.Instantiate(source);
        root.name = "Angel";
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = LayerMask.NameToLayer("Enemy");
        root.tag = "Enemy";

        var b = new Bounds(root.transform.position, Vector3.zero);
        bool first = true;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        var col = root.AddComponent<SphereCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.radius = Mathf.Min(b.extents.x, b.extents.y, b.extents.z) * 0.8f;

        var muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(root.transform, false);
        muzzle.localPosition = col.center + Vector3.forward * (col.radius + 0.5f);

        var ec = root.GetComponent<EnemyController>();
        if (!ec) ec = root.AddComponent<EnemyController>();
        ec.projectilePrefab = shot;
        ec.muzzle = muzzle;
        ec.deathVfxPrefab = impact;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, AngelPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<EnemyController>();
    }

    static Material Mat(string name, string shader, System.Action<Material> setup)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
        }
        setup(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------------- HUD ----------------

    static void BuildHud()
    {
        var old = GameObject.Find("DaVinciHUD");
        if (old) Object.DestroyImmediate(old);

        var go = new GameObject("DaVinciHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.layer = LayerMask.NameToLayer("UI");
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        var hud = go.AddComponent<DaVinciHUD>();
        var root = (RectTransform)go.transform;
        hud.canvasRect = root;

        // Vignette across the whole screen.
        var vig = Raw(root, "Vignette");
        Stretch(vig.rectTransform);
        hud.vignette = vig;

        // Scan circle and lock marker, centred.
        hud.reticle = Graphic<InkReticle>(root, "ScanReticle", Vector2.one * 0.5f, Vector2.zero, new Vector2(600, 600));
        hud.reticle.color = Ink;
        hud.reticle.accentColor = Chalk;
        hud.targetMarker = Graphic<InkTargetMarker>(root, "TargetMarker", Vector2.one * 0.5f, Vector2.zero, new Vector2(120, 120));
        hud.targetMarker.color = Chalk;

        // Top-left: title note with a mirror-written line beneath it.
        var tl = Panel(root, "TitleNote", new Vector2(0, 1), new Vector2(30, -24), new Vector2(560, 140));
        Label(tl, "Title", "Seraph's First Stand", 40, TextAnchor.MiddleLeft, new Vector2(34, -20), new Vector2(500, 60), Ink);
        var mirror = Label(tl, "MirrorNote", "il primo baluardo del serafino", 22, TextAnchor.MiddleLeft,
            new Vector2(34, -78), new Vector2(500, 40), new Color(Ink.r, Ink.g, Ink.b, 0.5f));
        mirror.rectTransform.localScale = new Vector3(-1, 1, 1);
        mirror.rectTransform.pivot = new Vector2(0.5f, 1f);
        mirror.rectTransform.anchoredPosition = new Vector2(34 + 250, -78);

        // Bottom-left: health scale.
        var bl = Panel(root, "VitaNote", new Vector2(0, 0), new Vector2(30, 24), new Vector2(600, 170));
        Label(bl, "VitaLabel", "Vita", 40, TextAnchor.MiddleLeft, new Vector2(40, -14), new Vector2(200, 60), Ink);
        hud.healthValue = Label(bl, "VitaValue", "100", 36, TextAnchor.MiddleRight, new Vector2(400, -16), new Vector2(160, 60), Chalk);
        var bar = Graphic<InkHealthBar>(bl, "VitaScale", new Vector2(0, 1), new Vector2(40, -84), new Vector2(520, 30));
        bar.rectTransform.pivot = new Vector2(0, 1);
        bar.color = Ink;
        bar.fillColor = Chalk;
        hud.healthBar = bar;

        // Top-right: wave and fallen count.
        var tr = Panel(root, "OndaNote", new Vector2(1, 1), new Vector2(-30, -24), new Vector2(440, 150));
        hud.waveText = Label(tr, "Onda", "Onda I", 46, TextAnchor.MiddleRight, new Vector2(20, -18), new Vector2(380, 64), Ink);
        hud.killsText = Label(tr, "Caduti", "angeli caduti · 0", 26, TextAnchor.MiddleRight, new Vector2(20, -84), new Vector2(380, 44), Chalk);

        // Wave banner.
        hud.bannerText = Label(root, "WaveBanner", "Onda I", 96, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1200, 140), Ink, new Vector2(0.5f, 0.78f));
        hud.bannerSubText = Label(root, "WaveSubtitle", "", 32, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1200, 60), Chalk, new Vector2(0.5f, 0.70f));

        // Hint.
        hud.hintText = Label(root, "Hint", "hold the left mouse to loose your light", 28, TextAnchor.MiddleCenter,
            Vector2.zero, new Vector2(1000, 50), Ink, new Vector2(0.5f, 0.12f));

        // Game over.
        var over = new GameObject("Finis", typeof(RectTransform), typeof(CanvasGroup));
        over.transform.SetParent(root, false);
        Stretch((RectTransform)over.transform);
        var overBg = Raw((RectTransform)over.transform, "Paper");
        Stretch(overBg.rectTransform);
        overBg.color = new Color(0.93f, 0.87f, 0.74f, 0.55f);
        Label((RectTransform)over.transform, "FinisTitle", "Finis.", 140, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1200, 220), Ink, new Vector2(0.5f, 0.56f));
        Label((RectTransform)over.transform, "FinisSub", "press R to begin anew", 36, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1200, 70), Chalk, new Vector2(0.5f, 0.42f));
        hud.gameOverGroup = over.GetComponent<CanvasGroup>();
        hud.gameOverGroup.blocksRaycasts = false;
        hud.gameOverGroup.interactable = false;

        hud.parchmentPanels = new[] { tl.GetComponent<RawImage>(), bl.GetComponent<RawImage>(), tr.GetComponent<RawImage>() };
    }

    static RectTransform Panel(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var img = Raw(parent, name);
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    static RawImage Raw(RectTransform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<RawImage>();
        img.raycastTarget = false;
        return img;
    }

    static T Graphic<T>(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size) where T : UnityEngine.UI.Graphic
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var g = go.GetComponent<T>();
        g.raycastTarget = false;
        return g;
    }

    // Labels inside panels are placed from the panel's top-left corner.
    static Text Label(RectTransform parent, string name, string text, int size, TextAnchor align,
        Vector2 pos, Vector2 box, Color color, Vector2? anchor = null)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        Vector2 a = anchor ?? new Vector2(0, 1);
        rt.anchorMin = rt.anchorMax = a;
        rt.pivot = anchor.HasValue ? new Vector2(0.5f, 0.5f) : new Vector2(0, 1);
        rt.anchoredPosition = pos;
        rt.sizeDelta = box;
        var t = go.GetComponent<Text>();
        t.text = text;
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
