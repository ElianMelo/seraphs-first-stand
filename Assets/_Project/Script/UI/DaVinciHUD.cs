using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// Drives the HUD: scan circle, lock marker, health scale, wave and kill notes. Styled like
// Leonardo's chalk studies on dark prepared paper: warm white and sanguine strokes over soft dark
// scrims, so text keeps its contrast whatever sky or swarm is behind it.
public class DaVinciHUD : MonoBehaviour
{
    [Header("Fonts")]
    [Tooltip("Hand-lettered display font for large titles. If empty, the first installed OS font from the list is used.")]
    public Font font;
    public string[] osFontPreference = { "Segoe Script", "Lucida Handwriting", "Ink Free", "Brush Script MT" };
    [Tooltip("Readable serif for small text and numbers. If empty, the first installed OS font from the list is used.")]
    public Font bodyFont;
    public string[] osBodyFontPreference = { "Palatino Linotype", "Constantia", "Book Antiqua", "Georgia" };
    [Tooltip("Texts that use the display font; every other text uses the body font.")]
    public Text[] displayTexts;

    [Header("Parts")]
    public RectTransform canvasRect;
    public InkReticle reticle;
    public InkTargetMarker targetMarker;
    public InkHealthBar healthBar;
    public Text healthValue;
    public Text waveText;
    public Text killsText;
    public Text bannerText;
    public Text bannerSubText;
    public Text hintText;
    public CanvasGroup gameOverGroup;
    public RawImage vignette;
    [Tooltip("Soft dark backings behind the corner notes.")]
    public RawImage[] scrims;
    public RawImage bannerScrim;
    public RawImage hintScrim;

    [Header("Look")]
    public Color vignetteColor = new(0.33f, 0.21f, 0.1f, 0.18f);
    public Color scrimColor = new(0.07f, 0.055f, 0.045f, 0.62f);
    public Color damageColor = new(0.6f, 0.12f, 0.06f, 0.75f);
    public int maxRimMarkers = 8;

    private PlayerAttackController attack;
    private PlayerHealth health;
    private EnemySpawner spawner;
    private Camera cam;

    private float lockAmount;
    private float firePulse;
    private float damageFlash;
    private float targetFill = 1f;
    private float ghostFill = 1f;
    private float ghostDelay;
    private float bannerTime = 99f;
    private float hintTime;
    private float gameOverAlpha;
    private Vector3 targetAim;

    private void Awake()
    {
        ApplyFont();
        if (vignette) vignette.texture = ParchmentTextures.Vignette(256);
        var scrimTex = ParchmentTextures.Scrim(128, 64);
        foreach (var s in scrims) Backing(s, scrimTex, scrimColor.a);
        Backing(bannerScrim, scrimTex, 0f);
        Backing(hintScrim, scrimTex, 0f);
    }

    private void Backing(RawImage img, Texture tex, float alpha)
    {
        if (!img) return;
        img.texture = tex;
        img.color = Fade(scrimColor, alpha);
    }

    private void ApplyFont()
    {
        if (!font) font = OsFont(osFontPreference);
        if (!bodyFont) bodyFont = OsFont(osBodyFontPreference);
        foreach (var t in GetComponentsInChildren<Text>(true))
            t.font = displayTexts.Contains(t) ? font : bodyFont;
    }

    private static Font OsFont(string[] preference)
    {
        var installed = Font.GetOSInstalledFontNames();
        string pick = preference.FirstOrDefault(f => installed.Contains(f));
        return pick != null
            ? Font.CreateDynamicFontFromOSFont(pick, 32)
            : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private void Start()
    {
        cam = Camera.main;
        attack = PlayerAttackController.Instance ? PlayerAttackController.Instance : FindFirstObjectByType<PlayerAttackController>();
        health = FindFirstObjectByType<PlayerHealth>();
        spawner = FindFirstObjectByType<EnemySpawner>();

        if (health)
        {
            health.OnHealthChanged += HandleHealth;
            health.OnDamaged += () => damageFlash = 1f;
            health.OnDeath += () => bannerTime = 99f;
            HandleHealth(health.Health, health.maxHealth);
        }
        if (spawner)
        {
            spawner.OnWaveStarted += HandleWave;
            spawner.OnKillsChanged += k => killsText.text = $"angeli caduti · {k}";
        }
        waveText.text = "Onda —";
        killsText.text = "angeli caduti · 0";
        bannerText.color = Fade(bannerText.color, 0f);
        bannerSubText.color = Fade(bannerSubText.color, 0f);
        gameOverGroup.alpha = 0f;
    }

    private void HandleHealth(float current, float max)
    {
        targetFill = max > 0f ? current / max : 0f;
        ghostDelay = 0.5f;
        healthValue.text = $"{Mathf.CeilToInt(current)}";
    }

    private void HandleWave(int wave)
    {
        string roman = ToRoman(wave);
        waveText.text = $"Onda {roman}";
        bannerText.text = $"Onda {roman}";
        bannerSubText.text = wave == 1 ? "the host descends from the heavens" : "more wings upon the wind";
        bannerTime = 0f;
    }

    private void Update()
    {
        if (!cam) cam = Camera.main;
        float dt = Time.unscaledDeltaTime;

        UpdateReticle(dt);
        UpdateHealth(dt);
        UpdateBanner(dt);
        UpdateEffects(dt);
    }

    private void UpdateReticle(float dt)
    {
        if (!attack || !cam) return;
        float canvasH = canvasRect.rect.height;
        float scale = canvasH / Screen.height;
        reticle.radius = attack.scanRadius * canvasH;

        var angels = AngelSwarm.Instance;
        var target = attack.isActiveAndEnabled ? attack.CurrentTarget : AngelHandle.None;
        bool locked = angels && angels.TryGetAimPoint(target, out targetAim);
        lockAmount = Mathf.MoveTowards(lockAmount, locked ? 1f : 0f, dt * 6f);
        firePulse = attack.IsFiring ? Mathf.PingPong(Time.time * 14f, 1f) : Mathf.MoveTowards(firePulse, 0f, dt * 6f);

        Vector2 centre = new(Screen.width * 0.5f, Screen.height * 0.5f);
        if (locked)
        {
            Vector3 sp = cam.WorldToScreenPoint(targetAim);
            Vector2 offset = ((Vector2)sp - centre) * scale;
            targetMarker.rectTransform.anchoredPosition = offset;
            targetMarker.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 2f) * 8f);
            // Fit the brackets around the angel's projected size.
            Vector3 edge = cam.WorldToScreenPoint(targetAim + cam.transform.up * angels.Radius);
            float projected = Mathf.Abs(edge.y - sp.y) * 2.4f * scale;
            targetMarker.size = Mathf.Clamp(projected, 36f, 240f);
            reticle.lockOffset = offset;
        }
        targetMarker.color = Fade(targetMarker.color, lockAmount);
        targetMarker.Refresh();

        // Chevrons for angels that are not inside the circle.
        reticle.rimMarkerAngles.Clear();
        float radiusPx = attack.ScanRadiusPixels;
        for (int i = 0; angels && i < angels.Capacity; i++)
        {
            if (reticle.rimMarkerAngles.Count >= maxRimMarkers) break;
            if (!angels.IsAlive(i)) continue;
            Vector3 sp = cam.WorldToScreenPoint(angels.AimPoint(i));
            Vector2 d = (Vector2)sp - centre;
            if (sp.z < 0f) d = -d;
            else if (d.magnitude <= radiusPx) continue;
            reticle.rimMarkerAngles.Add(Mathf.Atan2(d.y, d.x));
        }

        reticle.lockAmount = lockAmount;
        reticle.firePulse = firePulse;
        reticle.Refresh();

        if (hintText)
        {
            if (attack.IsFiring) hintTime = Mathf.Max(hintTime, 6f);
            hintTime += dt;
            float hintA = Mathf.Clamp01(1f - (hintTime - 6f) / 1.5f);
            hintText.color = Fade(hintText.color, hintA);
            if (hintScrim) hintScrim.color = Fade(scrimColor, scrimColor.a * 0.8f * hintA);
        }
    }

    private void UpdateHealth(float dt)
    {
        ghostDelay -= dt;
        if (ghostDelay <= 0f) ghostFill = Mathf.MoveTowards(ghostFill, targetFill, dt * 0.6f);
        if (ghostFill < targetFill) ghostFill = targetFill;
        float shown = Mathf.MoveTowards(healthBar.fill, targetFill, dt * 2f);
        if (!Mathf.Approximately(shown, healthBar.fill) || !Mathf.Approximately(ghostFill, healthBar.ghostFill))
        {
            healthBar.fill = shown;
            healthBar.ghostFill = ghostFill;
            healthBar.Refresh();
        }
    }

    private void UpdateBanner(float dt)
    {
        bannerTime += dt;
        // fade in 0.6s, hold, fade out by 3.2s
        float a = Mathf.Clamp01(bannerTime / 0.6f) * Mathf.Clamp01((3.2f - bannerTime) / 0.8f);
        bannerText.color = Fade(bannerText.color, a);
        bannerSubText.color = Fade(bannerSubText.color, a);
        if (bannerScrim) bannerScrim.color = Fade(scrimColor, scrimColor.a * a);
    }

    private void UpdateEffects(float dt)
    {
        damageFlash = Mathf.MoveTowards(damageFlash, 0f, dt * 2.5f);
        if (vignette) vignette.color = Color.Lerp(vignetteColor, damageColor, damageFlash);

        bool dead = health && health.IsDead;
        gameOverAlpha = Mathf.MoveTowards(gameOverAlpha, dead ? 1f : 0f, dt * 0.8f);
        gameOverGroup.alpha = gameOverAlpha;
        reticle.color = Fade(reticle.color, dead ? 0.3f : 0.9f);
    }

    private static Color Fade(Color c, float a) => new(c.r, c.g, c.b, a);

    private static string ToRoman(int n)
    {
        if (n <= 0 || n > 3999) return n.ToString();
        int[] v = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
        string[] s = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < v.Length; i++)
            while (n >= v[i]) { sb.Append(s[i]); n -= v[i]; }
        return sb.ToString();
    }
}
