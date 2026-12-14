using UnityEngine;

[DisallowMultipleComponent]
public sealed class CraftingSignLighting : MonoBehaviour
{
    [SerializeField] private CraftingStation _station;
    [SerializeField] private MeshRenderer _marquee;
    [SerializeField] private Material _lightsMaterial;
    [SerializeField] private Light _warmSpill;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private MaterialPropertyBlock _properties;
    private int _lightsSlot = -1;
    private bool _spillAuthoredEnabled;

    private void Awake()
    {
        if (_marquee != null && _lightsMaterial != null && _lightsMaterial.HasProperty(IntensityId))
        {
            _lightsSlot = System.Array.IndexOf(_marquee.sharedMaterials, _lightsMaterial);
            if (_lightsSlot >= 0)
                _properties = new MaterialPropertyBlock();
        }

        _spillAuthoredEnabled = _warmSpill != null && _warmSpill.enabled;
    }

    private void OnEnable()
    {
        if (_station != null)
            _station.AvailabilityChanged += Sync;
        Sync(_station);
    }

    private void OnDisable()
    {
        if (_station != null)
            _station.AvailabilityChanged -= Sync;
        SetLit(false);
    }

    private void Sync(CraftingStation station) => SetLit(station != null && station.IsAvailable);

    private void SetLit(bool lit)
    {
        if (_marquee != null && _properties != null)
        {
            _marquee.GetPropertyBlock(_properties, _lightsSlot);
            _properties.SetFloat(IntensityId, lit ? _lightsMaterial.GetFloat(IntensityId) : 0f);
            _marquee.SetPropertyBlock(_properties, _lightsSlot);
        }

        if (_warmSpill != null)
            _warmSpill.enabled = lit && _spillAuthoredEnabled;
    }
}
