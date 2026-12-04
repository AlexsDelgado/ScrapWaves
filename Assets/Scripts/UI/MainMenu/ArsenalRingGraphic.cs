using UnityEngine;
using UnityEngine.UI;

/// <summary>Non-interactive stroke behind the authored Arsenal slots.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ArsenalRingGraphic : Graphic
{
    [SerializeField, Min(1)] private float _strokeWidth = 2f;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        const int segments = 80;
        var radius = rect.size * .5f - Vector2.one * _strokeWidth;
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            var unit = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            mesh.AddVert(rect.center + Vector2.Scale(unit, radius), color, Vector2.zero);
            mesh.AddVert(rect.center + Vector2.Scale(unit, radius - Vector2.one * _strokeWidth), color, Vector2.zero);
            if (i == 0) continue;
            int n = i * 2;
            mesh.AddTriangle(n - 2, n - 1, n);
            mesh.AddTriangle(n, n - 1, n + 1);
        }
    }
}
