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

    public void Bind(int owned, int maximum, bool locked = false)
    {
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
            _markers[i].color = level <= owned ? _owned : !locked && level == owned + 1 ? _next : _locked;
            _levels[i].text = level.ToString();
            _levels[i].color = !locked && level == owned + 1 ? Color.black : Color.white;
        }
    }
}
