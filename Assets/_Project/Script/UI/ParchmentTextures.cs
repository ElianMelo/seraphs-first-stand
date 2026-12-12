using UnityEngine;

// Procedural textures so the HUD needs no image assets.
public static class ParchmentTextures
{
    // A rounded backing whose alpha falls off smoothly to zero at the edges, so it reads as a soft
    // shadow behind text rather than a box. White, so the RawImage colour sets its tint.
    public static Texture2D Scrim(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            name = "Scrim"
        };
        var px = new Color[width * height];
        float aspect = width / (float)height;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            // Distance outside a centred rounded rectangle, measured in units of the half-height.
            float u = Mathf.Abs(x / (float)(width - 1) * 2f - 1f) * aspect;
            float v = Mathf.Abs(y / (float)(height - 1) * 2f - 1f);
            float dx = Mathf.Max(u - (aspect - 1f), 0f), dy = v;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d));
            px[y * width + x] = new Color(1f, 1f, 1f, a);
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
}
