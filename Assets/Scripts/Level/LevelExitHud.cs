using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class LevelExitHud : MonoBehaviour
{
    [SerializeField] private LevelExitObjective _exitObjective;
    [SerializeField] private ExitDoor _exitDoor;
    [SerializeField] private LevelExitPressure _exitPressure;
    [SerializeField] private TextMeshProUGUI _statusText;
    [SerializeField] private GameObject _root;

    [Header("Objective text")]
    [SerializeField, TextArea(1, 3)] private string _discoveryText = "Find a way out… there must be something nearby.";
    [SerializeField] private string _batteryFoundText = "A battery… what does it power?";
    [SerializeField] private string _batteryCountText = "Batteries: {collected}";
    [SerializeField] private string _needsPowerText = "The exit needs power. Find two batteries.";
    [SerializeField] private string _batteryProgressText = "Batteries: {collected}/{required}";
    [SerializeField] private string _bothBatteriesText = "Both batteries collected. Find the exit.";
    [SerializeField] private string _activationText = "Power up the exit. Press [E] at the door.";
    [SerializeField] private string _chargingText = "The horde is closing in. Escape now!";
    [SerializeField] private string _endlessChargingText = "The exit is opening…";
    [SerializeField] private string _openingProgressText = "Opening: {progress}% · Jump through";
    [SerializeField] private string _readyText = "Exit open. Go through to escape.";
    [SerializeField] private string _endlessReadyText = "The exit is open. Escape or stay and fight.";
    [SerializeField] private string _endlessStatusText = "Endless Mode active";
    [SerializeField] private string _incinerationTimeText = "Incineration in {time}";
    [SerializeField] private string _incinerationActiveText = "Incineration active";

    [Header("Presentation")]
    [SerializeField] private Color _objectiveColor = new(0.95f, 0.85f, 0.35f, 1f);
    [SerializeField] private Color _unlockedColor = new(0.4f, 1f, 0.55f, 1f);
    [SerializeField] private Color _chargingColor = new(0.55f, 0.9f, 1f, 1f);
    [SerializeField] private Color _pressureColor = new(1f, 0.45f, 0.3f, 1f);
    [SerializeField, Min(0f)] private float _strikeSeconds = .18f;
    [SerializeField, Min(0f)] private float _slideSeconds = .22f;
    [SerializeField, Min(0f)] private float _slideDistance = 26f;

    private enum Objective { Hidden, Discover, BatteryFound, NeedsPower, FindExit, Activate, Charging, EndlessCharging, Ready, EndlessReady }

    private Objective _shown;
    private Vector2 _restPosition;
    private FontStyles _restStyle;
    private bool _viewReady;
    private float _strikeRemaining;
    private float _slideRemaining;
    private int _shownDetail = int.MinValue;

    private void Awake() => Initialize();
    private void OnEnable() => Refresh();
    private void OnDisable() => Hide();

    private void Initialize()
    {
        if (_viewReady)
            return;
        if (_exitObjective == null)
            _exitObjective = FindAnyObjectByType<LevelExitObjective>();
        if (_exitDoor == null)
            _exitDoor = FindAnyObjectByType<ExitDoor>();
        if (_exitPressure == null)
            _exitPressure = FindAnyObjectByType<LevelExitPressure>();
        if (!TryWireFromHierarchy())
            return;

        _restPosition = _statusText.rectTransform.anchoredPosition;
        _restStyle = _statusText.fontStyle;
        _viewReady = true;
    }

    private void Update()
    {
        if (!GameplayPause.IsUiPaused && Time.timeScale > 0f)
            StepTransition(Time.unscaledDeltaTime);
        Refresh();
    }

    private void StepTransition(float deltaTime)
    {
        if (_strikeRemaining > 0f)
            _strikeRemaining = Mathf.Max(0f, _strikeRemaining - deltaTime);
        if (_slideRemaining <= 0f)
            return;

        _slideRemaining = Mathf.Max(0f, _slideRemaining - deltaTime);
        float t = _slideRemaining / _slideSeconds;
        _statusText.rectTransform.anchoredPosition = _restPosition + Vector2.right * (_slideDistance * t * t);
    }

    private bool TryWireFromHierarchy()
    {
        if (_root != null && _statusText != null) return true;
        Transform exitHud = _root != null ? _root.transform : transform.Find("LevelExitHud");
        if (exitHud == null)
            return false;

        _root = exitHud.gameObject;
        _statusText = HudUiWire.FindTmp(exitHud, "Text");
        return _statusText != null;
    }

#if UNITY_EDITOR
    public void AuthorUi(Transform uiRoot)
    {
        if (TryWireFromHierarchy()) return;
        Transform parent = GetComponentInParent<Canvas>() != null ? transform : uiRoot;
        if (parent == null || parent.GetComponentInParent<Canvas>() == null)
        {
            var canvasGo = new GameObject("LevelExitHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(uiRoot, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            parent = canvasGo.transform;
        }
        _root = new GameObject("LevelExitHud", typeof(RectTransform));
        _root.transform.SetParent(parent, false);
        var rootRt = _root.GetComponent<RectTransform>();
        _statusText = HudUiFactory.CreateLabel(_root.transform, "Text", string.Empty, 24f, TextAlignmentOptions.MidlineRight);
        ConfigureObjectivePanel(rootRt, _statusText);
        _statusText.color = _objectiveColor;
        UnityEditor.EditorUtility.SetDirty(this);
    }

    /// <summary>Shared editor defaults for newly authored panels and explicit HUD art updates.</summary>
    public static void ConfigureObjectivePanel(RectTransform panel, TextMeshProUGUI text)
    {
        // The centered boss bar occupies the first row; the objective sits beside the dialogue below it.
        panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
        panel.anchoredPosition = new Vector2(-28f, -96f);
        panel.sizeDelta = new Vector2(360f, 88f);
        Image background = panel.GetComponent<Image>();
        if (background == null) background = panel.gameObject.AddComponent<Image>();
        background.sprite = HudUiFactory.WhiteSprite;
        background.color = new Color(0f, 0f, 0f, .55f);
        background.raycastTarget = false;

        if (text == null) return;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(16f, 10f);
        text.rectTransform.offsetMax = new Vector2(-16f, -10f);
        text.fontSize = 24f;
        text.enableAutoSizing = true;
        text.fontSizeMin = 20f;
        text.fontSizeMax = 24f;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.alignment = TextAlignmentOptions.MidlineRight;
        text.fontStyle = FontStyles.Bold;
        text.raycastTarget = false;
    }
#endif

    private void Refresh() => Present(Application.isPlaying);

    private void Present(bool animate)
    {
        if (!_viewReady)
            Initialize();
        if (!_viewReady)
            return;

        Objective next = GetObjective();
        if (next == Objective.Hidden)
        {
            Hide();
            return;
        }

        if (_shown == Objective.Hidden)
        {
            _root.SetActive(true);
            Show(next, false);
            return;
        }

        if (next != _shown)
        {
            if (animate && _strikeSeconds > 0f)
            {
                if ((_statusText.fontStyle & FontStyles.Strikethrough) == 0)
                {
                    _statusText.fontStyle = _restStyle | FontStyles.Strikethrough;
                    _strikeRemaining = _strikeSeconds;
                }
                if (_strikeRemaining > 0f)
                    return;
            }
            Show(next, animate);
            return;
        }

        if ((_statusText.fontStyle & FontStyles.Strikethrough) != 0)
        {
            _strikeRemaining = 0f;
            _statusText.fontStyle = _restStyle;
        }
        Render(next);
    }

    private Objective GetObjective()
    {
        if (_exitObjective == null || TutorialDirector.IsActive ||
            (GameManager.Instance != null && !GameManager.Instance.IsPlaying))
            return Objective.Hidden;

        bool endless = VictoryTier.Current.Endless;
        switch (_exitDoor != null ? _exitDoor.State : ExitDoorState.Locked)
        {
            case ExitDoorState.Used: return Objective.Hidden;
            case ExitDoorState.Ready: return endless ? Objective.EndlessReady : Objective.Ready;
            case ExitDoorState.Charging: return endless ? Objective.EndlessCharging : Objective.Charging;
        }

        if (_exitObjective.AllKeysCollected)
            return _exitObjective.DoorDiscovered ? Objective.Activate : Objective.FindExit;
        if (_exitObjective.DoorDiscovered)
            return Objective.NeedsPower;
        return _exitObjective.KeysCollected == 0 ? Objective.Discover : Objective.BatteryFound;
    }

    private void Hide()
    {
        if (_root != null)
            _root.SetActive(false);
        _shown = Objective.Hidden;
        _strikeRemaining = _slideRemaining = 0f;
        if (!_viewReady)
            return;
        _statusText.fontStyle = _restStyle;
        _statusText.rectTransform.anchoredPosition = _restPosition;
    }

    private void Show(Objective next, bool animate)
    {
        _shown = next;
        _shownDetail = int.MinValue;
        _strikeRemaining = 0f;
        _slideRemaining = animate ? _slideSeconds : 0f;
        _statusText.fontStyle = _restStyle;
        _statusText.rectTransform.anchoredPosition = _restPosition +
            Vector2.right * (_slideRemaining > 0f ? _slideDistance : 0f);
        Render(next);
    }

    private void Render(Objective objective)
    {
        int detail = objective switch
        {
            Objective.BatteryFound or Objective.NeedsPower => _exitObjective.KeysCollected,
            Objective.Charging or Objective.EndlessCharging => Mathf.RoundToInt(_exitDoor.ChargeNormalized * 100f),
            Objective.Ready => _exitPressure != null && _exitPressure.DoorEndgame is { IsOpen: true } endgame
                ? endgame.IncinerationSecondsLeft : -1,
            _ => 0
        };
        if (Application.isPlaying && detail == _shownDetail)
            return;
        _shownDetail = detail;

        string Count(string template) => template.Replace("{collected}", detail.ToString())
            .Replace("{required}", _exitObjective.KeysRequired.ToString());
        string opening = objective is Objective.Charging or Objective.EndlessCharging
            ? _openingProgressText.Replace("{progress}", detail.ToString()) : string.Empty;
        _statusText.text = objective switch
        {
            Objective.Discover => _discoveryText,
            Objective.BatteryFound => _batteryFoundText + "\n" + Count(_batteryCountText),
            Objective.NeedsPower => _needsPowerText + "\n" + Count(_batteryProgressText),
            Objective.FindExit => _bothBatteriesText,
            Objective.Activate => _activationText,
            Objective.Charging => _chargingText + "\n" + opening,
            Objective.EndlessCharging => _endlessChargingText + "\n" + opening,
            Objective.Ready when detail > 0 => _readyText + "\n" +
                _incinerationTimeText.Replace("{time}", $"{detail / 60:00}:{detail % 60:00}"),
            Objective.Ready when detail == 0 => _readyText + "\n" + _incinerationActiveText,
            Objective.Ready => _readyText,
            Objective.EndlessReady => _endlessReadyText + "\n" + _endlessStatusText,
            _ => string.Empty
        };
        _statusText.color = objective switch
        {
            Objective.Activate or Objective.EndlessReady => _unlockedColor,
            Objective.EndlessCharging => _chargingColor,
            Objective.Charging or Objective.Ready => _pressureColor,
            _ => _objectiveColor
        };
    }
}
