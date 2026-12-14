using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer))]
public sealed class TerrainLightmapBinding : MonoBehaviour
{
    [SerializeField] private Terrain _terrain;

    private void OnEnable() => Apply();
    private void Start() => Apply();

    private void Apply()
    {
        if (_terrain == null)
            return;

        int index = _terrain.lightmapIndex;
        if (index < 0 || index >= LightmapSettings.lightmaps.Length)
            return;

        MeshRenderer surface = GetComponent<MeshRenderer>();
        surface.lightmapIndex = index;
        surface.lightmapScaleOffset = _terrain.lightmapScaleOffset;
    }
}
