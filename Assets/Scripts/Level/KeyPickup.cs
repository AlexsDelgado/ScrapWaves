using UnityEngine;

/// <summary>Collectible exit battery and its world-space objective beacon.</summary>
[RequireComponent(typeof(WorldPickup))]
[DisallowMultipleComponent]
public class KeyPickup : MonoBehaviour, IPickable
{
    [Header("Battery Beacon")]
    [SerializeField] private Shader _beaconShader;
    [SerializeField, Min(1f)] private float _beaconHeight = 24f;
    [SerializeField, Min(.05f)] private float _beaconRadius = .6f;
    [SerializeField, ColorUsage(false, true)] private Color _beaconColor = new(1.2f, .78f, .18f);
    [SerializeField, Min(0f)] private float _beaconFullDistance = GuideObjectiveBeacon.DefaultFullDistance;
    [SerializeField, Min(0f)] private float _beaconHiddenDistance = GuideObjectiveBeacon.DefaultHiddenDistance;
    private GuideObjectiveBeacon _beacon;
    private bool _collected;

    private void LateUpdate()
    {
        LevelExitObjective objective = LevelExitObjective.Instance;
        if (_collected || _beaconShader == null || objective == null ||
            objective.gameObject.scene != gameObject.scene || objective.AllKeysCollected)
        {
            _beacon?.Hide();
            return;
        }

        _beacon ??= new GuideObjectiveBeacon(gameObject.scene, _beaconShader, _beaconHeight, _beaconRadius, _beaconColor);
        _beacon.ShowAt(transform.position, PlayerMovement.PlayerTransform, _beaconFullDistance, _beaconHiddenDistance);
    }

    private void OnDisable() => _beacon?.Hide();
    private void OnDestroy() => _beacon?.Dispose();

    public void OnPickedUp()
    {
        if (_collected) return;
        _collected = true;
        _beacon?.Hide();
        if (LevelExitObjective.Instance != null)
            LevelExitObjective.Instance.RegisterKey();
        Destroy(gameObject);
    }
}
