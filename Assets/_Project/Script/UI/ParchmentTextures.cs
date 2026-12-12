using UnityEngine;

// Procedural paper textures so the HUD needs no image assets.
public static class ParchmentTextures
{
    // Aged paper with a stained, ragged edge that fades to transparent.
    public static Texture2D Panel(int width, int height, int seed)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            name = "Parchment"
        };
        var px = new Color[width * height];
        Color paper = new(0.93f, 0.87f, 0.74f);
        Color stain = new(0.72f, 0.58f, 0.38f);
        float s = seed * 17.3f;

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float u = x / (float)(width - 1), v = y / (float)(height - 1);
            float n = Fbm(u * 6f + s, v * 3f + s);
            float edge = Mathf.Min(Mathf.Min(u, 1f - u) * width, Mathf.Min(v, 1f - v) * height) / 24f;
            float ragged = edge + (Fbm(u * 18f + s * 2f, v * 18f) - 0.5f) * 0.9f;
            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ragged));
            float darken = Mathf.Clamp01(1f - edge * 0.6f) * 0.55f + (n - 0.5f) * 0.5f;
            Color c = Color.Lerp(paper, stain, Mathf.Clamp01(darken));
            c.a = alpha * 0.88f;
            px[y * width + x] = c;
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // Soft sepia darkening toward the screen edges.
    public static Texture2D Vignette(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            name = "Vignette"
        };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = x / (float)(size - 1) * 2f - 1f, v = y / (float)(size - 1) * 2f - 1f;
            float d = Mathf.Sqrt(u * u + v * v) / 1.414f;
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, d));
            px[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    private static float Fbm(float x, float y)
    {
        float sum = 0f, amp = 0.5f;
        for (int i = 0; i < 4; i++)
        {
            sum += Mathf.PerlinNoise(x, y) * amp;
            x *= 2f; y *= 2f; amp *= 0.5f;
        }
        return sum / 0.9375f;
    }
}
