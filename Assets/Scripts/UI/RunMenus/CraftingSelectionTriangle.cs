using UnityEngine;
using UnityEngine.UI;

/// <summary>Click-through outlined caret for the actively selected crafting slot.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CraftingSelectionTriangle : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = GetPixelAdjustedRect();
        Vector2[] points =
        {
            new(rect.xMin, rect.yMin), new(rect.xMin, rect.yMax), new(rect.xMax, rect.center.y),
            new(rect.xMin + 3f, rect.yMin + 7f), new(rect.xMin + 3f, rect.yMax - 7f),
            new(rect.xMax - 4f, rect.center.y)
        };
        foreach (Vector2 point in points)
            mesh.AddVert(point, color, Vector2.zero);
        for (int i = 0; i < 3; i++)
        {
            int next = (i + 1) % 3;
            mesh.AddTriangle(i, next, i + 3);
            mesh.AddTriangle(next, next + 3, i + 3);
        }
    }
}
