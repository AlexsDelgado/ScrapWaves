using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Shows heat warnings without changing the encounter or ground-preparation timing.</summary>
[DisallowMultipleComponent]
public sealed class OverheatWarningHud : MonoBehaviour
{
    private enum WarningPhase { Hidden, Early, Critical, AwaitingGround, Preparing }

    [Header("Authored view")]
    [SerializeField] private OverheatManager _overheatManager;
    [SerializeField] private HeatManager _heatManager;
    [SerializeField] private PlayerPlatformState _playerPlatformState;
    [SerializeField] private GameObject _root;
    [SerializeField] private TextMeshProUGUI _text;
    [SerializeField, Tooltip("Second saved text view for a continuous marquee. No UI is created at runtime.")]
    private TextMeshProUGUI _repeatText;
    [SerializeField] private CanvasGroup _visibility;
    [SerializeField] private RectTransform _motion;
    [SerializeField] private string _aboveGroundMessage = "OVERHEAT EVENT STARTING - GET TO GROUND LEVEL";
    [SerializeField] private string _groundMessage = "OVERHEAT EVENT STARTING - GET READY";

    [Header("Advance warning")]
    [SerializeField, Min(0f), Tooltip("Seconds the yellow warning can remain visible. The red warning always takes priority.")]
    private float _earlyWarningDuration = 10f;
    [SerializeField, Min(0f)] private float _centerRevealDuration = .2f;
    [SerializeField, Min(0f)] private float _centerReadDuration = .7f;
    [SerializeField] private string _earlyMessage = "OVERHEAT APPROACHING";
    [SerializeField] private string _criticalMessage = "OVERHEAT IMMINENT";

    [Header("Readability - Canvas units")]
    [SerializeField, Min(1f), Tooltip("Right-to-left travel in Canvas units per gameplay second.")]
    private float _scrollSpeed = 180f;
    [SerializeField, Min(16f), Tooltip("Fixed size while scrolling. Static warnings fit the viewport.")]
    private float _fontSize = 96f;
    [SerializeField, Min(32f)] private float _barHeight = 160f;
    [SerializeField, Min(0f), Tooltip("Minimum gap between consecutive marquee copies.")]
    private float _messageGap = 120f;

    private const float EarlyThreshold = .80f;
    private const float CriticalThreshold = .95f;
    private static readonly Color YellowBar = new(.23f, .14f, .015f, .96f);
    private static readonly Color YellowRule = new(1f, .75f, .17f, 1f);
    private static readonly Color RedBarLow = new(.32f, .015f, .035f, .96f);
    private static readonly Color RedBarHigh = new(.69f, .035f, .075f, .96f);
    private static readonly Color RedRuleLow = new(.92f, .18f, .24f, 1f);
    private static readonly Color RedRuleHigh = new(1f, .49f, .49f, 1f);
    private static readonly Color AdvanceText = new(1f, .94f, .78f, 1f);

    private OverheatManager _subscribedManager;
    private WarningPhase _phase;
    private bool _earlyWarningSeen;
    private int _warningCycle = -1;
    private bool _hasMotionOrigin;
    private float _motionY;
    private Vector3 _bandScale;
    private Image _background, _topRule, _bottomRule;
    private Color _originalBackground, _originalTopRule, _originalBottomRule, _originalText, _originalRepeat;
    private float _elapsedDisplayTime;
    private float _scrollDistance;
    private float _messageWidth;
    private float _centeredStart;
    private float _repeatDistance;
    private float _lastViewportWidth = -1f;
    private float _lastFontSize = -1f;
    private float _lastBarHeight = -1f;
    private float _lastMessageGap = -1f;
    private string _layoutMessage;
    private bool _reducedMotion;

    public float ScrollSpeed => Mathf.Max(1f, _scrollSpeed);
    public float FontSize => Mathf.Max(16f, _fontSize);
    public float BarHeight => Mathf.Max(32f, _barHeight);
    public float EarlyWarningDuration => Mathf.Max(0f, _earlyWarningDuration);
    public float ElapsedDisplayTime => _elapsedDisplayTime;

    private bool IsAdvanceWarning => _phase == WarningPhase.Early || _phase == WarningPhase.Critical;
    private float ScrollLeadIn => IsAdvanceWarning && !_reducedMotion
        ? Mathf.Max(0f, _centerRevealDuration) + Mathf.Max(0f, _centerReadDuration)
        : 0f;

    private void Awake()
    {
        BindLifecycle();
        CaptureMotionOrigin();
    }

    private void OnEnable() => Tick(0f);
    private void LateUpdate() => Tick(Time.deltaTime);
    // Retain manager subscriptions so ending a cycle while hidden cannot reopen stale content.
    private void OnDisable() => SetVisible(false);
    private void OnDestroy() => UnbindLifecycle();

    private void BindLifecycle()
    {
        if (_subscribedManager == _overheatManager) return;
        UnbindLifecycle();
        _subscribedManager = _overheatManager;
        if (_subscribedManager == null) return;
        _subscribedManager.OnOverheatStarted += BeginDisplay;
        _subscribedManager.OnPreparationFinished += StopDisplay;
        _subscribedManager.OnOverheatFinished += OnOverheatFinished;
    }

    private void UnbindLifecycle()
    {
        if (_subscribedManager == null) return;
        _subscribedManager.OnOverheatStarted -= BeginDisplay;
        _subscribedManager.OnPreparationFinished -= StopDisplay;
        _subscribedManager.OnOverheatFinished -= OnOverheatFinished;
        _subscribedManager = null;
    }

    private void BeginDisplay()
    {
        _earlyWarningSeen = true;
        StopDisplay();
        if (isActiveAndEnabled) Tick(0f);
    }

    private void StopDisplay()
    {
        _phase = WarningPhase.Hidden;
        SetVisible(false);
    }

    private void OnOverheatFinished(OverheatEndReason reason) => StopDisplay();

    private void Tick(float deltaTime)
    {
        BindLifecycle();
        if (_root == null || _text == null || _visibility == null || _motion == null ||
            _overheatManager == null || !_overheatManager.isActiveAndEnabled ||
            _playerPlatformState == null || !_playerPlatformState.IsRunActive)
        {
            _earlyWarningSeen = false;
            StopDisplay();
            return;
        }
        if (!isActiveAndEnabled || !_playerPlatformState.IsSimulationActive)
        {
            SetVisible(false);
            return;
        }

        WarningPhase next = ResolvePhase();
        if (next == WarningPhase.Hidden)
        {
            StopDisplay();
            return;
        }
        bool changed = SetPhase(next);
        Advance(changed ? 0f : deltaTime);
    }

    private WarningPhase ResolvePhase()
    {
        if (_overheatManager.IsPreparing)
            return _overheatManager.IsAwaitingGround ? WarningPhase.AwaitingGround : WarningPhase.Preparing;
        if (_overheatManager.IsOverheating || TutorialDirector.IsActive)
            return WarningPhase.Hidden;

        if (_heatManager == null) _heatManager = HeatManager.GetInstance();
        if (_heatManager == null || !_heatManager.isActiveAndEnabled)
            return WarningPhase.Hidden;

        float heat = _heatManager.NormalizedHeat;
        int cycle = _heatManager.CompletedOverheatCycles;
        if (_warningCycle != cycle || heat <= 0f)
        {
            _warningCycle = cycle;
            _earlyWarningSeen = false;
        }
        if (heat <= 0f || _heatManager.IsPostOverheatDecayActive || _heatManager.IsSpawnScalingSuppressed)
            return WarningPhase.Hidden;
        if (heat >= CriticalThreshold)
        {
            _earlyWarningSeen = true;
            return WarningPhase.Critical;
        }

        if (_phase == WarningPhase.Early && _elapsedDisplayTime < EarlyWarningDuration)
            return WarningPhase.Early;
        if (!_earlyWarningSeen && heat >= EarlyThreshold)
        {
            _earlyWarningSeen = true;
            if (EarlyWarningDuration > 0f) return WarningPhase.Early;
        }
        return WarningPhase.Hidden;
    }

    private bool SetPhase(WarningPhase phase)
    {
        if (_phase == phase) return false;
        _phase = phase;
        _elapsedDisplayTime = _scrollDistance = 0f;
        string message = phase switch
        {
            WarningPhase.Early => _earlyMessage,
            WarningPhase.Critical => _criticalMessage,
            WarningPhase.AwaitingGround => _aboveGroundMessage,
            WarningPhase.Preparing => _groundMessage,
            _ => string.Empty
        };
        _text.text = message;
        if (_repeatText != null) _repeatText.text = message;
        return true;
    }

    private void Advance(float deltaTime)
    {
        EnsureLayout();
        float previous = _elapsedDisplayTime;
        _elapsedDisplayTime += Mathf.Max(0f, deltaTime);
        if (_phase == WarningPhase.Early && _elapsedDisplayTime >= EarlyWarningDuration)
        {
            StopDisplay();
            return;
        }
        float leadIn = ScrollLeadIn;
        float travel = Mathf.Max(0f, _elapsedDisplayTime - leadIn) - Mathf.Max(0f, previous - leadIn);
        _scrollDistance = Mathf.Repeat(_scrollDistance + travel * ScrollSpeed, Mathf.Max(1f, _repeatDistance));
        ApplyMotion();
        PaintBand();
        SetVisible(true);
    }

    private void CaptureMotionOrigin()
    {
        if (_hasMotionOrigin || _motion == null || _root == null || _text == null) return;
        _motionY = _motion.anchoredPosition.y;
        _bandScale = _root.transform.localScale;
        _background = _root.GetComponent<Image>();
        _topRule = _root.transform.Find("TopRule")?.GetComponent<Image>();
        _bottomRule = _root.transform.Find("BottomRule")?.GetComponent<Image>();
        if (_background != null) _originalBackground = _background.color;
        if (_topRule != null) _originalTopRule = _topRule.color;
        if (_bottomRule != null) _originalBottomRule = _bottomRule.color;
        _originalText = _text.color;
        if (_repeatText != null) _originalRepeat = _repeatText.color;
        _hasMotionOrigin = true;
    }

    private void EnsureLayout(bool force = false)
    {
        if (_root == null || _root.transform is not RectTransform band || _text == null || _motion == null) return;
        float viewportWidth = Mathf.Max(1f, band.rect.width);
        bool reducedMotion = PresentationAccessibilityRuntime.Current.ReducedMotion ||
            (UserSettingsService.Instance != null && UserSettingsService.Instance.ReducedMotion);
        force |= reducedMotion != _reducedMotion;
        _reducedMotion = reducedMotion;
        if (!force && _lastViewportWidth == viewportWidth && _lastFontSize == FontSize &&
            _lastBarHeight == BarHeight && _lastMessageGap == _messageGap && _layoutMessage == _text.text) return;

        CaptureMotionOrigin();
        band.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, BarHeight);
        ConfigureText(_text);
        if (_repeatText != null) ConfigureText(_repeatText);
        // Reserve the actual single-line extent, plus safety for authored margins and SDF outline.
        Vector4 margin = _text.margin;
        float preferred = _reducedMotion ? viewportWidth : _text.GetPreferredValues(_text.text, Mathf.Infinity, Mathf.Infinity).x;
        // TMP's preferred width includes its positive margins. Center the ink, not the padded rect.
        _centeredStart = Mathf.Max(0f, (viewportWidth - preferred + margin.z - margin.x) * .5f);
        _messageWidth = _reducedMotion ? viewportWidth : Mathf.Max(1f, preferred + FontSize * .18f);
        float gap = Mathf.Clamp(_messageGap, 0f, viewportWidth * .5f);
        _repeatDistance = Mathf.Max(viewportWidth, _messageWidth) + gap;
        ConfigureRect(_motion);
        if (_repeatText != null) ConfigureRect(_repeatText.rectTransform);
        _lastViewportWidth = viewportWidth;
        _lastFontSize = FontSize;
        _lastBarHeight = BarHeight;
        _lastMessageGap = _messageGap;
        _layoutMessage = _text.text;
    }

    private void ConfigureText(TextMeshProUGUI label)
    {
        label.enableAutoSizing = _reducedMotion;
        label.fontSizeMin = 12f;
        label.fontSizeMax = FontSize;
        label.fontSize = FontSize;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.alignment = _reducedMotion ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
    }

    private void ConfigureRect(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, .5f);
        rect.pivot = new Vector2(0f, .5f);
        rect.sizeDelta = new Vector2(_messageWidth, BarHeight);
    }

    private void ApplyMotion()
    {
        if (_motion == null) return;
        float x = _reducedMotion ? 0f : _centeredStart - _scrollDistance;
        // The pitch reserves enough room for the last outlined glyph to clear
        // the left edge before copy A takes copy B's (identical) position.
        if (_repeatText != null)
            _repeatText.rectTransform.anchoredPosition = new Vector2(x + _repeatDistance, _motionY);
        _motion.anchoredPosition = new Vector2(x, _motionY);
        if (_repeatText != null) _repeatText.enabled = !_reducedMotion;
    }

    private void PaintBand()
    {
        if (!_hasMotionOrigin) return;
        bool staticEffects = HudVfxAccessibility.StaticEffects;
        float reveal = IsAdvanceWarning && !staticEffects && _centerRevealDuration > 0f
            ? Mathf.SmoothStep(0f, 1f, _elapsedDisplayTime / _centerRevealDuration)
            : 1f;
        Vector3 scale = _bandScale;
        scale.x *= Mathf.Lerp(.02f, 1f, reveal);
        _root.transform.localScale = scale;

        float pulse = _phase == WarningPhase.Critical
            ? (staticEffects ? 1f : .5f + .5f * Mathf.Cos(_elapsedDisplayTime * 2f * Mathf.PI / 1.15f))
            : 0f;
        if (_background != null) _background.color = _phase switch
        {
            WarningPhase.Early => YellowBar,
            WarningPhase.Critical => Color.Lerp(RedBarLow, RedBarHigh, pulse),
            _ => _originalBackground
        };
        if (_topRule != null) _topRule.color = RuleColor(_originalTopRule);
        if (_bottomRule != null) _bottomRule.color = RuleColor(_originalBottomRule);
        PaintText(_text, _originalText);
        if (_repeatText != null) PaintText(_repeatText, _originalRepeat);

        Color RuleColor(Color authored) => _phase switch
        {
            WarningPhase.Early => YellowRule,
            WarningPhase.Critical => Color.Lerp(RedRuleLow, RedRuleHigh, pulse),
            _ => authored
        };
        void PaintText(TextMeshProUGUI label, Color authored)
        {
            Color color = IsAdvanceWarning ? AdvanceText : authored;
            // Let the bar open first, rather than squashing the letters horizontally.
            color.a *= Mathf.InverseLerp(.72f, 1f, reveal);
            label.color = color;
        }
    }

    private void SetVisible(bool visible)
    {
        if (_visibility == null) return;
        _visibility.alpha = visible ? 1f : 0f;
        _visibility.interactable = false;
        _visibility.blocksRaycasts = false;
    }

#if UNITY_EDITOR
    public void PreviewAt(float seconds, bool onGround) =>
        PreviewStage(seconds, onGround ? WarningPhase.Preparing : WarningPhase.AwaitingGround);

    public void PreviewAdvanceAt(float seconds, bool critical) =>
        PreviewStage(seconds, critical ? WarningPhase.Critical : WarningPhase.Early);

    private void PreviewStage(float seconds, WarningPhase phase)
    {
        if (Application.isPlaying || _root == null || _text == null || _motion == null || _visibility == null) return;
        if (seconds < 0f)
        {
            StopDisplay();
            return;
        }
        StopDisplay();
        SetPhase(phase);
        Advance(seconds);
    }

    private void OnValidate()
    {
        _scrollSpeed = Mathf.Max(1f, _scrollSpeed);
        _fontSize = Mathf.Max(16f, _fontSize);
        _barHeight = Mathf.Max(32f, _barHeight);
        _messageGap = Mathf.Max(0f, _messageGap);
        _earlyWarningDuration = Mathf.Max(0f, _earlyWarningDuration);
        UnityEditor.EditorApplication.delayCall -= RefreshEditorLayout;
        UnityEditor.EditorApplication.delayCall += RefreshEditorLayout;
    }

    private void RefreshEditorLayout()
    {
        if (this == null || Application.isPlaying) return;
        EnsureLayout(true);
        ApplyMotion();
    }
#endif
}
