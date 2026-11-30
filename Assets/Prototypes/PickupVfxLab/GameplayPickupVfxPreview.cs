#if UNITY_EDITOR
using UnityEngine;

// Marker for the editor-only Inspector. Never serialized into a production scene.
[AddComponentMenu("")]
public sealed class GameplayPickupVfxPreview : MonoBehaviour { }
#endif
