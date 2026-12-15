using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class MenuAdvancementTrack : MonoBehaviour
{
    [SerializeField] private Button _rowButton;
    [SerializeField] private Button[] _nodes;
    [SerializeField] private TMP_Text[] _labels;
    [SerializeField] private GameObject[] _locks;
    [SerializeField] private GameObject _selection;
    [SerializeField] private RectTransform _currentMarker;
    [SerializeField] private TMP_Text _tooltip;
    [SerializeField] private AdvancementBalanceProfile _advancementProfile;
    [SerializeField] private Color _earned = new(.72f, .75f, .69f);
    [SerializeField] private Color _milestone = new(1f, .51f, .14f);
    [SerializeField] private Color _locked = new(.26f, .29f, .25f);

    private Action _select;
    private int _tier;
    private bool _wired;

    public void Bind(int escapes, Action select)
    {
        _select = select;
        _tier = TierForEscapes(escapes).Level;
        if (!_wired)
        {
            _wired = true;
            _rowButton.onClick.AddListener(Select);
            for (int i = 0; i < _nodes.Length; i++)
            {
                int level = i + 1;
                _nodes[i].onClick.AddListener(Select);
                var hover = _nodes[i].GetComponent<MenuAdvancementNode>();
                if (hover != null) hover.Bind(this, level);
            }
        }

        for (int i = 0; i < _nodes.Length; i++)
        {
            int level = i + 1;
            var plate = _nodes[i].targetGraphic;
            bool milestone = level is 3 or 6 or 9;
            plate.color = level <= _tier ? (milestone ? _milestone : _earned)
                : milestone ? Color.Lerp(_locked, _milestone, .42f) : _locked;
            _labels[i].text = level <= _tier ? level.ToString() : string.Empty;
            _labels[i].color = Color.black;
            if (_locks != null && i < _locks.Length) _locks[i].SetActive(level > _tier);
        }
        _currentMarker.gameObject.SetActive(_tier > 0);
        if (_tier > 0)
        {
            var node = (RectTransform)_nodes[_tier - 1].transform;
            _currentMarker.anchorMin = _currentMarker.anchorMax = node.anchorMin;
        }
    }

    public VictoryTier TierForEscapes(int escapes) => new VictoryTier(escapes, _advancementProfile);

    public void LinkNext(Button next)
    {
        for (int i = 0; i < _nodes.Length; i++)
        {
            _nodes[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = i > 0 ? _nodes[i - 1] : null,
                selectOnRight = i + 1 < _nodes.Length ? _nodes[i + 1] : null,
                selectOnDown = next
            };
        }
    }

    public void Focus()
    {
        if (EventSystem.current != null && _nodes.Length > 0 && gameObject.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(_nodes[Mathf.Max(0, _tier - 1)].gameObject);
    }

    public void SetSelected(bool selected) => _selection.SetActive(selected);

    internal void ShowTier(int level)
    {
        if (_tooltip == null) return;
        _tooltip.text = level == 0 ? string.Empty : level <= _tier ? VictoryTier.Describe(level, _advancementProfile) :
            $"Win {level - _tier} more {(level - _tier == 1 ? "run" : "runs")} to unlock!";
        _tooltip.gameObject.SetActive(level > 0);
    }

    private void Select() => _select?.Invoke();
    private void OnDisable() => ShowTier(0);

    public static string DescribeTotal(VictoryTier tier)
    {
        var summary = new StringBuilder("CURRENT MODIFIERS");
        int headerLength = summary.Length;
        var bonuses = tier.Bonuses;
        if (bonuses.HealthPercent > 0f) summary.Append($"\n+{AdvancementBalanceProfile.FormatPercent(bonuses.HealthPercent)} enemy health");
        if (bonuses.DamagePercent > 0f) summary.Append($"\n+{AdvancementBalanceProfile.FormatPercent(bonuses.DamagePercent)} enemy damage");
        if (bonuses.SpeedPercent > 0f) summary.Append($"\n+{AdvancementBalanceProfile.FormatPercent(bonuses.SpeedPercent)} enemy speed");
        if (bonuses.ScrapGainPercent > 0f) summary.Append($"\n+{AdvancementBalanceProfile.FormatPercent(bonuses.ScrapGainPercent)} Scrap gained");
        if (tier.CanRotateBenches) summary.Append("\nTinkering benches can break");
        if (tier.BossEnrages(true)) summary.Append("\nThe Stalker is harder");
        if (tier.BossEnrages(false)) summary.Append("\nThe Destroyer is harder");
        if (tier.Endless) summary.Append("\nEndless Mode unlocked");
        if (summary.Length == headerLength) summary.Append("\nNone yet.");
        return summary.ToString();
    }
}