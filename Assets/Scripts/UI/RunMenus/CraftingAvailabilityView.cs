using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Separate authored overlay: never changes weapon selection or creates UI.</summary>
public sealed class CraftingAvailabilityView : MonoBehaviour
{
    public Image Glow;
    public TMP_Text Marker;
    public bool MarkerOnly;
    public Color MarkerColor = new(0.35f, 0.9f, 0.48f, 1f);
    public Color GlowColor = new(0.35f, 0.9f, 0.48f, 0.045f);
    public Image[] OutlineEdges;
    public Color OutlineColor = new(0.35f, 0.9f, 0.48f, 1f);
    [Min(0f)] public float PulseSpeed = 4.2f;
    [Range(0f, 1f)] public float PulseDepth = 0.9f;
    private bool _available;
    private CraftingSelectionTriangle _selectionPointer;
    private bool HasSelectionPointer => _selectionPointer != null && _selectionPointer.gameObject.activeSelf;

    private void Update()
    {
        if (_available || HasSelectionPointer) RefreshPulse(Time.unscaledTime);
    }

    internal void BindSelectionPointer(CraftingSelectionTriangle pointer)
    {
        _selectionPointer = pointer;
        if (HasSelectionPointer) RefreshPulse(Time.unscaledTime);
    }
    // Explicit timestamp also lets the editor preview sample the actual pulse deterministically.
    public void RefreshPulse(float unscaledTime)
    {
        if (MarkerOnly)
        {
            var preferences = PresentationAccessibilityRuntime.Current;
            var settings = UserSettingsService.Instance;
            bool reduced = preferences.ReducedMotion || preferences.ReducedFlash ||
                (settings != null && (settings.ReducedMotion || !settings.ScreenFlash));
            float pulse = reduced ? 0.75f : 0.5f - 0.5f * Mathf.Sin(unscaledTime * PulseSpeed);
            Color bright = Color.Lerp(MarkerColor, new Color(0.78f, 1f, 0.65f), pulse * 0.65f);
            bright.a = Mathf.Lerp(0.5f, 1f, pulse) * MarkerColor.a;
            Marker.color = bright;
            Vector3 scale = Vector3.one * (reduced ? 1f : Mathf.Lerp(0.94f, 1.13f, pulse));
            Marker.rectTransform.localScale = scale;
            if (HasSelectionPointer)
            {
                _selectionPointer.color = bright;
                _selectionPointer.rectTransform.localScale = scale;
            }
            return;
        }

        float opacity = 1f - PulseDepth * (0.5f + 0.5f * Mathf.Sin(unscaledTime * PulseSpeed));
        Color color = GlowColor;
        color.a *= opacity;
        Glow.color = color;
        Color outline = OutlineColor;
        outline.a *= opacity;
        if (OutlineEdges != null)
            foreach (Image edge in OutlineEdges)
                if (edge != null) edge.color = outline;
    }
    public void Bind(CraftingActionKind? action)
    {
        bool available = _available = action.HasValue;
        if (Glow != null) Glow.gameObject.SetActive(available && !MarkerOnly);
        Marker.gameObject.SetActive(available);
        if (!available) return;
        Marker.text = MarkerOnly ? "!" : (action == CraftingActionKind.TinkerNewWeapon ? "+" : "↑");
        RefreshPulse(Time.unscaledTime);
    }
}
