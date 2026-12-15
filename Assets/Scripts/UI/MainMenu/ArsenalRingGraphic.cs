using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class ArsenalRingGraphic : Graphic
{
    [SerializeField, Min(1)] private float _strokeWidth = 2f;
    private readonly List<(Vector2 From, Vector2 To)> _lines = new();

    internal void SetArsenalCards(UnlockCardView[] weapons,
        IReadOnlyDictionary<(int, WeaponUpgradePath), UnlockCardView> paths)
    {
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = rectTransform.offsetMax = Vector2.zero;

        _lines.Clear();
        if (weapons.Length == 5)
        {
            Add(weapons[0], weapons[3]);
            Add(weapons[3], weapons[1]);
            Add(weapons[1], weapons[2]);
            Add(weapons[2], weapons[4]);
            Add(weapons[4], weapons[0]);
        }
        foreach (var entry in paths)
            Add(weapons[entry.Key.Item1], entry.Value);

        SetVerticesDirty();
    }

    private void Add(UnlockCardView from, UnlockCardView to)
    {
        if (from == null || to == null || !from.gameObject.activeSelf || !to.gameObject.activeSelf)
            return;
        var a = (RectTransform)from.transform;
        var b = (RectTransform)to.transform;
        _lines.Add(((a.anchorMin + a.anchorMax) * .5f, (b.anchorMin + b.anchorMax) * .5f));
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = GetPixelAdjustedRect();
        foreach ((Vector2 from, Vector2 to) in _lines)
        {
            Vector2 a = rect.min + Vector2.Scale(from, rect.size);
            Vector2 b = rect.min + Vector2.Scale(to, rect.size);
            Vector2 direction = (b - a).normalized;
            Vector2 thickness = new Vector2(-direction.y, direction.x) * (_strokeWidth * .5f);
            int n = mesh.currentVertCount;
            mesh.AddVert(a - thickness, color, Vector2.zero);
            mesh.AddVert(a + thickness, color, Vector2.zero);
            mesh.AddVert(b + thickness, color, Vector2.zero);
            mesh.AddVert(b - thickness, color, Vector2.zero);
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }
    }
}
