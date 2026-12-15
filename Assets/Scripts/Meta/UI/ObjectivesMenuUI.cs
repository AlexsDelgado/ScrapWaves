using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public enum ObjectivesMenuTab
{
    Objectives,
    Weapons,
    Upgrades,
    Items
}

/// <summary>
/// Binds progression data to the authored title-screen Objectives and Unlocks presentation.
/// Every screen object and content row is supplied by the scene. Runtime only binds data
/// to the saved ObjectiveRowView and UnlockCardView instances.
/// </summary>
[DisallowMultipleComponent]
public class ObjectivesMenuUI : MonoBehaviour
{
    [Header("Authored shell")]
    [SerializeField] private GameObject _screenRoot;
    [SerializeField] private Button _backButton;
    [SerializeField] private TextMeshProUGUI _scrapText;
    [SerializeField, Tooltip("Optional title-screen stack. When assigned, Back requests its authored close transition after purchase cancellation.")]
    private TitleScreenScreenStack _screenStack;
    [Header("Developer controls")]
    [SerializeField, Tooltip("Show and enable the authored development buttons in the Editor or a Development Build. Leave off for event builds.")]
    private bool _enableDevButtons;

    [SerializeField, Tooltip("DEV: optional authored reset button. If empty, the control stays unavailable at runtime.")]
    private Button _devResetProgressButton;

    [SerializeField, Tooltip("DEV: optional authored max-upgrades button. If empty, the control stays unavailable at runtime.")]
    private Button _devMaxUpgradesButton;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private const int DevScrapTarget = 9999;
#endif

    [Header("Authored tabs")]
    [SerializeField] private Button _objectivesTabButton;
    [SerializeField] private Button _unlocksTabButton;
    [SerializeField] private Button _upgradesTabButton;
    [SerializeField] private Button _itemsTabButton;
    [SerializeField] private GameObject _itemsTabSelectedState;
    [SerializeField] private GameObject _objectivesTabSelectedState;
    [SerializeField] private GameObject _unlocksTabSelectedState;
    [SerializeField] private GameObject _upgradesTabSelectedState;
    [SerializeField] private GameObject _objectivesTabRoot;
    [SerializeField] private GameObject _unlocksTabRoot;
    [SerializeField] private GameObject _upgradesTabRoot;
    [SerializeField] private bool _rememberLastTabForSession = true;

    [Header("Objectives tab")]
    [SerializeField] private ScrollRect _objectivesScrollRect;
    [SerializeField] private RectTransform _objectivesContent;
    [SerializeField] private ObjectiveRowView _objectiveRowPrefab;
    [SerializeField] private GameObject _objectivesEmptyState;
    [SerializeField] private GameObject _objectivesDataUnavailableState;
    [SerializeField] private GameObject _objectiveDetailRoot;
    [SerializeField] private GameObject _objectiveDetailEmptyState;
    [SerializeField] private Image _objectiveIconImage;
    [SerializeField] private TextMeshProUGUI _objectiveNameText;
    [SerializeField] private TextMeshProUGUI _objectiveDescriptionText;
    [SerializeField] private TextMeshProUGUI _objectiveProgressText;
    [SerializeField] private Slider _objectiveProgressBar;
    [SerializeField] private TextMeshProUGUI _objectiveCompletionText;
    [SerializeField] private TextMeshProUGUI _objectiveRewardText;
    [SerializeField] private MenuAdvancementTrack _advancementTrack;
    [SerializeField] private TMP_Text _advancementSummary;
    private bool _advancementSelected;

    [Header("Unlocks tab")]
    [SerializeField] private UnlockCatalog _catalog;
    [SerializeField] private ScrollRect _unlocksScrollRect;
    [SerializeField] private RectTransform _unlocksContent;
    [SerializeField] private UnlockCardView _unlockCardPrefab;
    [SerializeField] private GameObject _unlocksEmptyState;
    [SerializeField] private GameObject _unlocksDataUnavailableState;
    [SerializeField] private GameObject _unlockDetailRoot;
    [SerializeField] private GameObject _unlockDetailEmptyState;
    [SerializeField] private TextMeshProUGUI _unlockNameText;
    [SerializeField] private TextMeshProUGUI _unlockTypeText;
    [SerializeField] private TextMeshProUGUI _unlockStatusText;
    [SerializeField] private TextMeshProUGUI _unlockRequirementText;
    [SerializeField] private TextMeshProUGUI _unlockDescriptionText;
    [SerializeField] private GameObject _starterItemsFilter;
    [SerializeField] private GameObject _arsenalRoot;
    [SerializeField] private TMP_Text _arsenalCount;
    [SerializeField] private UnlockCardView[] _arsenalCards = Array.Empty<UnlockCardView>();
    [SerializeField] private WeaponPathsPanel _weaponPathsPanel;
    private bool _usingArsenal;
    private readonly Dictionary<(int, WeaponUpgradePath), UnlockCardView> _arsenalPaths = new();
    private Color? _arsenalOwnedColor;
    private string _weaponAchievementId;
    private EventTrigger.Entry _weaponLinkClick;
    private bool _weaponOverviewSized;
    private Vector2 _originalOverviewMin;
    private Vector2 _originalOverviewMax;

    private sealed class ArsenalPath : IUnlockable
    {
        public WeaponData Weapon { get; }
        public WeaponUpgradePath Path { get; }
        public string UnlockId => WeaponPathUnlockData.BuildUnlockId(Weapon, Path);
        public bool UnlockedFromStart => false;
        public UnlockRequirement Requirement => Path == WeaponUpgradePath.PathA ? Weapon.Requirement : null;

        public ArsenalPath(WeaponData weapon, WeaponUpgradePath path) => (Weapon, Path) = (weapon, path);
    }

    private static readonly (Vector2 Weapon, Vector2 PathA, Vector2 PathB)[] ArsenalPositions =
    {
        (new(.50f, .84f), new(.31f, .94f), new(.69f, .94f)),
        (new(.65f, .20f), new(.84f, .27f), new(.83f, .075f)),
        (new(.35f, .20f), new(.16f, .27f), new(.17f, .075f)),
        (new(.74f, .60f), new(.92f, .73f), new(.92f, .50f)),
        (new(.26f, .60f), new(.08f, .73f), new(.08f, .50f))
    };
    [SerializeField] private Button _purchaseButton;
    [SerializeField] private TextMeshProUGUI _purchaseButtonLabel;
    [SerializeField] private TextMeshProUGUI _purchaseFeedbackText;

    [Header("Upgrades tab")]
    [SerializeField, Tooltip("Meta stats/items shop presenter (Unlocks-style cards).")]
    private MetaUpgradeShopUI _metaUpgradeShop;

    [SerializeField] private ObjectiveRowView[] _authoredRows = Array.Empty<ObjectiveRowView>();
    [SerializeField] private UnlockCardView[] _authoredUnlocks = Array.Empty<UnlockCardView>();
    private readonly List<ObjectiveRowView> _objectiveRows = new();
    private readonly List<UnlockCardView> _unlockCards = new();

    private SaveManager _subscribedSaveManager;
    private ObjectiveRowView _selectedObjectiveRow;
    private UnlockCardView _selectedUnlockCard;
    private bool _keepPurchaseSelection;
    private bool _showStarterItems;
    private string _selectedAchievementId;
    private string _selectedUnlockId;
    private ObjectivesMenuTab _activeTab = ObjectivesMenuTab.Upgrades;
    private bool _initialized;
    private bool _authoredReferencesReported;
    private bool _hasShown;
    private bool _isVisible;
    private bool _refreshing;
    private bool _refreshPending;
    private bool _handlingPurchase;

    private bool _hideObtainedObjectives;
    private bool _hideUnlockOwned;
    private bool _hideUnlockAvailable;
    private bool _hideUnlockInsufficientScrap;

    public bool IsVisible => _isVisible;
    public ObjectivesMenuTab ActiveTab => _activeTab;
    public string SelectedAchievementId => _selectedAchievementId;
    public string SelectedUnlockId => _activeTab == ObjectivesMenuTab.Items && _metaUpgradeShop != null ? _metaUpgradeShop.SelectedItemId : _selectedUnlockId;
    public bool HasRequiredReferences =>
        _screenRoot != null &&
        _backButton != null &&
        _scrapText != null &&
        _objectivesTabButton != null &&
        _unlocksTabButton != null &&
        _objectivesTabRoot != null &&
        _unlocksTabRoot != null &&
        _objectivesScrollRect != null &&
        _objectivesScrollRect.viewport != null &&
        _objectivesContent != null &&
        _objectivesScrollRect.content == _objectivesContent &&
        _objectiveRowPrefab != null &&
        _objectivesEmptyState != null &&
        _objectivesDataUnavailableState != null &&
        _objectiveDetailRoot != null &&
        _objectiveDetailEmptyState != null &&
        _objectiveNameText != null &&
        _objectiveDescriptionText != null &&
        _objectiveProgressText != null &&
        _objectiveProgressBar != null &&
        _objectiveCompletionText != null &&
        _objectiveRewardText != null &&
        _catalog != null &&
        _unlocksScrollRect != null &&
        _unlocksScrollRect.viewport != null &&
        _unlocksContent != null &&
        _unlocksScrollRect.content == _unlocksContent &&
        _unlockCardPrefab != null &&
        _unlocksEmptyState != null &&
        _unlocksDataUnavailableState != null &&
        _unlockDetailRoot != null &&
        _unlockDetailEmptyState != null &&
        _unlockNameText != null &&
        _unlockTypeText != null &&
        _unlockStatusText != null &&
        _unlockRequirementText != null &&
        _purchaseButton != null &&
        _purchaseButtonLabel != null &&
        _purchaseFeedbackText != null;

    public event Action Closed;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        RefreshDevButtons();
        if (_isVisible)
            SubscribeToProgression();
    }

    private void OnDisable()
    {
        UnsubscribeFromProgression();
    }

    private void OnDestroy()
    {
        UnsubscribeFromProgression();
        UnwireAuthoredControls();
    }

    private void Update()
    {
        if (!_isVisible || (_screenStack != null && _screenStack.IsInputLocked))
            return;

        bool previousTab = (Keyboard.current != null && Keyboard.current.aKey.wasPressedThisFrame) ||
                           (Gamepad.current != null && Gamepad.current.leftShoulder.wasPressedThisFrame);
        bool nextTab = (Keyboard.current != null && Keyboard.current.dKey.wasPressedThisFrame) ||
                       (Gamepad.current != null && Gamepad.current.rightShoulder.wasPressedThisFrame);

        if (previousTab)
            SetActiveTab(PreviousTab(_activeTab), true);
        else if (nextTab)
            SetActiveTab(NextTab(_activeTab), true);
    }

    private static ObjectivesMenuTab NextTab(ObjectivesMenuTab tab)
    {
        return tab switch
        {
            ObjectivesMenuTab.Upgrades => ObjectivesMenuTab.Weapons,
            ObjectivesMenuTab.Weapons => ObjectivesMenuTab.Items,
            ObjectivesMenuTab.Items => ObjectivesMenuTab.Objectives,
            _ => ObjectivesMenuTab.Upgrades
        };
    }

    private static ObjectivesMenuTab PreviousTab(ObjectivesMenuTab tab)
    {
        return tab switch
        {
            ObjectivesMenuTab.Upgrades => ObjectivesMenuTab.Objectives,
            ObjectivesMenuTab.Weapons => ObjectivesMenuTab.Upgrades,
            ObjectivesMenuTab.Items => ObjectivesMenuTab.Weapons,
            _ => ObjectivesMenuTab.Items
        };
    }

    public void Show()
    {
        EnsureInitialized();
        RefreshDevButtons();
        EnsureFilterBars();
        ReportMissingAuthoredReferences();

        if (_screenRoot == null)
            return;

        _isVisible = true;
        SubscribeToProgression();
        RequestRefresh();

        ObjectivesMenuTab tab = _hasShown && _rememberLastTabForSession
            ? _activeTab
            : ObjectivesMenuTab.Upgrades;
        SetActiveTab(tab, false);

        _screenRoot.SetActive(true);
        _hasShown = true;
        if (_screenStack == null)
            FocusActiveTab();
    }

    public void Hide()
    {
        if (!_isVisible)
            return;

        _isVisible = false;
        UnsubscribeFromProgression();

        if (_screenRoot != null)
            _screenRoot.SetActive(false);

        Closed?.Invoke();
    }

    public void ShowObjectivesTab()
    {
        SetActiveTab(ObjectivesMenuTab.Objectives, true);
    }

    public void ShowAchievement(string achievementId)
    {
        if (string.IsNullOrEmpty(achievementId))
            return;

        SetActiveTab(ObjectivesMenuTab.Objectives, false);
        ObjectiveRowView row = FindObjectiveRow(achievementId);
        if (row == null)
        {
            RefreshObjectiveRows(SaveManager.Instance, achievementId);
            row = FindObjectiveRow(achievementId);
        }
        if (row != null)
            SelectObjective(row);
        FocusActiveTab();
    }

    public void ShowWeaponsTab()
    {
        SetActiveTab(ObjectivesMenuTab.Weapons, true);
    }

    public void ShowItemsTab()
    {
        SetActiveTab(ObjectivesMenuTab.Items, true);
    }

    public void ShowUpgradesTab()
    {
        SetActiveTab(ObjectivesMenuTab.Upgrades, true);
    }

    /// <summary>Used by the visible Back control and by authored cancel handlers.</summary>
    public void HandleBackRequested()
    {
        if (_screenStack != null && _screenStack.CurrentState == TitleScreenLocalState.Objectives)
        {
            _screenStack.CloseCurrent();
            return;
        }

        Hide();
    }

    public void RefreshContent()
    {
        RequestRefresh();
    }

    private void EnsureInitialized()
    {
        if (_initialized)
            return;

        _initialized = true;
        WireAuthoredControls();
        if (_screenStack != null)
        {
            _screenStack.ScreenOpened -= HandleScreenOpened;
            _screenStack.ScreenOpened += HandleScreenOpened;
        }
    }

    private void EnsureFilterBars()
    {
        Transform objectivesParent = ResolveFilterBarParent(_objectivesScrollRect, _objectivesTabRoot);
        DestroyFilterBarIfMisparented(_objectivesTabRoot, objectivesParent, "ObjectivesFilterBar");
        if (objectivesParent != null)
        {
            ObjectivesFilterChipBar objectivesBar = ObjectivesFilterChipBar.Ensure(
                objectivesParent,
                "ObjectivesFilterBar");
            objectivesBar?.AddOrBindChip(
                "HideObtained",
                "Hide obtained",
                () => _hideObtainedObjectives,
                value =>
                {
                    _hideObtainedObjectives = value;
                    RequestRefresh();
                });
            if (_objectivesScrollRect != null)
                ObjectivesFilterChipBar.SetTopInset(
                    _objectivesScrollRect.transform as RectTransform,
                    ObjectivesFilterChipBar.Height);
        }

        Transform unlocksParent = ResolveFilterBarParent(_unlocksScrollRect, _unlocksTabRoot);
        DestroyFilterBarIfMisparented(_unlocksTabRoot, unlocksParent, "UnlocksFilterBar");
        if (unlocksParent != null)
        {
            ObjectivesFilterChipBar unlocksBar = ObjectivesFilterChipBar.Ensure(
                unlocksParent,
                "UnlocksFilterBar");
            unlocksBar?.AddOrBindChip(
                "HideOwned",
                "Hide owned",
                () => _hideUnlockOwned,
                value =>
                {
                    _hideUnlockOwned = value;
                    RequestRefresh();
                });
            unlocksBar?.AddOrBindChip(
                "HideAvailable",
                "Hide available",
                () => _hideUnlockAvailable,
                value =>
                {
                    _hideUnlockAvailable = value;
                    RequestRefresh();
                });
            unlocksBar?.AddOrBindChip(
                "HideInsufficientScrap",
                "Hide no scrap",
                () => _hideUnlockInsufficientScrap,
                value =>
                {
                    _hideUnlockInsufficientScrap = value;
                    RequestRefresh();
                });
            if (_starterItemsFilter != null)
            {
                unlocksBar?.AddOrBindChip(
                    "ShowStarterItems", "Show base items", () => _showStarterItems,
                    value =>
                    {
                        _showStarterItems = value;
                        RequestRefresh();
                    });
            }

            if (_unlocksScrollRect != null)
                ObjectivesFilterChipBar.SetTopInset(
                    _unlocksScrollRect.transform as RectTransform,
                    ObjectivesFilterChipBar.Height);
        }
    }

    /// <summary>
    /// Igual que Upgrades: la barra vive en el panel del grid/lista,
    /// no en el tab completo, para no tapar el panel de detalle.
    /// </summary>
    private static Transform ResolveFilterBarParent(ScrollRect scrollRect, GameObject tabRoot)
    {
        if (scrollRect == null)
            return tabRoot != null ? tabRoot.transform : null;

        Transform parent = scrollRect.transform.parent;
        // Authored layout: Scroll → Viewport → List/Grid panel. Prefer the panel.
        if (parent != null &&
            parent.name.IndexOf("Viewport", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
            parent.parent != null)
        {
            parent = parent.parent;
        }

        return parent != null ? parent : tabRoot != null ? tabRoot.transform : null;
    }

    private static void DestroyFilterBarIfMisparented(GameObject tabRoot, Transform correctParent, string barName)
    {
        if (tabRoot == null || string.IsNullOrEmpty(barName))
            return;

        Transform[] transforms = tabRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform candidate = transforms[i];
            if (candidate == null || candidate.name != barName)
                continue;
            if (correctParent != null && candidate.parent == correctParent)
                continue;

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(candidate.gameObject);
            else
                UnityEngine.Object.DestroyImmediate(candidate.gameObject);
        }
    }

    private void WireAuthoredControls()
    {
        WireButton(_backButton, HandleBackRequested);
        WireButton(_objectivesTabButton, ShowObjectivesTab);
        WireButton(_unlocksTabButton, ShowWeaponsTab);
        WireButton(_itemsTabButton, ShowItemsTab);
        WireButton(_upgradesTabButton, ShowUpgradesTab);
        WireButton(_purchaseButton, HandlePurchaseRequested);
        RefreshDevButtons();
    }

    private void UnwireAuthoredControls()
    {
        if (_screenStack != null)
            _screenStack.ScreenOpened -= HandleScreenOpened;
        UnwireButton(_backButton, HandleBackRequested);
        UnwireButton(_objectivesTabButton, ShowObjectivesTab);
        UnwireButton(_unlocksTabButton, ShowWeaponsTab);
        UnwireButton(_itemsTabButton, ShowItemsTab);
        UnwireButton(_upgradesTabButton, ShowUpgradesTab);
        UnwireButton(_purchaseButton, HandlePurchaseRequested);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        UnwireButton(_devResetProgressButton, HandleDevResetProgressRequested);
        UnwireButton(_devMaxUpgradesButton, HandleDevMaxUpgradesRequested);
#endif
    }

    private bool DevButtonsEnabled
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return _enableDevButtons;
#else
            return false;
#endif
        }
    }

    private void RefreshDevButtons()
    {
        bool enabled = DevButtonsEnabled;
        SetDevButtonState(_devResetProgressButton, enabled);
        SetDevButtonState(_devMaxUpgradesButton, enabled);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        UnwireButton(_devResetProgressButton, HandleDevResetProgressRequested);
        UnwireButton(_devMaxUpgradesButton, HandleDevMaxUpgradesRequested);
        if (enabled)
        {
            WireButton(_devResetProgressButton, HandleDevResetProgressRequested);
            WireButton(_devMaxUpgradesButton, HandleDevMaxUpgradesRequested);
        }
#endif
    }

    private static void SetDevButtonState(Button button, bool enabled)
    {
        if (button == null)
            return;

        button.interactable = enabled;
        button.gameObject.SetActive(enabled);
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void HandleDevResetProgressRequested()
    {
        if (!DevButtonsEnabled)
            return;

        SaveManager save = SaveManager.Instance;
        if (save == null)
            return;

        save.ResetProgress();
        _selectedAchievementId = null;
        _selectedUnlockId = null;
        _selectedObjectiveRow = null;
        _selectedUnlockCard = null;
        RequestRefresh();
        Debug.Log("ObjectivesMenuUI: DEV reset — scrap, unlocks y challenges borrados.");
    }

    private void HandleDevMaxUpgradesRequested()
    {
        if (!DevButtonsEnabled)
            return;

        SaveManager save = SaveManager.Instance;
        if (save == null)
            return;

        int granted = _metaUpgradeShop != null ? _metaUpgradeShop.DevMaxOutAllUpgrades() : 0;
        save.DevSetScrap(DevScrapTarget);
        save.DevCommit();   // single write for the whole batch

        RequestRefresh();

        if (_metaUpgradeShop == null)
            Debug.LogWarning("ObjectivesMenuUI: DEV max upgrades — no MetaUpgradeShopUI wired, only scrap was set.", this);
        else
            Debug.Log($"ObjectivesMenuUI: DEV max upgrades — {granted} niveles otorgados, scrap en {save.Scrap}.");
    }
#endif

    private void HandleScreenOpened(TitleScreenLocalState state)
    {
        if (state == TitleScreenLocalState.Objectives &&
            _isVisible &&
            (_screenStack == null || !_screenStack.IsInputLocked))
        {
            FocusActiveTab();
        }
    }

    private static void WireButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null)
            return;

        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private static void UnwireButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null)
            button.onClick.RemoveListener(action);
    }

    private void SubscribeToProgression()
    {
        SaveManager current = SaveManager.Instance;
        if (_subscribedSaveManager == current)
            return;

        UnsubscribeFromProgression();
        _subscribedSaveManager = current;
        if (_subscribedSaveManager == null)
            return;

        _subscribedSaveManager.OnScrapChanged += HandleProgressionChanged;
        _subscribedSaveManager.OnUnlocksChanged += HandleProgressionChanged;
        _subscribedSaveManager.OnAchievementUnlocked += HandleAchievementUnlocked;
    }

    private void UnsubscribeFromProgression()
    {
        if (_subscribedSaveManager == null)
            return;

        _subscribedSaveManager.OnScrapChanged -= HandleProgressionChanged;
        _subscribedSaveManager.OnUnlocksChanged -= HandleProgressionChanged;
        _subscribedSaveManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
        _subscribedSaveManager = null;
    }

    private void HandleProgressionChanged()
    {
        RequestRefresh();
    }

    private void HandleAchievementUnlocked(AchievementDefinition achievement)
    {
        RequestRefresh();
    }

    private void RequestRefresh()
    {
        if (!_isVisible)
            return;

        if (_refreshing || _handlingPurchase)
        {
            _refreshPending = true;
            return;
        }

        do
        {
            _refreshPending = false;
            _refreshing = true;
            RefreshAuthoredPresentation();
            _refreshing = false;
        }
        while (_refreshPending && !_handlingPurchase);
    }

    private void RefreshAuthoredPresentation()
    {
        SaveManager saveManager = SaveManager.Instance;
        if (_scrapText != null)
            _scrapText.text = saveManager != null ? $"{saveManager.Scrap:N0} SCRAP" : "- SCRAP";

        RefreshObjectiveRows(saveManager);
        RefreshUnlockCards(saveManager);
        ApplyTabVisibility();
    }

    private void RefreshObjectiveRows(SaveManager saveManager, string revealAchievementId = null)
    {
        string selectionToRestore = _selectedAchievementId;
        bool restoreAdvancement = _advancementSelected;
        ClearObjectiveRows();

        bool dataAvailable = saveManager != null;
        IReadOnlyList<AchievementDefinition> achievements = dataAvailable
            ? saveManager.AchievementCatalog
            : null;
        bool hasAdvancement = dataAvailable && _advancementTrack != null;
        SetActive(_advancementTrack != null ? _advancementTrack.gameObject : null, hasAdvancement);
        if (hasAdvancement)
            _advancementTrack.Bind(saveManager.TotalEscapes, SelectAdvancement);

        int validCount = CountValidAchievements(achievements) + (hasAdvancement ? 1 : 0);
        bool templateAvailable = _objectiveRowPrefab != null && _objectivesContent != null;

        SetActive(_objectivesDataUnavailableState, !dataAvailable || (validCount > 0 && !templateAvailable));

        if (!dataAvailable || validCount == 0 || !templateAvailable)
        {
            SetActive(_objectivesEmptyState, dataAvailable && validCount == 0);
            ClearObjectiveDetails();
            return;
        }

        for (int i = 0; i < achievements.Count; i++)
        {
            AchievementDefinition achievement = achievements[i];
            if (achievement == null)
                continue;

            bool completed = saveManager.IsAchievementUnlocked(achievement);
            if (_hideObtainedObjectives && completed && achievement.AchievementId != revealAchievementId)
                continue;

            float current = Mathf.Min(saveManager.GetProgress(achievement), achievement.TargetValue);
            if (_objectiveRows.Count >= _authoredRows.Length) { Debug.LogError("Objectives: authored row capacity exhausted. Re-author the title scene.", this); break; }
            ObjectiveRowView row = _authoredRows[_objectiveRows.Count];
            row.gameObject.SetActive(true);
            row.Bind(
                achievement,
                current,
                achievement.TargetValue,
                completed,
                HandleObjectiveFocused);
            _objectiveRows.Add(row);
        }

        SetActive(_objectivesEmptyState, _objectiveRows.Count == 0 && !hasAdvancement);
        if (hasAdvancement)
            _advancementTrack.LinkNext(_objectiveRows.Count > 0 ? _objectiveRows[0].Button : null);
        if (hasAdvancement && (restoreAdvancement || string.IsNullOrEmpty(selectionToRestore) || _objectiveRows.Count == 0))
        {
            SelectAdvancement();
            return;
        }

        if (_objectiveRows.Count == 0)
        {
            ClearObjectiveDetails();
            return;
        }

        ObjectiveRowView selection = FindObjectiveRow(selectionToRestore);
        SelectObjective(selection != null ? selection : _objectiveRows[0]);
    }

    private void RefreshUnlockCards(SaveManager saveManager)
    {
        string selectionToRestore = _selectedUnlockId;
        ClearUnlockCards();

        bool dataAvailable = saveManager != null && _catalog != null;
        int validCount = dataAvailable ? CountCatalogItems(_catalog) : 0;
        bool arsenalAvailable = dataAvailable && _arsenalRoot != null && _catalog.Weapons.Count <= Mathf.Min(_arsenalCards.Length, ArsenalPositions.Length);
        _usingArsenal = arsenalAvailable && _activeTab == ObjectivesMenuTab.Weapons;
        SetActive(_arsenalRoot, _usingArsenal);
        Transform unlockGrid = ResolveFilterBarParent(_unlocksScrollRect, _unlocksTabRoot);
        if (unlockGrid != null && unlockGrid != _unlocksTabRoot?.transform)
            SetActive(unlockGrid.gameObject, !_usingArsenal);
        bool templateAvailable = _unlockCardPrefab != null && _unlocksContent != null;

        SetActive(_unlocksDataUnavailableState, !dataAvailable || (validCount > 0 && !templateAvailable));

        if (!dataAvailable || validCount == 0 || !templateAvailable)
        {
            SetActive(_unlocksEmptyState, dataAvailable && validCount == 0);
            ClearUnlockDetails();
            return;
        }

        if (_activeTab == ObjectivesMenuTab.Items && _metaUpgradeShop == null)
        {
            foreach (PassiveItemData item in _catalog.ItemsInMenuOrder(saveManager))
            {
                if (_showStarterItems || !item.UnlockedFromStart)
                    CreateUnlockCard(item, item.DisplayName, "PASSIVE", saveManager);
            }
        }
        else if (_usingArsenal)
        {
            RefreshArsenal(saveManager);
        }
        else
        {
            foreach (WeaponData weapon in _catalog.Weapons)
                if (weapon != null)
                    CreateUnlockCard(weapon, weapon.DisplayName, "WEAPON", saveManager);

            if (_activeTab == ObjectivesMenuTab.Weapons)
                foreach (WeaponPathUnlockData path in _catalog.WeaponPathUnlocks)
                    if (path != null)
                        CreateUnlockCard(path, GetPathName(path.Weapon, path.Path, path.DisplayName), "PATH", saveManager);
        }
        SetActive(_unlocksEmptyState, _unlockCards.Count == 0);
        if (_unlockCards.Count == 0 && _unlocksEmptyState != null)
        {
            TMP_Text empty = _unlocksEmptyState.GetComponentInChildren<TMP_Text>(true);
            if (empty != null)
                empty.text = _activeTab == ObjectivesMenuTab.Items && !_showStarterItems
                    ? "NO ITEMS TO SHOW\nTry Show Base Items or change the filters."
                    : "NOTHING TO SHOW\nTry changing the filters.";
        }
        if (_unlockCards.Count == 0)
        {
            ClearUnlockDetails();
            return;
        }

        UnlockCardView selection = FindUnlockCard(selectionToRestore);
        SelectUnlock(selection ?? (_keepPurchaseSelection ? null : _unlockCards[0]));

    }

    private void RefreshArsenal(SaveManager save)
    {
        _weaponPathsPanel?.ShowOverview();
        if (_arsenalCards.Length > 0)
            _arsenalOwnedColor ??= _arsenalCards[0].Button.image.color;
        for (int i = 0; i < _catalog.Weapons.Count; i++)
        {
            WeaponData weapon = _catalog.Weapons[i];
            if (weapon == null)
                continue;

            UnlockCardView root = _arsenalCards[i];
            var positions = ArsenalPositions[i];
            PlaceArsenalCard(root, positions.Weapon, new Vector2(.18f, .13f));
            BindArsenalCard(root, weapon, weapon.DisplayName, "WEAPON", ResolveUnlockState(weapon, save));
            AddArsenalPath(i, weapon, WeaponUpgradePath.PathA, weapon.PathA, positions.PathA, save);
            AddArsenalPath(i, weapon, WeaponUpgradePath.PathB, weapon.PathB, positions.PathB, save);
        }

        if (_arsenalCount != null)
        {
            int owned = 0;
            foreach (UnlockCardView card in _unlockCards)
                if (card.State == UnlockCardState.Owned)
                    owned++;
            _arsenalCount.text = $"{owned} / {_unlockCards.Count} unlocked";
        }

        ArsenalRingGraphic lines = _arsenalRoot.GetComponentInChildren<ArsenalRingGraphic>(true);
        if (lines != null)
            lines.SetArsenalCards(_arsenalCards, _arsenalPaths);
    }

    private void AddArsenalPath(int index, WeaponData weapon, WeaponUpgradePath path,
        WeaponUpgradePathData branch, Vector2 position, SaveManager save)
    {
        if (branch == null)
            return;

        var key = (index, path);
        if (!_arsenalPaths.TryGetValue(key, out UnlockCardView card))
        {
            card = Instantiate(_arsenalCards[index], _arsenalRoot.transform);
            card.name = $"Weapon {index + 1} {path}";
            _arsenalPaths.Add(key, card);
        }

        WeaponPathUnlockData unlock = FindPathUnlock(weapon, path);
        IUnlockable item = unlock != null ? unlock : new ArsenalPath(weapon, path);
        UnlockCardState state = unlock != null ? ResolveUnlockState(unlock, save) :
            save.IsUnlocked(weapon) && save.IsPathUnlocked(weapon, path) ? UnlockCardState.Owned :
            path == WeaponUpgradePath.PathA && ResolveUnlockState(weapon, save) == UnlockCardState.AchievementLocked
                ? UnlockCardState.AchievementLocked : UnlockCardState.Unavailable;
        PlaceArsenalCard(card, position, new Vector2(.15f, .105f));
        BindArsenalCard(card, item, branch.PathName, "PATH", state);
    }

    private static void PlaceArsenalCard(UnlockCardView card, Vector2 center, Vector2 size)
    {
        var rect = (RectTransform)card.transform;
        rect.anchorMin = center - size * .5f;
        rect.anchorMax = center + size * .5f;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private void BindArsenalCard(UnlockCardView card, IUnlockable item, string name, string kind, UnlockCardState state)
    {
        card.gameObject.SetActive(true);
        card.BindArsenal(item, name, kind, state, HandleUnlockFocused, _arsenalOwnedColor ?? Color.white);
        _unlockCards.Add(card);
    }

    private static string GetPathName(WeaponData weapon, WeaponUpgradePath path, string fallback)
        => (path == WeaponUpgradePath.PathA ? weapon?.PathA?.PathName : weapon?.PathB?.PathName) ?? fallback;


    private void CreateUnlockCard(IUnlockable item, string displayName, string itemType, SaveManager saveManager)
    {
        UnlockCardState state = ResolveUnlockState(item, saveManager);
        if (!_usingArsenal && ShouldHideUnlock(state))
            return;

        UnlockCardView[] slots = _usingArsenal ? _arsenalCards : _authoredUnlocks;
        if (_unlockCards.Count >= slots.Length) { Debug.LogError("Objectives: authored unlock capacity exhausted. Re-author the title scene.", this); return; }
        UnlockCardView card = slots[_unlockCards.Count];
        card.gameObject.SetActive(true);
        card.Bind(item, displayName, itemType, state, HandleUnlockFocused);
        if (_activeTab == ObjectivesMenuTab.Weapons)
            card.EnableFocusPreview();
        _unlockCards.Add(card);
    }

    private bool ShouldHideUnlock(UnlockCardState state)
    {
        if (_hideUnlockOwned && state == UnlockCardState.Owned)
            return true;
        if (_hideUnlockAvailable && state == UnlockCardState.Purchasable)
            return true;
        if (_hideUnlockInsufficientScrap && state == UnlockCardState.InsufficientScrap)
            return true;
        return false;
    }

    private void HandleObjectiveFocused(ObjectiveRowView row)
    {
        if (row != null)
            SelectObjective(row);
    }

    private void SelectAdvancement()
    {
        if (_advancementTrack == null || SaveManager.Instance == null)
            return;

        _advancementSelected = true;
        _selectedObjectiveRow = null;
        _selectedAchievementId = null;
        foreach (ObjectiveRowView row in _objectiveRows) row.SetSelected(false);
        _advancementTrack.SetSelected(true);
        var tier = _advancementTrack.TierForEscapes(SaveManager.Instance.TotalEscapes);
        SetActive(_objectiveDetailRoot, true);
        SetActive(_objectiveDetailEmptyState, false);
        SetText(_objectiveNameText, "Defeat the Scrapyard");
        SetText(_objectiveDescriptionText, "Complete runs by opening the door and escaping.");
        SetText(_objectiveProgressText, string.Empty);
        SetText(_objectiveCompletionText, string.Empty);
        SetText(_objectiveRewardText, string.Empty);
        SetObjectiveIcon(null);
        if (_objectiveProgressBar != null) SetActive(_objectiveProgressBar.gameObject, false);
        if (_advancementSummary != null)
        {
            _advancementSummary.text = MenuAdvancementTrack.DescribeTotal(tier);
            SetActive(_advancementSummary.gameObject, true);
        }
        if (_activeTab == ObjectivesMenuTab.Objectives)
            ScrollIntoView(_objectivesScrollRect, _advancementTrack.transform as RectTransform);
    }

    private void SetAchievementDetails()
    {
        _advancementSelected = false;
        _advancementTrack?.SetSelected(false);
        if (_advancementSummary != null) SetActive(_advancementSummary.gameObject, false);
        if (_objectiveProgressBar != null) SetActive(_objectiveProgressBar.gameObject, true);
    }

    private void SelectObjective(ObjectiveRowView row)
    {
        SetAchievementDetails();
        _selectedObjectiveRow = row;
        _selectedAchievementId = row != null ? row.Achievement.AchievementId : null;

        for (int i = 0; i < _objectiveRows.Count; i++)
            _objectiveRows[i].SetSelected(_objectiveRows[i] == row);

        UpdateObjectiveDetails();
        ScrollIntoView(_objectivesScrollRect, row != null ? row.transform as RectTransform : null);
    }

    private void UpdateObjectiveDetails()
    {
        if (_selectedObjectiveRow == null)
        {
            ClearObjectiveDetails();
            return;
        }

        AchievementDefinition achievement = _selectedObjectiveRow.Achievement;
        SetActive(_objectiveDetailRoot, true);
        SetActive(_objectiveDetailEmptyState, false);

        SetText(_objectiveNameText, achievement.DisplayName);
        SetText(_objectiveDescriptionText, achievement.Description);
        SetText(
            _objectiveProgressText,
            $"{ObjectiveRowView.FormatValue(_selectedObjectiveRow.CurrentProgress)} / {ObjectiveRowView.FormatValue(_selectedObjectiveRow.TargetProgress)}");
        SetText(_objectiveCompletionText, _selectedObjectiveRow.IsComplete ? "COMPLETE" : "IN PROGRESS");
        SetText(_objectiveRewardText, BuildObjectiveRewardText(achievement));
        SetObjectiveIcon(AchievementUiIcons.Resolve(achievement));

        if (_objectiveProgressBar != null)
        {
            _objectiveProgressBar.minValue = 0f;
            _objectiveProgressBar.maxValue = Mathf.Max(0.0001f, _selectedObjectiveRow.TargetProgress);
            _objectiveProgressBar.SetValueWithoutNotify(_selectedObjectiveRow.CurrentProgress);
        }
    }

    private string BuildObjectiveRewardText(AchievementDefinition achievement)
    {
        StringBuilder builder = new();
        if (achievement.ScrapReward > 0)
            builder.Append("REWARD: ").Append(achievement.ScrapReward).Append(" SCRAP");

        if (_catalog != null)
        {
            var seen = new HashSet<string>();
            AppendAssociatedUnlocks(builder, achievement, _catalog.Weapons, seen);
            AppendAssociatedUnlocks(builder, achievement, _catalog.PassiveItems, seen);
            AppendAssociatedUnlocks(builder, achievement, _catalog.WeaponPathUnlocks, seen);
        }

        return builder.Length > 0 ? builder.ToString() : "NO REWARD LISTED";
    }

    private static void AppendAssociatedUnlocks<T>(StringBuilder builder, AchievementDefinition achievement,
        IReadOnlyList<T> items, HashSet<string> seen) where T : UnityEngine.Object, IUnlockable
    {
        if (items == null)
            return;

        foreach (T item in items)
        {
            if (item == null) continue;
            bool granted = false;
            foreach (string id in achievement.RewardUnlockIds ?? Array.Empty<string>())
                if (id == item.UnlockId) { granted = true; break; }
            if ((!granted && item.Requirement?.RequiredAchievement?.AchievementId != achievement.AchievementId)
                || !seen.Add(item.UnlockId)) continue;

            string displayName = item switch
            {
                WeaponPathUnlockData path => (path.Path == WeaponUpgradePath.PathA
                    ? path.Weapon?.PathA?.PathName : path.Weapon?.PathB?.PathName) ?? path.DisplayName,
                WeaponData weapon => weapon.DisplayName,
                PassiveItemData passive => passive.DisplayName,
                _ => string.Empty
            };
            if (string.IsNullOrEmpty(displayName)) continue;
            if (builder.Length > 0) builder.Append('\n');
            builder.Append(granted ? "UNLOCKS: " : "REQUIRED FOR: ").Append(displayName);
        }
    }

    private void ClearObjectiveDetails()
    {
        SetAchievementDetails();
        _selectedObjectiveRow = null;
        _selectedAchievementId = null;
        SetActive(_objectiveDetailRoot, false);
        SetActive(_objectiveDetailEmptyState, true);
        SetText(_objectiveNameText, string.Empty);
        SetText(_objectiveDescriptionText, string.Empty);
        SetText(_objectiveProgressText, string.Empty);
        SetText(_objectiveCompletionText, string.Empty);
        SetText(_objectiveRewardText, string.Empty);
        SetObjectiveIcon(null);
        if (_objectiveProgressBar != null)
            _objectiveProgressBar.SetValueWithoutNotify(0f);
    }

    private void HandleUnlockFocused(UnlockCardView card)
    {
        if (card != null)
            SelectUnlock(card);
    }

    private void SelectUnlock(UnlockCardView card)
    {
        _selectedUnlockCard = card;
        _selectedUnlockId = card?.Item?.UnlockId;

        for (int i = 0; i < _unlockCards.Count; i++)
            _unlockCards[i].SetSelected(_unlockCards[i] == card);

        SetPurchaseFeedback(string.Empty);
        UpdateUnlockDetails();
        if (!_usingArsenal)
            ScrollIntoView(_unlocksScrollRect, card != null ? card.transform as RectTransform : null);
    }

    private void UpdateUnlockDetails()
    {
        if (_selectedUnlockCard == null || _selectedUnlockCard.Item == null)
        {
            ClearUnlockDetails();
            return;
        }

        IUnlockable item = _selectedUnlockCard.Item;
        UnlockRequirement requirement = item.Requirement;
        bool weapons = _activeTab == ObjectivesMenuTab.Weapons;
        UnlockCardState state = _selectedUnlockCard.State;
        bool owned = state == UnlockCardState.Owned;
        bool achievementLocked = weapons && state == UnlockCardState.AchievementLocked;
        SetActive(_unlockDetailRoot, true);
        SetActive(_unlockDetailEmptyState, false);
        SetText(_unlockNameText, _selectedUnlockCard.DisplayName);
        SetText(_unlockTypeText, weapons ? string.Empty : _selectedUnlockCard.ItemType);
        SetText(_unlockStatusText, weapons ? string.Empty : GetUnlockStateLabel(state));
        SetText(_unlockRequirementText, weapons || owned ? string.Empty : BuildRequirementText(requirement));
        _weaponPathsPanel?.ShowOverview();
        ConfigureWeaponOverview(weapons);
        AchievementDefinition achievement = achievementLocked ? requirement?.RequiredAchievement : null;
        SetWeaponAchievementLink(achievement?.AchievementId);
        SetText(_unlockDescriptionText, achievement != null
            ? $"Complete \"<link=weapon-challenge><b><u>{achievement.DisplayName}</u></b></link>\" to unlock."
            : achievementLocked || (weapons && state == UnlockCardState.Unavailable)
                ? "Unlock requirement unavailable."
                : DescribeUnlock(item));

        if (_purchaseButton == null)
            return;

        _purchaseButton.gameObject.SetActive(!owned && !achievementLocked && (!weapons || state != UnlockCardState.Unavailable));
        _purchaseButton.interactable = state == UnlockCardState.Purchasable;

        string actionLabel = state switch
        {
            UnlockCardState.Owned => "OWNED",
            UnlockCardState.AchievementLocked => "LOCKED",
            UnlockCardState.InsufficientScrap => requirement != null ? $"NEED {requirement.ScrapPrice} SCRAP" : "LOCKED",
            UnlockCardState.Unavailable => "UNAVAILABLE",
            _ when requirement != null && requirement.ScrapPrice > 0 => $"PURCHASE - {requirement.ScrapPrice} SCRAP",
            _ => "UNLOCK"
        };
        SetText(_purchaseButtonLabel, actionLabel);
    }

    private void ConfigureWeaponOverview(bool weapons)
    {
        if (_unlockDescriptionText == null)
            return;
        RectTransform rect = _unlockDescriptionText.rectTransform;
        if (!_weaponOverviewSized)
        {
            _originalOverviewMin = rect.anchorMin;
            _originalOverviewMax = rect.anchorMax;
            _weaponOverviewSized = true;
        }
        rect.anchorMin = weapons ? new Vector2(_originalOverviewMin.x, .28f) : _originalOverviewMin;
        rect.anchorMax = _originalOverviewMax;
    }

    private void SetWeaponAchievementLink(string achievementId)
    {
        _weaponAchievementId = achievementId;
        if (_unlockDescriptionText == null)
            return;
        _unlockDescriptionText.raycastTarget = !string.IsNullOrEmpty(achievementId);
        if (!_unlockDescriptionText.raycastTarget || _weaponLinkClick != null)
            return;

        var trigger = _unlockDescriptionText.GetComponent<EventTrigger>() ??
            _unlockDescriptionText.gameObject.AddComponent<EventTrigger>();
        _weaponLinkClick = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        _weaponLinkClick.callback.AddListener(HandleWeaponLinkClick);
        trigger.triggers.Add(_weaponLinkClick);
    }

    private void HandleWeaponLinkClick(BaseEventData data)
    {
        if (_activeTab != ObjectivesMenuTab.Weapons || string.IsNullOrEmpty(_weaponAchievementId) ||
            data is not PointerEventData pointer || pointer.button != PointerEventData.InputButton.Left)
            return;

        int link = TMP_TextUtilities.FindIntersectingLink(
            _unlockDescriptionText, pointer.position, pointer.pressEventCamera);
        if (link >= 0 && _unlockDescriptionText.textInfo.linkInfo[link].GetLinkID() == "weapon-challenge")
            ShowAchievement(_weaponAchievementId);
    }

    private static string DescribeUnlock(IUnlockable item) => item switch
    {
        WeaponData weapon => WeaponPathsPanel.Describe(weapon.WeaponType, WeaponUpgradePath.None),
        WeaponPathUnlockData path when path.Weapon != null => WeaponPathsPanel.Describe(path.Weapon.WeaponType, path.Path),
        ArsenalPath path => WeaponPathsPanel.Describe(path.Weapon.WeaponType, path.Path),
        PassiveItemData passive => DescribePassive(passive),
        _ => string.Empty
    };



    internal static string DescribePassive(PassiveItemData item)
    {
        var summary = new StringBuilder();
        foreach (PassiveStatBonus bonus in item.BonusesPerLevel)
        {
            if (bonus.ValuesPerLevel == null || bonus.ValuesPerLevel.Length == 0)
                continue;
            if (summary.Length > 0) summary.Append("  /  ");
            string stat = System.Text.RegularExpressions.Regex.Replace(bonus.StatType.ToString(), "([a-z])([A-Z])", "$1 $2");
            float value = bonus.GetValueForLevel(1);
            summary.Append(stat).Append(' ');
            if (bonus.ModifierType == StatModifierType.Multiplicative)
                summary.Append('×').Append(value.ToString("0.##"));
            else
                summary.Append(value.ToString("+0.##;-0.##;0"));
        }

        return summary.Length == 0 ? "Available in the passive item pool once unlocked." : $"Level 1: {summary}";
    }

    private void HandlePurchaseRequested()
    {
        if (_handlingPurchase ||
            _selectedUnlockCard == null ||
            _selectedUnlockCard.Item == null ||
            _selectedUnlockCard.State != UnlockCardState.Purchasable ||
            SaveManager.Instance == null)
        {
            return;
        }

        IUnlockable item = _selectedUnlockCard.Item;
        UnlockRequirement requirement = item.Requirement;
        if (requirement == null)
            return;

        bool purchased;
        _handlingPurchase = true;
        try { purchased = SaveManager.Instance.TryPurchase(item); }
        finally { _handlingPurchase = false; }

        // A purchase hidden by a filter must not make a repeated Submit buy the next card.
        _keepPurchaseSelection = true;
        try { RequestRefresh(); }
        finally { _keepPurchaseSelection = false; }
        SetPurchaseFeedback(purchased ? string.Empty : "PURCHASE REJECTED");
        UpdateUnlockDetails();
    }

    private void ClearUnlockDetails()
    {
        _selectedUnlockCard = null;
        _selectedUnlockId = null;
        _weaponPathsPanel?.ShowOverview();
        SetWeaponAchievementLink(null);
        SetActive(_unlockDetailRoot, false);
        SetActive(_unlockDetailEmptyState, true);
        SetText(_unlockNameText, string.Empty);
        SetText(_unlockTypeText, string.Empty);
        SetText(_unlockStatusText, string.Empty);
        SetText(_unlockRequirementText, string.Empty);
        SetText(_unlockDescriptionText, string.Empty);
        SetText(_purchaseButtonLabel, "UNAVAILABLE");
        SetPurchaseFeedback(string.Empty);
        if (_purchaseButton != null)
            _purchaseButton.interactable = false;
    }

    private WeaponPathUnlockData FindPathUnlock(WeaponData weapon, WeaponUpgradePath path)
    {
        if (weapon == null || _catalog == null)
            return null;
        foreach (var data in _catalog.WeaponPathUnlocks)
        {
            if (data != null && data.Weapon == weapon && data.Path == path)
                return data;
        }
        return null;
    }

    private void SetActiveTab(ObjectivesMenuTab tab, bool focus)
    {
        bool categoryChanged = tab != _activeTab;
        _activeTab = tab;
        ApplyTabVisibility();
        if (categoryChanged && (tab == ObjectivesMenuTab.Weapons || tab == ObjectivesMenuTab.Items))
            RefreshUnlockCards(SaveManager.Instance);
        if (focus)
            FocusActiveTab();
    }

    private void ApplyTabVisibility()
    {
        bool objectivesActive = _activeTab == ObjectivesMenuTab.Objectives;
        bool weaponsActive = _activeTab == ObjectivesMenuTab.Weapons;
        bool itemsActive = _activeTab == ObjectivesMenuTab.Items;
        bool sharedItems = itemsActive && _metaUpgradeShop != null;
        bool unlocksActive = weaponsActive || (itemsActive && !sharedItems);
        bool upgradesActive = _activeTab == ObjectivesMenuTab.Upgrades;

        SetActive(_objectivesTabRoot, objectivesActive);
        SetActive(_unlocksTabRoot, unlocksActive);
        _metaUpgradeShop?.SetAchievementNavigation(ShowAchievement);
        _metaUpgradeShop?.SetItemsMode(sharedItems);
        SetActive(_upgradesTabRoot, upgradesActive || sharedItems);
        SetActive(_objectivesTabSelectedState, objectivesActive);
        SetActive(_unlocksTabSelectedState, weaponsActive);
        SetActive(_itemsTabSelectedState, itemsActive);
        SetActive(_starterItemsFilter, itemsActive && !sharedItems);
        SetActive(_upgradesTabSelectedState, upgradesActive);

        if (upgradesActive || sharedItems)
            _metaUpgradeShop?.Rebuild();
    }

    private void FocusActiveTab()
    {
        if (_activeTab == ObjectivesMenuTab.Objectives)
        {
            if (_advancementSelected && _advancementTrack != null)
                _advancementTrack.Focus();
            else if (_selectedObjectiveRow != null)
            {
                _selectedObjectiveRow.Focus();
                ScrollIntoView(_objectivesScrollRect, _selectedObjectiveRow.transform as RectTransform);
            }
            else if (_objectivesTabButton != null)
                Focus(_objectivesTabButton.gameObject);
            return;
        }

        if (_activeTab == ObjectivesMenuTab.Upgrades || (_activeTab == ObjectivesMenuTab.Items && _metaUpgradeShop != null))
        {
            if (_metaUpgradeShop != null)
                _metaUpgradeShop.FocusFirst();
            else if (_upgradesTabButton != null)
                Focus((_activeTab == ObjectivesMenuTab.Items ? _itemsTabButton : _upgradesTabButton)?.gameObject);
            return;
        }

        if (_selectedUnlockCard != null)
        {
            _selectedUnlockCard.Focus();
            if (!_usingArsenal) ScrollIntoView(_unlocksScrollRect, _selectedUnlockCard.transform as RectTransform);
        }
        else if (_activeTab == ObjectivesMenuTab.Items && _starterItemsFilter != null && _starterItemsFilter.activeInHierarchy)
            Focus(_starterItemsFilter);
        else
            Focus((_activeTab == ObjectivesMenuTab.Items ? _itemsTabButton : _unlocksTabButton)?.gameObject);
    }

    internal static void ScrollIntoView(ScrollRect scrollRect, RectTransform target)
    {
        if (scrollRect == null ||
            target == null ||
            scrollRect.content == null ||
            scrollRect.viewport == null ||
            !scrollRect.gameObject.activeInHierarchy ||
            !target.gameObject.activeInHierarchy)
        {
            return;
        }

        // Dynamic rows/cards are laid out immediately before focus can move to them. Rebuild
        // first so the real content height (notably the 17-card unlock grid) is available.
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);
        Canvas.ForceUpdateCanvases();

        Bounds targetBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scrollRect.viewport, target);
        Rect viewportRect = scrollRect.viewport.rect;
        const float focusPadding = 8f;
        float upperLimit = viewportRect.yMax - focusPadding;
        float lowerLimit = viewportRect.yMin + focusPadding;
        float verticalOffset = 0f;

        if (targetBounds.max.y > upperLimit)
            verticalOffset = targetBounds.max.y - upperLimit;
        else if (targetBounds.min.y < lowerLimit)
            verticalOffset = targetBounds.min.y - lowerLimit;

        if (Mathf.Abs(verticalOffset) <= 0.01f)
            return;

        scrollRect.StopMovement();
        Vector2 contentPosition = scrollRect.content.anchoredPosition;
        contentPosition.y -= verticalOffset;
        scrollRect.content.anchoredPosition = contentPosition;
        Canvas.ForceUpdateCanvases();
    }

    private static void Focus(GameObject target)
    {
        if (target != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(target);
    }

    private ObjectiveRowView FindObjectiveRow(string achievementId)
    {
        if (string.IsNullOrEmpty(achievementId))
            return null;

        for (int i = 0; i < _objectiveRows.Count; i++)
        {
            ObjectiveRowView row = _objectiveRows[i];
            if (row.Achievement != null && row.Achievement.AchievementId == achievementId)
                return row;
        }

        return null;
    }

    private UnlockCardView FindUnlockCard(string unlockId)
    {
        if (string.IsNullOrEmpty(unlockId))
            return null;

        for (int i = 0; i < _unlockCards.Count; i++)
        {
            UnlockCardView card = _unlockCards[i];
            if (card.Item != null && card.Item.UnlockId == unlockId)
                return card;
        }

        return null;
    }

    private void ClearObjectiveRows()
    {
        _selectedObjectiveRow = null;
        for (int i = 0; i < _objectiveRows.Count; i++)
        {
            ObjectiveRowView row = _objectiveRows[i];
            if (row == null)
                continue;
            row.Unbind();
            row.gameObject.SetActive(false);
        }
        _objectiveRows.Clear();
    }

    private void ClearUnlockCards()
    {
        _selectedUnlockCard = null;
        for (int i = 0; i < _unlockCards.Count; i++)
        {
            UnlockCardView card = _unlockCards[i];
            if (card == null)
                continue;
            card.Unbind();
            card.gameObject.SetActive(false);
        }
        _unlockCards.Clear();
    }

    private static void DestroyDynamicInstance(GameObject instance)
    {
        if (instance == null)
            return;

        if (Application.isPlaying)
            Destroy(instance);
        else
            DestroyImmediate(instance);
    }

    private static int CountValidAchievements(IReadOnlyList<AchievementDefinition> achievements)
    {
        if (achievements == null)
            return 0;

        int count = 0;
        for (int i = 0; i < achievements.Count; i++)
        {
            if (achievements[i] != null)
                count++;
        }
        return count;
    }

    private static int CountCatalogItems(UnlockCatalog catalog)
    {
        int count = 0;
        for (int i = 0; i < catalog.Weapons.Count; i++)
        {
            if (catalog.Weapons[i] != null)
                count++;
        }
        for (int i = 0; i < catalog.PassiveItems.Count; i++)
        {
            if (catalog.PassiveItems[i] != null)
                count++;
        }
        for (int i = 0; i < catalog.WeaponPathUnlocks.Count; i++)
        {
            if (catalog.WeaponPathUnlocks[i] != null)
                count++;
        }
        return count;
    }

    private static UnlockCardState ResolveUnlockState(IUnlockable item, SaveManager saveManager)
    {
        if (item == null || saveManager == null)
            return UnlockCardState.Unavailable;
        if (saveManager.IsUnlocked(item))
            return UnlockCardState.Owned;

        UnlockRequirement requirement = item.Requirement;
        if (requirement == null)
            return UnlockCardState.Unavailable;
        if (requirement.RequiredAchievement != null && !saveManager.IsAchievementUnlocked(requirement.RequiredAchievement))
            return UnlockCardState.AchievementLocked;
        if (saveManager.Scrap < requirement.ScrapPrice)
            return UnlockCardState.InsufficientScrap;
        return UnlockCardState.Purchasable;
    }

    private static string GetUnlockStateLabel(UnlockCardState state)
    {
        return state switch
        {
            UnlockCardState.Owned => "OWNED",
            UnlockCardState.Purchasable => "AVAILABLE",
            UnlockCardState.InsufficientScrap => "INSUFFICIENT SCRAP",
            UnlockCardState.AchievementLocked => "ACHIEVEMENT LOCKED",
            _ => "UNAVAILABLE"
        };
    }

    private static string BuildRequirementText(UnlockRequirement requirement)
    {
        if (requirement == null)
            return "NO UNLOCK ROUTE AVAILABLE";

        StringBuilder builder = new();
        if (requirement.RequiredAchievement != null)
            builder.Append("REQUIRES: ").Append(requirement.RequiredAchievement.DisplayName);
        if (requirement.ScrapPrice > 0)
        {
            if (builder.Length > 0)
                builder.Append("\n");
            builder.Append("PRICE: ").Append(requirement.ScrapPrice).Append(" SCRAP");
        }
        return builder.Length > 0 ? builder.ToString() : "NO SCRAP COST";
    }

    private void SetPurchaseFeedback(string message)
    {
        SetText(_purchaseFeedbackText, message);
    }

    private static void SetText(TMP_Text text, string value)
    {
        if (text != null)
            text.text = value ?? string.Empty;
    }

    private void SetObjectiveIcon(Sprite icon)
    {
        if (_objectiveIconImage == null)
            return;

        _objectiveIconImage.sprite = icon;
        _objectiveIconImage.enabled = icon != null;
        _objectiveIconImage.preserveAspect = true;
        _objectiveIconImage.color = icon != null ? Color.white : new Color(1f, 1f, 1f, 0f);
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }

    private void ReportMissingAuthoredReferences()
    {
        if (_authoredReferencesReported)
            return;

        _authoredReferencesReported = true;
        StringBuilder missing = new();
        AppendMissing(missing, _screenRoot, nameof(_screenRoot));
        AppendMissing(missing, _backButton, nameof(_backButton));
        AppendMissing(missing, _scrapText, nameof(_scrapText));
        AppendMissing(missing, _objectivesTabButton, nameof(_objectivesTabButton));
        AppendMissing(missing, _unlocksTabButton, nameof(_unlocksTabButton));
        AppendMissing(missing, _objectivesTabRoot, nameof(_objectivesTabRoot));
        AppendMissing(missing, _unlocksTabRoot, nameof(_unlocksTabRoot));
        AppendMissing(missing, _objectivesScrollRect, nameof(_objectivesScrollRect));
        AppendMissing(missing, _objectivesContent, nameof(_objectivesContent));
        AppendMissing(missing, _objectiveRowPrefab, nameof(_objectiveRowPrefab));
        AppendMissing(missing, _objectivesEmptyState, nameof(_objectivesEmptyState));
        AppendMissing(missing, _objectivesDataUnavailableState, nameof(_objectivesDataUnavailableState));
        AppendMissing(missing, _objectiveDetailRoot, nameof(_objectiveDetailRoot));
        AppendMissing(missing, _unlocksScrollRect, nameof(_unlocksScrollRect));
        AppendMissing(missing, _unlocksContent, nameof(_unlocksContent));
        AppendMissing(missing, _unlockCardPrefab, nameof(_unlockCardPrefab));
        AppendMissing(missing, _unlocksEmptyState, nameof(_unlocksEmptyState));
        AppendMissing(missing, _unlocksDataUnavailableState, nameof(_unlocksDataUnavailableState));
        AppendMissing(missing, _unlockDetailRoot, nameof(_unlockDetailRoot));
        AppendMissing(missing, _purchaseButton, nameof(_purchaseButton));

        if (missing.Length > 0)
            Debug.LogError($"ObjectivesMenuUI on '{name}' is missing authored references: {missing}", this);
    }

    private static void AppendMissing(StringBuilder builder, UnityEngine.Object reference, string fieldName)
    {
        if (reference != null)
            return;
        if (builder.Length > 0)
            builder.Append(", ");
        builder.Append(fieldName);
    }
}
