using UnityEngine;
using UnityEngine.UI;

// Health drawn as a lightly ruled bar filled with red-chalk hatching. A lighter "ghost" trails behind recent damage.
[RequireComponent(typeof(CanvasRenderer))]
public class InkHealthBar : MaskableGraphic
{
    [Range(0f, 1f)] public float fill = 1f;
    [Range(0f, 1f)] public float ghostFill = 1f;
    public Color fillColor = new(0.95f, 0.55f, 0.42f, 0.95f);

    public void Refresh() => SetVerticesDirty();

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        float over = 6f;
        Color faint = new(color.r, color.g, color.b, color.a * 0.5f);

        // Frame: two thin rules running a little past the ends, short end caps.
        InkStroke.Line(vh, new(r.xMin - over, r.yMax), new(r.xMax + over, r.yMax), 1f, faint, 1f, 0.4f, 16);
        InkStroke.Line(vh, new(r.xMin - over * 0.5f, r.yMin), new(r.xMax + over * 0.6f, r.yMin), 1.1f, color, 2f, 0.4f, 16);
        InkStroke.Line(vh, new(r.xMin, r.yMin - 2f), new(r.xMin, r.yMax + 2f), 1f, faint, 3f, 0.3f, 3);
        InkStroke.Line(vh, new(r.xMax, r.yMin - 2f), new(r.xMax, r.yMax + 2f), 1f, faint, 4f, 0.3f, 3);

        float inset = 2f;
        Rect inner = new(r.xMin + inset, r.yMin + inset, r.width - inset * 2f, r.height - inset * 2f);

        if (ghostFill > fill)
        {
            Color ghost = new(fillColor.r, fillColor.g, fillColor.b, fillColor.a * 0.25f);
            Rect g = new(inner.xMin + inner.width * fill, inner.yMin, inner.width * (ghostFill - fill), inner.height);
            InkStroke.Hatch(vh, g, 6f, 0.8f, ghost, 20f);
        }

        Rect f = new(inner.xMin, inner.yMin, inner.width * fill, inner.height);
        InkStroke.Hatch(vh, f, 4f, 0.9f, fillColor, 10f);

        // Three marks underneath: empty, half, full.
        float y = r.yMin - 4f;
        for (int i = 0; i <= 2; i++)
        {
            float x = Mathf.Lerp(r.xMin, r.xMax, i * 0.5f);
            InkStroke.Line(vh, new(x, y), new(x, y - 5f), 0.9f, faint, 30f + i, 0.2f, 2);
        }
    }
}
