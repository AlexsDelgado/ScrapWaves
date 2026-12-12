using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class ExitDoorDiscoveryTrigger : MonoBehaviour
{
    [SerializeField] private ExitDoor _door;

    private void OnTriggerEnter(Collider other)
    {
        if (_door == null || !_door.isActiveAndEnabled || other.isTrigger ||
            other.attachedRigidbody == null || GameplayPause.IsUiPaused ||
            (GameManager.Instance != null && !GameManager.Instance.IsPlaying))
            return;

        Transform player = other.attachedRigidbody.transform;
        if (player == PlayerMovement.PlayerTransform && player.TryGetComponent(out PlayerHealth health) && health.IsAlive)
            _door.Discover();
    }
}