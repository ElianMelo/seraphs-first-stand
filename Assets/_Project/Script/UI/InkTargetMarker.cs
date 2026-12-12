using UnityEngine;
using UnityEngine.UI;

// Corner brackets and a small ring drawn around the locked angel.
[RequireComponent(typeof(CanvasRenderer))]
public class InkTargetMarker : MaskableGraphic
{
    public float size = 80f;

    public void Refresh() => SetVerticesDirty();

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        float h = size * 0.5f;
        float arm = size * 0.28f;
        for (int i = 0; i < 4; i++)
        {
            float sx = i % 2 == 0 ? 1f : -1f;
            float sy = i < 2 ? 1f : -1f;
            Vector2 corner = new(h * sx, h * sy);
            InkStroke.Line(vh, corner, corner - new Vector2(arm * sx, 0f), 2.4f, color, i * 3f, 0.5f, 5);
            InkStroke.Line(vh, corner, corner - new Vector2(0f, arm * sy), 2.4f, color, i * 3f + 1f, 0.5f, 5);
        }
        InkStroke.Arc(vh, Vector2.zero, size * 0.18f, 0.5f, Mathf.PI * 2f + 0.3f, 1.4f, color, 5f, 1f, 40);
    }
}
