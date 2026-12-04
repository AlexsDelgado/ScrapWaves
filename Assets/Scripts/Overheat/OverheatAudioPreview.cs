using System.Collections;
using UnityEngine;

public sealed class OverheatAudioPreview : MonoBehaviour
{
    [SerializeField] private HeatManager _heat;

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitUntil(() => !EntranceCinematic.StartupHeld && !GameplayPause.IsUiPaused);

        _heat.AddHeat(_heat.TotalHeatCapacity);
        Debug.Log("[Overheat audio preview] Triggered at run start.");
    }
}
