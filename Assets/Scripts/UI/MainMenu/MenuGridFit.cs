using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Keeps the authored column count when the menu viewport changes width.</summary>
[DisallowMultipleComponent]
public sealed class MenuGridFit : UIBehaviour
{
    [SerializeField] private GridLayoutGroup _grid;

    protected override void OnEnable() => Fit();
    protected override void OnRectTransformDimensionsChange() => Fit();

    private void Fit()
    {
        if (_grid == null || transform is not RectTransform view || view.rect.width <= 0f)
            return;

        int columns = Mathf.Max(1, _grid.constraintCount);
        float width = (view.rect.width - _grid.padding.horizontal - _grid.spacing.x * (columns - 1)) / columns;
        if (width > 0f && Mathf.Abs(width - _grid.cellSize.x) > .1f)
            _grid.cellSize = new Vector2(width, _grid.cellSize.y);
    }
}
