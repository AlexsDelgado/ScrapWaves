using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Passive hover target. Does not handle clicks or add a selectable.</summary>
[DisallowMultipleComponent]
public sealed class CraftingMaterialHoverTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
{
    private CraftingMaterialTooltip _tooltip;
    private int _required = int.MinValue;

    internal MaterialType Material { get; private set; }

    internal void Configure(CraftingMaterialTooltip tooltip, MaterialType material)
    {
        _tooltip = tooltip;
        Material = material;
    }

    internal void SetRequired(int required)
    {
        if (required == _required) return;
        _tooltip?.Leave(this);
        _required = required;
    }

    public void OnPointerEnter(PointerEventData eventData) => _tooltip?.Enter(this, eventData);
    public void OnPointerMove(PointerEventData eventData) => _tooltip?.Move(this, eventData);
    public void OnPointerExit(PointerEventData eventData) => _tooltip?.Leave(this);
    private void OnDisable() => _tooltip?.Leave(this);
}

