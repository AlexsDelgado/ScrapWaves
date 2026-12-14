using UnityEngine;
using UnityEngine.EventSystems;

public sealed class MenuAdvancementNode : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    private MenuAdvancementTrack _track;
    private int _level;
    private bool _hovered, _focused;

    public void Bind(MenuAdvancementTrack track, int level)
    {
        _track = track;
        _level = level;
    }

    public void OnPointerEnter(PointerEventData data) { _hovered = true; Refresh(); }
    public void OnPointerExit(PointerEventData data) { _hovered = false; Refresh(); }
    public void OnSelect(BaseEventData data) { _focused = true; Refresh(); }
    public void OnDeselect(BaseEventData data) { _focused = false; Refresh(); }

    private void Refresh() => _track?.ShowTier(_hovered || _focused ? _level : 0);
    private void OnDisable() { _hovered = _focused = false; }
}