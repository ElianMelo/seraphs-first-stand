using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Builds hand-drawn looking pen strokes for UI meshes: uneven width, tapered ends, soft edges.
public static class InkStroke
{
    private static readonly List<Vector2> Scratch = new();

    public static void Add(VertexHelper vh, IList<Vector2> pts, float width, Color color,
        float seed = 0f, float widthNoise = 0.35f, float feather = 1.1f, bool taper = true)
    {
        int n = pts.Count;
        if (n < 2) return;
        int start = vh.currentVertCount;
        Color32 solid = color;
        Color32 clear = new Color(color.r, color.g, color.b, 0f);

        for (int i = 0; i < n; i++)
        {
            Vector2 prev = pts[Mathf.Max(0, i - 1)];
            Vector2 next = pts[Mathf.Min(n - 1, i + 1)];
            Vector2 t = (next - prev).normalized;
            Vector2 nrm = new(-t.y, t.x);

            float u = i / (float)(n - 1);
            float taperK = taper ? Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(Mathf.Min(u, 1f - u) * 6f)) : 1f;
            float noise = 1f + (Mathf.PerlinNoise(seed * 13.7f, i * 0.21f) - 0.5f) * 2f * widthNoise;
            float half = width * 0.5f * taperK * noise;

            Vector2 p = pts[i];
            vh.AddVert(p - nrm * (half + feather), clear, Vector4.zero);
            vh.AddVert(p - nrm * half, solid, Vector4.zero);
            vh.AddVert(p + nrm * half, solid, Vector4.zero);
            vh.AddVert(p + nrm * (half + feather), clear, Vector4.zero);
        }

        for (int i = 0; i < n - 1; i++)
        {
            int a = start + i * 4, b = a + 4;
            for (int k = 0; k < 3; k++)
            {
                vh.AddTriangle(a + k, b + k, b + k + 1);
                vh.AddTriangle(a + k, b + k + 1, a + k + 1);
            }
        }
    }

    // A slightly wobbly line, as if ruled by hand.
    public static void Line(VertexHelper vh, Vector2 from, Vector2 to, float width, Color color,
        float seed = 0f, float wobble = 1f, int segments = 12)
    {
        Scratch.Clear();
        Vector2 d = to - from;
        Vector2 nrm = new Vector2(-d.y, d.x).normalized;
        for (int i = 0; i <= segments; i++)
        {
            float u = i / (float)segments;
            float off = (Mathf.PerlinNoise(seed * 7.1f, u * 3f) - 0.5f) * 2f * wobble;
            Scratch.Add(from + d * u + nrm * off);
        }
        Add(vh, Scratch, width, color, seed);
    }

    // An arc whose radius drifts a little, like a freehand or compass-and-pen circle.
    public static void Arc(VertexHelper vh, Vector2 centre, float radius, float startRad, float sweepRad,
        float width, Color color, float seed = 0f, float wobble = 2f, int segments = 96)
    {
        Scratch.Clear();
        for (int i = 0; i <= segments; i++)
        {
            float a = startRad + sweepRad * i / segments;
            float r = radius + (Mathf.PerlinNoise(seed * 3.3f, a * 1.1f) - 0.5f) * 2f * wobble;
            Scratch.Add(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
        }
        Add(vh, Scratch, width, color, seed);
    }

    // Parallel diagonal hatching inside a rectangle, the shading style of the notebooks.
    public static void Hatch(VertexHelper vh, Rect r, float spacing, float width, Color color, float seed = 0f)
    {
        if (r.width <= 0f || r.height <= 0f) return;
        int idx = 0;
        for (float x = r.xMin - r.height; x < r.xMax; x += spacing, idx++)
        {
            float x0 = Mathf.Max(x, r.xMin);
            float x1 = Mathf.Min(x + r.height, r.xMax);
            if (x1 <= x0) continue;
            Vector2 a = new(x0, r.yMin + (x0 - x));
            Vector2 b = new(x1, r.yMin + (x1 - x));
            float jitter = (Mathf.PerlinNoise(seed, idx * 0.37f) - 0.5f) * spacing * 0.4f;
            Line(vh, a + Vector2.right * jitter, b, width, color, seed + idx, 0.4f, 4);
        }
    }
}
