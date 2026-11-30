using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD pequeña que muestra la cantidad de cada material del inventario
/// con iconos de color y cantidad numérica.
/// </summary>
[DisallowMultipleComponent]
public class MaterialInventoryHUD : MonoBehaviour
{
    [SerializeField] private MaterialInventory _inventory;
    [SerializeField, Tooltip("Posición anclada respecto de la esquina superior izquierda.")]
    private Vector2 _anchoredPosition = new Vector2(16f, -16f);
    [SerializeField, Min(12f)] private float _iconSize = 22f;
    [SerializeField, Min(8f)] private float _fontSize = 16f;
    [SerializeField, Tooltip("Si está activo, muestra todos los materiales; si no, solo los que tengas (>0).")]
    private bool _showEmpty = true;

    [SerializeField] private MaterialInventoryDisplayView _display;
    [SerializeField] private Canvas _canvas;
    [SerializeField] private bool _showPickupFeedback;

    private MaterialInventory _subscribedInventory;

    private void Awake() => ResolveInventory();

    private void OnEnable() => BindInventory();
    private void Start() => BindInventory();

    private void BindInventory()
    {
        ResolveInventory();
        if (_inventory == null || _inventory == _subscribedInventory)
            return;

        _subscribedInventory = _inventory;
        _subscribedInventory.OnInventoryChanged += Refresh;
        if (_showPickupFeedback)
            _subscribedInventory.OnMaterialPickedUp += PlayPickupFeedback;
        Refresh();
    }

    private void OnDisable()
    {
        if (_subscribedInventory != null)
        {
            _subscribedInventory.OnInventoryChanged -= Refresh;
            _subscribedInventory.OnMaterialPickedUp -= PlayPickupFeedback;
        }

        _subscribedInventory = null;
        if (_display != null)
            _display.ResetPickupFeedback();
    }

    private void PlayPickupFeedback(MaterialType type, int amount)
    {
        if (_display != null)
            _display.ShowPickup(type, amount);
    }

    private void ResolveInventory()
    {
        if (_inventory != null)
            return;
        _inventory = MaterialInventory.Instance != null
            ? MaterialInventory.Instance
            : FindAnyObjectByType<MaterialInventory>();
    }

    private void Refresh()
    {
        if (_display != null)
            _display.Refresh(_inventory);
    }

#if UNITY_EDITOR
    /// <summary>Usa una vista ya armada (p. ej. la tira de íconos del HUD de gameplay) en vez de su propio canvas.</summary>
    public void UseDisplay(MaterialInventoryDisplayView display, bool showPickupFeedback = false)
    {
        _display = display;
        _showPickupFeedback = showPickupFeedback;
        _canvas = null;
        UnityEditor.EditorUtility.SetDirty(this);
    }

    public void AuthorUi(Transform uiRoot)
    {
        if (_display != null)
        {
            if (_canvas != null && uiRoot != null && !_canvas.transform.IsChildOf(uiRoot))
                _canvas.transform.SetParent(uiRoot, false);
            return;
        }

        var canvasGo = new GameObject("MaterialInventoryHUDCanvas", typeof(RectTransform));
        canvasGo.transform.SetParent(uiRoot, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        _canvas = canvas;
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<GraphicRaycaster>();

        var panel = new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(canvasGo.transform, false);
        var panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0f, 1f);
        panelRt.anchorMax = new Vector2(0f, 1f);
        panelRt.pivot = new Vector2(0f, 1f);
        panelRt.anchoredPosition = _anchoredPosition;
        var panelImg = panel.AddComponent<Image>();
        panelImg.sprite = HudUiFactory.WhiteSprite;
        panelImg.color = new Color(0f, 0f, 0f, 0.45f);
        panelImg.raycastTarget = false;

        var panelLayout = panel.AddComponent<VerticalLayoutGroup>();
        panelLayout.padding = new RectOffset(10, 10, 8, 8);
        panelLayout.childAlignment = TextAnchor.UpperLeft;
        panelLayout.childControlWidth = false;
        panelLayout.childControlHeight = false;
        panelLayout.childForceExpandWidth = false;
        panelLayout.childForceExpandHeight = false;

        var panelFitter = panel.AddComponent<ContentSizeFitter>();
        panelFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        panelFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        _display = MaterialInventoryDisplayView.Create(
            panel.transform,
            MaterialDisplayLayout.Vertical,
            _showEmpty,
            showNames: true,
            iconSize: _iconSize,
            fontSize: _fontSize);
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
