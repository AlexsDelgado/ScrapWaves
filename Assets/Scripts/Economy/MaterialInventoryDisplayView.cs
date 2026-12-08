using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum MaterialDisplayLayout
{
    Vertical,
    Horizontal
}

/// <summary>
/// Muestra el inventario de materiales con icono, nombre y cantidad.
/// Reutilizable en HUD y pantallas de crafteo.
/// </summary>
[DisallowMultipleComponent]
public class MaterialInventoryDisplayView : MonoBehaviour
{
    [Serializable]
    private struct Entry
    {
        public MaterialType Type;
        public GameObject Root;
        public TextMeshProUGUI AmountLabel;
    }

    [SerializeField] private MaterialDisplayLayout _layout = MaterialDisplayLayout.Vertical;
    [SerializeField, Min(12f)] private float _iconSize = 22f;
    [SerializeField, Min(8f)] private float _fontSize = 16f;
    [SerializeField, Min(0f)] private float _spacing = 6f;
    [SerializeField] private bool _showEmpty = true;
    [SerializeField] private bool _showNames;

    [SerializeField] private List<Entry> _entries = new();
    [SerializeField] private RectTransform _contentRoot;

#if UNITY_EDITOR
    // Solo durante el armado: si devuelve un sprite, la fila usa ese ícono en vez del cuadrado de color.
    private Func<MaterialType, Sprite> _iconLookup;

    public static MaterialInventoryDisplayView Create(
        Transform parent,
        MaterialDisplayLayout layout,
        bool showEmpty = true,
        bool showNames = true,
        float iconSize = 22f,
        float fontSize = 16f,
        float spacing = 6f,
        Func<MaterialType, Sprite> iconLookup = null)
    {
        var go = new GameObject("MaterialInventoryDisplay", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        var view = go.AddComponent<MaterialInventoryDisplayView>();
        view._layout = layout;
        view._showEmpty = showEmpty;
        view._showNames = showNames;
        view._iconSize = iconSize;
        view._fontSize = fontSize;
        view._spacing = spacing;
        view._iconLookup = iconLookup;
        view.AuthorUi();
        view._iconLookup = null;
        return view;
    }

    public void Configure(MaterialDisplayLayout layout, bool showEmpty, bool showNames)
    {
        _layout = layout;
        _showEmpty = showEmpty;
        _showNames = showNames;
        AuthorUi();
    }
#endif

    private const float PickupDuration = .55f;
    private const float PickupMergeWindow = .15f;
    private const float PickupPulseDuration = .20f;
    private static readonly Color PickupColor = new(1f, .89f, .58f, 1f);

    private sealed class PickupFeedback
    {
        public TextMeshProUGUI Label;
        public RectTransform Icon;
        public Vector3 RestScale;
        public int Amount;
        public float Age;
        public float SincePickup;
    }

    private readonly Dictionary<MaterialType, PickupFeedback> _pickupFeedback = new();

    public void ShowPickup(MaterialType type, int amount)
    {
        if (amount <= 0 || !isActiveAndEnabled)
            return;

        if (!_pickupFeedback.TryGetValue(type, out PickupFeedback feedback))
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Type != type || entry.AmountLabel == null || entry.Root == null)
                    continue;

                // A child of the number follows it without participating in the row layout.
                var gain = new GameObject("PickupGain", typeof(RectTransform));
                gain.transform.SetParent(entry.AmountLabel.transform, false);
                var label = gain.AddComponent<TextMeshProUGUI>();
                label.raycastTarget = false;
                label.font = entry.AmountLabel.font;
                label.fontSharedMaterial = entry.AmountLabel.fontSharedMaterial;
                label.fontStyle = FontStyles.Bold;
                label.fontSize = Mathf.Max(16f, entry.AmountLabel.fontSize);
                label.alignment = TextAlignmentOptions.BottomLeft;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0f, .5f);
                label.rectTransform.pivot = new Vector2(0f, 0f);
                label.rectTransform.sizeDelta = new Vector2(100f, label.fontSize * 1.3f);
                RectTransform icon = entry.Root.transform.Find("Icon") as RectTransform;
                feedback = new PickupFeedback { Label = label, Icon = icon,
                    RestScale = icon != null ? icon.localScale : Vector3.one };
                _pickupFeedback.Add(type, feedback);
                break;
            }
        }

        if (feedback == null)
            return;

        bool merge = feedback.Amount > 0 && feedback.SincePickup <= PickupMergeWindow;
        feedback.Amount = merge ? feedback.Amount + amount : amount;
        // Keep the rise and pulse smooth while the new count is added to a burst.
        if (!merge)
            feedback.Age = 0f;
        else
            feedback.Age = Mathf.Min(feedback.Age, .25f);
        feedback.SincePickup = 0f;
        feedback.Label.text = "+" + feedback.Amount;
        feedback.Label.gameObject.SetActive(true);
        PaintPickup(feedback, HudVfxAccessibility.StaticEffects);
    }

    private void LateUpdate() => AdvancePickupFeedback(HudVfxAccessibility.DeltaTime);

    private void AdvancePickupFeedback(float delta)
    {
        if (delta <= 0f || _pickupFeedback.Count == 0)
            return;

        bool staticEffect = HudVfxAccessibility.StaticEffects;
        foreach (PickupFeedback feedback in _pickupFeedback.Values)
        {
            if (feedback.Amount <= 0)
                continue;
            feedback.Age += delta;
            feedback.SincePickup += delta;
            if (feedback.Age >= PickupDuration)
                ClearPickup(feedback);
            else
                PaintPickup(feedback, staticEffect);
        }
    }

    private static void PaintPickup(PickupFeedback feedback, bool staticEffect)
    {
        float rise = Mathf.SmoothStep(0f, 14f, feedback.Age / .16f);
        float fall = Mathf.SmoothStep(0f, 1f, (feedback.Age - .31f) / (PickupDuration - .31f));
        feedback.Label.rectTransform.anchoredPosition = new Vector2(0f,
            12f + (staticEffect ? 8f : rise - 14f * fall));
        Color color = PickupColor;
        color.a = staticEffect ? 1f : 1f - fall;
        feedback.Label.color = color;

        if (feedback.Icon != null)
        {
            float pulse = staticEffect ? 0f : Mathf.Sin(Mathf.PI * Mathf.Clamp01(feedback.Age / PickupPulseDuration));
            feedback.Icon.localScale = feedback.RestScale * (1f + .12f * pulse);
        }
    }

    private static void ClearPickup(PickupFeedback feedback)
    {
        feedback.Amount = 0;
        if (feedback.Label != null)
            feedback.Label.gameObject.SetActive(false);
        if (feedback.Icon != null)
            feedback.Icon.localScale = feedback.RestScale;
    }

    internal void ResetPickupFeedback()
    {
        foreach (PickupFeedback feedback in _pickupFeedback.Values)
            ClearPickup(feedback);
    }

    private void OnDisable() => ResetPickupFeedback();

    public void Refresh(MaterialInventory inventory)
    {
        bool visibilityChanged = false;
        foreach (Entry entry in _entries)
        {
            if (entry.Root == null || entry.AmountLabel == null) continue;
            int amount = inventory != null ? inventory.GetAmount(entry.Type) : 0;
            bool visible = _showEmpty || amount > 0;
            if (entry.Root.activeSelf != visible)
            {
                entry.Root.SetActive(visible);
                visibilityChanged = true;
            }
            if (!visible)
                continue;

            entry.AmountLabel.text = amount.ToString();
        }

        if (visibilityChanged && _contentRoot != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
    }

#if UNITY_EDITOR
    public void AuthorUi()
    {
        if (_contentRoot != null && _entries.Count > 0)
            return;

        ClearEntries();

        _contentRoot = GetComponent<RectTransform>();
        _contentRoot.anchorMin = new Vector2(0f, 1f);
        _contentRoot.anchorMax = new Vector2(0f, 1f);
        _contentRoot.pivot = new Vector2(0f, 1f);
        _contentRoot.anchoredPosition = Vector2.zero;

        ConfigureLayout();

        foreach (MaterialType type in Enum.GetValues(typeof(MaterialType)))
            _entries.Add(CreateEntry(type));

        LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
        UnityEditor.EditorUtility.SetDirty(this);
    }

    private Entry CreateEntry(MaterialType type)
    {
        var rowGo = new GameObject(MaterialCatalog.GetDisplayName(type), typeof(RectTransform));
        rowGo.transform.SetParent(_contentRoot, false);

        var rowLayout = rowGo.AddComponent<HorizontalLayoutGroup>();
        rowLayout.childAlignment = TextAnchor.MiddleLeft;
        rowLayout.spacing = 4f;
        rowLayout.childControlWidth = false;
        rowLayout.childControlHeight = false;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        if (!CompactHorizontal)
        {
            var fitter = rowGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        Sprite sprite = _iconLookup?.Invoke(type);
        if (sprite != null)
        {
            var iconGo = new GameObject("Icon", typeof(RectTransform));
            iconGo.transform.SetParent(rowGo.transform, false);
            ((RectTransform)iconGo.transform).sizeDelta = Vector2.one * _iconSize;
            var iconImage = iconGo.AddComponent<Image>();
            iconImage.sprite = sprite;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
        }
        else
        {
            Image icon = HudUiFactory.CreateIconSlot(
                rowGo.transform,
                "Icon",
                _iconSize,
                null,
                HudPlaceholderKind.None);
            icon.color = MaterialCatalog.GetUiColor(type);
        }

        if (_showNames)
        {
            TextMeshProUGUI nameLabel = CreateAmountLabel(rowGo.transform, "Name");
            nameLabel.fontSize = _fontSize;
            nameLabel.fontStyle = FontStyles.Normal;
            nameLabel.color = HudUiFactory.MutedTextColor;
            nameLabel.text = MaterialCatalog.GetDisplayName(type);
            var nameLayout = nameLabel.gameObject.AddComponent<LayoutElement>();
            nameLayout.minWidth = 112f;
        }

        TextMeshProUGUI amountLabel = CreateAmountLabel(rowGo.transform, "Amount");
        amountLabel.fontSize = _fontSize;
        amountLabel.fontStyle = FontStyles.Bold;
        amountLabel.text = "0";
        amountLabel.color = Color.white;

        var amountLayout = amountLabel.gameObject.AddComponent<LayoutElement>();
        amountLayout.minWidth = 32f;
        if (!_showNames)
        {
            // Modo compacto (ícono + número): la fila no controla anchos, así que el label no puede quedar
            // con los 200 px por defecto de TMP.
            amountLabel.rectTransform.sizeDelta = new Vector2(Mathf.Max(32f, _fontSize * 1.9f), Mathf.Max(_iconSize, _fontSize * 1.3f));
            amountLabel.textWrappingMode = TextWrappingModes.NoWrap;
            amountLabel.overflowMode = TextOverflowModes.Overflow;
        }

        return new Entry
        {
            Type = type,
            Root = rowGo,
            AmountLabel = amountLabel
        };
    }

    private static TextMeshProUGUI CreateAmountLabel(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var label = go.AddComponent<TextMeshProUGUI>();
        TmpUiHelper.ApplyDefaultFont(label);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.color = Color.white;
        label.raycastTarget = false;
        return label;
    }

    private void ClearEntries()
    {
        _entries.Clear();
        if (_contentRoot == null)
            _contentRoot = GetComponent<RectTransform>();

        for (int i = _contentRoot.childCount - 1; i >= 0; i--)
            DestroyImmediate(_contentRoot.GetChild(i).gameObject);

        LayoutGroup existingLayout = GetComponent<LayoutGroup>();
        if (existingLayout != null)
            DestroyImmediate(existingLayout);
    }

    private bool CompactHorizontal => _layout == MaterialDisplayLayout.Horizontal && !_showNames;

    private void ConfigureLayout()
    {
            if (_layout == MaterialDisplayLayout.Horizontal)
            {
                var horizontal = gameObject.AddComponent<HorizontalLayoutGroup>();
                horizontal.childAlignment = TextAnchor.MiddleCenter;
                horizontal.spacing = _spacing;
                horizontal.childControlWidth = CompactHorizontal;
                horizontal.childControlHeight = CompactHorizontal;
                horizontal.childForceExpandWidth = false;
                horizontal.childForceExpandHeight = false;
            }
            else
            {
                var vertical = gameObject.AddComponent<VerticalLayoutGroup>();
                vertical.childAlignment = TextAnchor.UpperLeft;
                vertical.spacing = _spacing;
                vertical.childControlWidth = false;
                vertical.childControlHeight = false;
                vertical.childForceExpandWidth = false;
                vertical.childForceExpandHeight = false;
            }

            var fitter = gameObject.GetComponent<ContentSizeFitter>();
            if (fitter == null)
                fitter = gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }
#endif
}
