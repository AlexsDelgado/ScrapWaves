using UnityEngine;

[DisallowMultipleComponent]
public sealed class DebugAdvancementTool : MonoBehaviour
{
#if UNITY_EDITOR
    [SerializeField, Range(0, VictoryTier.Max)] private int _advancement;

    public void Apply(SaveManager save) => save.DevSetAdvancement(_advancement);
    public void Clear(SaveManager save) => save.DevSetAdvancement(null);
#endif
}
