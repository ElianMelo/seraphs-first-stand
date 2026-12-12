using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The scan zone: a freehand circle with a faint Vitruvian square, a scale of ticks around the
// rim, a construction line to the locked angel and small chevrons pointing at angels outside it.
[RequireComponent(typeof(CanvasRenderer))]
public class InkReticle : MaskableGraphic
{
    public float radius = 270f;
    public float strokeWidth = 2.6f;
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
        Color faint = new(ink.r, ink.g, ink.b, ink.a * 0.35f);
        float r = radius * (1f - 0.03f * lockAmount + 0.015f * firePulse);
        Vector2 c = Vector2.zero;
        const float TwoPi = Mathf.PI * 2f;

        // Main circle drawn twice, ends overlapping, as a pen would.
        InkStroke.Arc(vh, c, r, 0.35f, TwoPi + 0.3f, strokeWidth, ink, 1f, 2.5f, 128);
        InkStroke.Arc(vh, c, r * 1.012f, 2.2f, TwoPi - 0.5f, strokeWidth * 0.45f, faint, 2f, 3f, 128);

        // Faint square around the figure, lines running past the corners like drafting marks.
        float s = r * 0.86f;
        float over = 14f;
        InkStroke.Line(vh, new(-s - over, s), new(s + over, s), 1.2f, faint, 3f);
        InkStroke.Line(vh, new(-s - over, -s), new(s + over, -s), 1.2f, faint, 4f);
        InkStroke.Line(vh, new(-s, -s - over), new(-s, s + over), 1.2f, faint, 5f);
        InkStroke.Line(vh, new(s, -s - over), new(s, s + over), 1.2f, faint, 6f);

        // Tick scale around the rim; denser near the quarter marks, like the notebook rulers.
        for (int i = 0; i < 48; i++)
        {
            float a = i / 48f * TwoPi;
            bool major = i % 12 == 0;
            bool minor = i % 3 == 0;
            float len = major ? 16f : minor ? 8f : 4f;
            Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
            InkStroke.Line(vh, dir * (r + 3f), dir * (r + 3f + len), major ? 2f : 1.1f,
                major ? ink : faint, 10f + i, 0.3f, 3);
        }

        // Centre mark: small circle and broken cross hairs.
        InkStroke.Arc(vh, c, 9f, 0f, TwoPi + 0.4f, 1.6f, ink, 7f, 0.6f, 32);
        float g0 = 16f, g1 = 30f;
        InkStroke.Line(vh, new(g0, 0), new(g1, 0), 1.6f, ink, 8f, 0.4f, 4);
        InkStroke.Line(vh, new(-g0, 0), new(-g1, 0), 1.6f, ink, 9f, 0.4f, 4);
        InkStroke.Line(vh, new(0, g0), new(0, g1), 1.6f, ink, 10f, 0.4f, 4);
        InkStroke.Line(vh, new(0, -g0), new(0, -g1), 1.6f, ink, 11f, 0.4f, 4);

        // Construction line to the locked target, drawn as dashes.
        if (lockAmount > 0.01f && lockOffset.sqrMagnitude > 900f)
        {
            Color dash = new(accentColor.r, accentColor.g, accentColor.b, accentColor.a * 0.6f * lockAmount);
            Vector2 dir = lockOffset.normalized;
            float len = lockOffset.magnitude - 40f;
            for (float d = 34f; d < len; d += 16f)
                InkStroke.Line(vh, dir * d, dir * Mathf.Min(d + 8f, len), 1.3f, dash, d, 0.2f, 2);
        }

        // Chevrons on the rim pointing toward angels that are outside the zone.
        foreach (float a in rimMarkerAngles)
        {
            Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 side = new(-dir.y, dir.x);
            Vector2 tip = dir * (r + 48f);
            Vector2 back = dir * (r + 28f);
            InkStroke.Line(vh, back + side * 12f, tip, 2.8f, accentColor, a * 5f, 0.3f, 4);
            InkStroke.Line(vh, back - side * 12f, tip, 2.8f, accentColor, a * 7f, 0.3f, 4);
        }
    }
}
