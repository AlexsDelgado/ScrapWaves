using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum UnlockCardState
{
    Owned,
    Purchasable,
    InsufficientScrap,
    AchievementLocked,
    Unavailable
}

/// <summary>Presentation and focus behavior for one authored unlock-card prefab.</summary>
[DisallowMultipleComponent]
public sealed class UnlockCardView : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private Button _button;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private TextMeshProUGUI _typeText;
    [SerializeField] private TextMeshProUGUI _priceText;
    [SerializeField] private TextMeshProUGUI _requirementText;
    [SerializeField] private TextMeshProUGUI _statusText;
    [SerializeField] private GameObject _ownedState;
    [SerializeField] private GameObject _lockedState;
    [SerializeField] private GameObject _purchasableState;
    [SerializeField] private GameObject _selectedState;

    private const string AchievementLink = "achievement";
    private Action<UnlockCardView> _selected;
    private Action<string> _openAchievement;
    private string _achievementId;

    public IUnlockable Item { get; private set; }
    public object CustomPayload { get; private set; }
    public string DisplayName { get; private set; }
    public string ItemType { get; private set; }
    public UnlockCardState State { get; private set; }
    public Button Button => _button;

    public void Bind(
        IUnlockable item,
        string displayName,
        string itemType,
        UnlockCardState state,
        Action<UnlockCardView> selected)
    {
        UnlockRequirement requirement = item?.Requirement;
        BindInternal(
            item,
            payload: null,
            displayName,
            itemType,
            state,
            state == UnlockCardState.Owned ? "OWNED" :
                requirement != null && requirement.ScrapPrice > 0 ? $"{requirement.ScrapPrice} SCRAP" : "NO SCRAP COST",
            state != UnlockCardState.Owned && requirement?.RequiredAchievement != null
                ? $"REQUIRES: {requirement.RequiredAchievement.DisplayName}"
                : string.Empty,
            GetStateLabel(state),
            selected);
    }

    public void BindCustom(
        object payload,
        string displayName,
        string itemType,
        string priceText,
        string requirementText,
        string statusText,
        UnlockCardState state,
        Action<UnlockCardView> selected)
    {
        BindInternal(
            item: null,
            payload,
            displayName,
            itemType,
            state,
            priceText,
            requirementText,
            statusText,
            selected);
    }

    private void BindInternal(
        IUnlockable item,
        object payload,
        string displayName,
        string itemType,
        UnlockCardState state,
        string priceText,
        string requirementText,
        string statusText,
        Action<UnlockCardView> selected)
    {
        Unbind();
        Item = item;
        CustomPayload = payload;
        DisplayName = string.IsNullOrEmpty(displayName) ? item?.UnlockId ?? string.Empty : displayName;
        ItemType = itemType ?? string.Empty;
        State = state;
        _selected = selected;

        if (_button != null)
        {
            _button.interactable = item != null || payload != null;
            _button.onClick.AddListener(HandleActivated);
        }

        SetText(_nameText, DisplayName);
        SetText(_typeText, ItemType);
        SetText(_priceText, priceText);
        SetText(_requirementText, requirementText);
        SetText(_statusText, statusText);

        SetActive(_ownedState, state == UnlockCardState.Owned);
        SetActive(_lockedState, state is UnlockCardState.AchievementLocked or UnlockCardState.InsufficientScrap or UnlockCardState.Unavailable);
        SetActive(_purchasableState, state == UnlockCardState.Purchasable);
        SetSelected(false);
    }

    public void SetShopLock(bool locked, AchievementDefinition achievement, Action<string> openAchievement)
    {
        _achievementId = locked ? achievement?.AchievementId : null;
        _openAchievement = string.IsNullOrEmpty(_achievementId) ? null : openAchievement;
        if (_requirementText != null)
        {
            string prompt = string.Empty;
            if (locked)
            {
                prompt = achievement == null
                    ? "Unlock requirement unavailable."
                    : $"Complete \"<link={AchievementLink}><b><u>{achievement.DisplayName}</u></b></link>\" to unlock.";
            }
            _requirementText.text = prompt;
            _requirementText.raycastTarget = _openAchievement != null;
            _requirementText.gameObject.SetActive(locked);
        }

        if (locked && _button != null)
            _button.interactable = false;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_openAchievement == null || _requirementText == null ||
            !_requirementText.isActiveAndEnabled || eventData.button != PointerEventData.InputButton.Left)
            return;

        int index = TMP_TextUtilities.FindIntersectingLink(
            _requirementText, eventData.position, eventData.pressEventCamera);
        if (index >= 0 && _requirementText.textInfo.linkInfo[index].GetLinkID() == AchievementLink)
            _openAchievement.Invoke(_achievementId);
    }

    public void Unbind()
    {
        if (_button != null)
            _button.onClick.RemoveListener(HandleActivated);
        _selected = null;
        if (_openAchievement != null && _requirementText != null)
            _requirementText.raycastTarget = false;
        _openAchievement = null;
        _achievementId = null;
        CustomPayload = null;
    }

    public void SetSelected(bool selected)
    {
        SetActive(_selectedState, selected);
    }

    public void Focus()
    {
        if (_button != null && _button.IsInteractable() && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(_button.gameObject);
    }

    private void HandleActivated()
    {
        if ((_button == null || _button.IsInteractable()) && (Item != null || CustomPayload != null))
            _selected?.Invoke(this);
    }

    private static string GetStateLabel(UnlockCardState state)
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

    private static void SetText(TMP_Text target, string value)
    {
        if (target != null)
            target.text = value ?? string.Empty;
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }
}
