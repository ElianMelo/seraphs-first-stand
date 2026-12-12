using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The scan zone: a light freehand circle with a few compass ticks, a dashed construction line to
// the locked angel and small chevrons pointing at angels outside it.
[RequireComponent(typeof(CanvasRenderer))]
public class InkReticle : MaskableGraphic
{
    public float radius = 270f;
    public float strokeWidth = 1.3f;
    public Color accentColor = new(0.62f, 0.2f, 0.12f, 0.9f);

    [HideInInspector] public float lockAmount;
    [HideInInspector] public float firePulse;
    [HideInInspector] public Vector2 lockOffset;
    public readonly List<float> rimMarkerAngles = new();

    public void Refresh() => SetVerticesDirty();

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Color ink = Color.Lerp(color, accentColor, lockAmount);
        Color faint = new(ink.r, ink.g, ink.b, ink.a * 0.4f);
        float r = radius * (1f - 0.03f * lockAmount + 0.015f * firePulse);
        Vector2 c = Vector2.zero;
        const float TwoPi = Mathf.PI * 2f;

        // Single freehand circle, ends slightly overlapping as a pen would.
        InkStroke.Arc(vh, c, r, 0.35f, TwoPi + 0.2f, strokeWidth, ink, 1f, 1.5f, 128);

        // Sparse compass ticks: quarters plus faint eighths.
        for (int i = 0; i < 8; i++)
        {
            float a = i / 8f * TwoPi;
            bool major = i % 2 == 0;
            Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
            InkStroke.Line(vh, dir * (r + 2f), dir * (r + 2f + (major ? 9f : 5f)), strokeWidth * 0.8f,
                major ? ink : faint, 10f + i, 0.2f, 3);
        }

        // Centre mark: a dot-sized ring and four short hairs.
        InkStroke.Arc(vh, c, 5f, 0f, TwoPi + 0.3f, strokeWidth * 0.7f, ink, 7f, 0.3f, 24);
        float g0 = 10f, g1 = 18f;
        InkStroke.Line(vh, new(g0, 0), new(g1, 0), strokeWidth * 0.7f, faint, 8f, 0.2f, 3);
        InkStroke.Line(vh, new(-g0, 0), new(-g1, 0), strokeWidth * 0.7f, faint, 9f, 0.2f, 3);
        InkStroke.Line(vh, new(0, g0), new(0, g1), strokeWidth * 0.7f, faint, 10f, 0.2f, 3);
        InkStroke.Line(vh, new(0, -g0), new(0, -g1), strokeWidth * 0.7f, faint, 11f, 0.2f, 3);

        // Construction line to the locked target, drawn as sparse dashes.
        if (lockAmount > 0.01f && lockOffset.sqrMagnitude > 900f)
        {
            Color dash = new(accentColor.r, accentColor.g, accentColor.b, accentColor.a * 0.4f * lockAmount);
            Vector2 dir = lockOffset.normalized;
            float len = lockOffset.magnitude - 30f;
            for (float d = 24f; d < len; d += 18f)
                InkStroke.Line(vh, dir * d, dir * Mathf.Min(d + 6f, len), strokeWidth * 0.6f, dash, d, 0.1f, 2);
        }

        // Small chevrons on the rim pointing toward angels that are outside the zone.
        foreach (float a in rimMarkerAngles)
        {
            Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 side = new(-dir.y, dir.x);
            Vector2 tip = dir * (r + 28f);
            Vector2 back = dir * (r + 18f);
            InkStroke.Line(vh, back + side * 7f, tip, strokeWidth, accentColor, a * 5f, 0.2f, 3);
            InkStroke.Line(vh, back - side * 7f, tip, strokeWidth, accentColor, a * 7f, 0.2f, 3);
        }
    }
}
