using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Displays the purchased and available levels on one authored shop row.</summary>
public sealed class UpgradeTrackView : MonoBehaviour
{
    [SerializeField] private TMP_Text[] _levels;
    [SerializeField] private Image[] _markers;
    [SerializeField] private Color _owned = new(0.30f, 0.39f, 0.22f);
    [SerializeField] private Color _next = new(0.54f, 0.68f, 0.36f);
    [SerializeField] private Color _locked = new(0.16f, 0.19f, 0.17f);

    private TMP_Text _noUpgradesLabel;

    public void Bind(int owned, int maximum, bool locked = false)
    {
        bool showNoUpgrades = !locked && maximum == 0;
        if (showNoUpgrades && _noUpgradesLabel == null)
            CreateNoUpgradesLabel();
        if (_noUpgradesLabel != null)
            _noUpgradesLabel.gameObject.SetActive(showNoUpgrades);

        if (locked) maximum = 0;
        Transform line = transform.Find("LevelLine");
        if (line != null) line.gameObject.SetActive(maximum > 0);
        for (int i = 0; i < _markers.Length; i++)
        {
            int level = i + 1;
            _markers[i].gameObject.SetActive(level <= maximum);
            if (level > maximum) continue;
            var rect = _markers[i].rectTransform;
            float markerWidth = rect.anchorMax.x - rect.anchorMin.x;
            float left = .08f + (maximum > 1 ? .82f * i / (maximum - 1) : 0f);
            rect.anchorMin = new Vector2(left, rect.anchorMin.y);
            rect.anchorMax = new Vector2(left + markerWidth, rect.anchorMax.y);
            _markers[i].color = level <= owned ? _owned : level == owned + 1 ? _next : _locked;
            _levels[i].text = level.ToString();
            _levels[i].color = level == owned + 1 ? Color.black : Color.white;
        }
    }

    private void CreateNoUpgradesLabel()
    {
        var label = new GameObject("No Upgrades", typeof(RectTransform));
        label.layer = gameObject.layer;
        label.transform.SetParent(transform, false);
        _noUpgradesLabel = label.AddComponent<TextMeshProUGUI>();
        var rect = _noUpgradesLabel.rectTransform;
        rect.anchorMin = new Vector2(.08f, .15f);
        rect.anchorMax = new Vector2(.96f, .55f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        _noUpgradesLabel.font = _levels[0].font;
        _noUpgradesLabel.fontSize = 20f;
        _noUpgradesLabel.alignment = TextAlignmentOptions.Center;
        _noUpgradesLabel.color = new Color(.78f, .78f, .78f);
        _noUpgradesLabel.raycastTarget = false;
        _noUpgradesLabel.text = "Nothing to upgrade";
    }
}
