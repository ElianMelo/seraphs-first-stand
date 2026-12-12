using UnityEngine;
using UnityEngine.UI;

// Health drawn like the measuring scale under the Vitruvian figure: a ruled bar with ticks,
// filled with red-chalk hatching. A lighter "ghost" trails behind recent damage.
[RequireComponent(typeof(CanvasRenderer))]
public class InkHealthBar : MaskableGraphic
{
    [Range(0f, 1f)] public float fill = 1f;
    [Range(0f, 1f)] public float ghostFill = 1f;
    public Color fillColor = new(0.62f, 0.2f, 0.12f, 0.85f);

    public void Refresh() => SetVerticesDirty();

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        float over = 10f;

        // Frame: top and bottom rules running past the ends, short end caps.
        InkStroke.Line(vh, new(r.xMin - over, r.yMax), new(r.xMax + over, r.yMax), 2f, color, 1f, 0.8f, 20);
        InkStroke.Line(vh, new(r.xMin - over * 0.5f, r.yMin), new(r.xMax + over * 0.6f, r.yMin), 2.2f, color, 2f, 0.8f, 20);
        InkStroke.Line(vh, new(r.xMin, r.yMin - 4f), new(r.xMin, r.yMax + 4f), 1.8f, color, 3f, 0.5f, 4);
        InkStroke.Line(vh, new(r.xMax, r.yMin - 4f), new(r.xMax, r.yMax + 4f), 1.8f, color, 4f, 0.5f, 4);

        float inset = 3f;
        Rect inner = new(r.xMin + inset, r.yMin + inset, r.width - inset * 2f, r.height - inset * 2f);

        if (ghostFill > fill)
        {
            Color ghost = new(fillColor.r, fillColor.g, fillColor.b, fillColor.a * 0.3f);
            Rect g = new(inner.xMin + inner.width * fill, inner.yMin, inner.width * (ghostFill - fill), inner.height);
            InkStroke.Hatch(vh, g, 7f, 1.4f, ghost, 20f);
        }

        Rect f = new(inner.xMin, inner.yMin, inner.width * fill, inner.height);
        InkStroke.Hatch(vh, f, 5f, 1.8f, fillColor, 10f);

        // Scale underneath: tightly spaced ticks at each end, wider in the middle.
        float y = r.yMin - 8f;
        float[] marks = { 0f, 0.02f, 0.04f, 0.06f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 0.94f, 0.96f, 0.98f, 1f };
        for (int i = 0; i < marks.Length; i++)
        {
            float x = Mathf.Lerp(r.xMin, r.xMax, marks[i]);
            float len = (i == 0 || i == marks.Length - 1 || Mathf.Approximately(marks[i], 0.5f)) ? 12f : 7f;
            InkStroke.Line(vh, new(x, y), new(x, y - len), 1.4f, color, 30f + i, 0.3f, 3);
        }
        InkStroke.Line(vh, new(r.xMin, y), new(r.xMax, y), 1.2f, color, 50f, 0.6f, 20);
    }
}
