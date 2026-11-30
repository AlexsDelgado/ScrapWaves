using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>One non-interactive tooltip for all of the crafting menu's authored material rows.</summary>
[DisallowMultipleComponent]
public sealed class CraftingMaterialTooltip : MonoBehaviour
{
    private const float Delay = .18f;
    private const float Padding = 12f;
    private const float Margin = 8f;
    private const float CursorGap = 12f;
    private const float Width = 300f;
    private const float RowTop = 59f;
    private const float RowHeight = 33f;
    public const string SilhouetteFolder = "CraftingEnemySilhouettes/";

    private RectTransform _canvasRect;
    private RectTransform _panel;
    private TextMeshProUGUI _title;
    private TextMeshProUGUI _body;
    private TMP_FontAsset _font;
    private CraftingMaterialHoverTarget _target;
    private CraftingMaterialSources _sources;
    private float _showAt;
    private Vector2 _pointerPosition;
    private Camera _pointerCamera;
    private int _rowCount;

    private sealed class EnemyRow
    {
        public RectTransform Root;
        public Image Icon;
        public TextMeshProUGUI Label;
    }

    private readonly List<EnemyRow> _rows = new();
    private readonly Dictionary<string, Sprite> _silhouettes = new();

    public bool IsShowing => _panel != null && _panel.gameObject.activeInHierarchy;

    public void Configure(Canvas canvas, TMP_FontAsset font)
    {
        _canvasRect = canvas.transform as RectTransform;
        _font = font;
    }

    internal void Enter(CraftingMaterialHoverTarget target, PointerEventData pointer)
    {
        if (target != _target)
        {
            Hide();
            _target = target;
            _showAt = Time.unscaledTime + Delay;
        }
        Move(target, pointer);
    }

    internal void Move(CraftingMaterialHoverTarget target, PointerEventData pointer)
    {
        if (_target != target || pointer == null) return;
        _pointerPosition = pointer.position;
        _pointerCamera = pointer.enterEventCamera;
    }

    internal void Leave(CraftingMaterialHoverTarget target)
    {
        if (_target == target) Hide();
    }

    public void Hide()
    {
        _target = null;
        _pointerCamera = null;
        if (_panel != null) _panel.gameObject.SetActive(false);
    }

    private void OnDisable() => Hide();

    private void LateUpdate()
    {
        if (_target == null || !_target.isActiveAndEnabled || _canvasRect == null)
        {
            Hide();
            return;
        }
        if (Time.unscaledTime < _showAt) return;
        if (!IsShowing) Show();
        Position();
    }

    private void Show()
    {
        if (_panel == null) CreatePanel();
        _sources ??= CraftingMaterialSources.Build(gameObject.scene, message => Debug.LogWarning(message, this));
        _title.text = MaterialCatalog.GetDisplayName(_target.Material);
        var sources = _sources.Get(_target.Material);
        _body.text = sources.Count == 0 ? "No known enemy source" : "Dropped by:";
        _rowCount = sources.Count;
        for (int i = 0; i < sources.Count; i++)
        {
            if (i == _rows.Count) _rows.Add(CreateEnemyRow(i));
            EnemyRow row = _rows[i];
            var source = sources[i];
            if (!_silhouettes.TryGetValue(source.PrefabName, out Sprite sprite))
            {
                sprite = Resources.Load<Sprite>(SilhouetteFolder + source.PrefabName);
                _silhouettes.Add(source.PrefabName, sprite);
            }
            row.Label.text = source.Name;
            row.Icon.sprite = sprite;
            row.Icon.color = source.SilhouetteTint;
            row.Icon.enabled = sprite != null;
            // Adjust only the horizontal inset. The bottom offset gives this top-anchored label its height.
            var labelInset = row.Label.rectTransform.offsetMin;
            labelInset.x = sprite != null ? 40f : 0f;
            row.Label.rectTransform.offsetMin = labelInset;
            row.Root.gameObject.SetActive(true);
        }
        for (int i = sources.Count; i < _rows.Count; i++) _rows[i].Root.gameObject.SetActive(false);
        _panel.SetAsLastSibling();
        _panel.gameObject.SetActive(true);
    }

    private void Position()
    {
        Rect safe = _canvasRect.rect;
        float width = Mathf.Min(Width, Mathf.Max(1f, safe.width - Margin * 2f));
        float height = Mathf.Min(Mathf.Max(1f, safe.height - Margin * 2f), RowTop + Padding + _rowCount * RowHeight);
        _panel.sizeDelta = new Vector2(width, height);
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, _pointerPosition, _pointerCamera, out var cursor))
            _panel.anchoredPosition = Place(safe, cursor, _panel.sizeDelta) - safe.center;
    }

    // Top-left corner. Prefer below-right; flip at either screen edge and clamp.
    public static Vector2 Place(Rect canvas, Vector2 cursor, Vector2 size)
    {
        float x = cursor.x + CursorGap;
        float y = cursor.y - CursorGap;
        if (x + size.x > canvas.xMax - Margin) x = cursor.x - CursorGap - size.x;
        if (y - size.y < canvas.yMin + Margin) y = cursor.y + CursorGap + size.y;
        x = Mathf.Clamp(x, canvas.xMin + Margin, Mathf.Max(canvas.xMin + Margin, canvas.xMax - Margin - size.x));
        y = Mathf.Clamp(y, Mathf.Min(canvas.yMax - Margin, canvas.yMin + Margin + size.y), canvas.yMax - Margin);
        return new Vector2(x, y);
    }

    private void CreatePanel()
    {
        var root = new GameObject("Material Source Tooltip", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        root.layer = _canvasRect.gameObject.layer;
        root.SetActive(false);
        _panel = (RectTransform)root.transform;
        _panel.SetParent(_canvasRect, false);
        _panel.anchorMin = _panel.anchorMax = new Vector2(.5f, .5f);
        _panel.pivot = new Vector2(0f, 1f);
        var bg = root.GetComponent<Image>();
        bg.color = new Color32(24, 31, 28, 250);
        bg.raycastTarget = false;
        var outline = root.AddComponent<Outline>();
        outline.effectColor = new Color32(103, 135, 113, 235);
        outline.effectDistance = new Vector2(1, -1);
        var group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        _title = AddLabel(TopStrip(_panel, "Material", 8f, 26f), 21f, new Color32(240, 245, 237, 255));
        _title.fontStyle = FontStyles.Bold;
        _body = AddLabel(TopStrip(_panel, "Sources", 35f, 21f), 16f, new Color32(171, 192, 177, 255));
    }

    private EnemyRow CreateEnemyRow(int index)
    {
        var root = TopStrip(_panel, "Enemy Source", RowTop + index * RowHeight, RowHeight);
        var iconGo = new GameObject("Silhouette", typeof(RectTransform), typeof(Image));
        iconGo.layer = root.gameObject.layer;
        var rect = (RectTransform)iconGo.transform;
        rect.SetParent(root, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
        rect.pivot = new Vector2(0, .5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(29, 29);
        var icon = iconGo.GetComponent<Image>();
        icon.raycastTarget = false;
        icon.preserveAspect = true;

        var label = AddLabel(TopStrip(root, "Enemy Name", 0f, RowHeight, 0f), 17f, new Color32(222, 230, 224, 255));
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return new EnemyRow { Root = root, Icon = icon, Label = label };
    }

    private static RectTransform TopStrip(RectTransform parent, string name, float top, float height, float inset = Padding)
    {
        var child = new GameObject(name, typeof(RectTransform));
        child.layer = parent.gameObject.layer;
        var rect = (RectTransform)child.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(1, 1);
        rect.pivot = new Vector2(0, 1);
        rect.offsetMin = new Vector2(inset, -top - height);
        rect.offsetMax = new Vector2(-inset, -top);
        return rect;
    }

    private TextMeshProUGUI AddLabel(RectTransform rect, float size, Color color)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) label.font = _font;
        label.fontSize = size;
        label.color = color;
        label.richText = false;
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }
}

