using UnityEngine;

/// <summary>Only animates lab visuals. No pickup/gameplay/save-system dependencies.</summary>
public sealed class PickupLabMotion : MonoBehaviour
{
    public float BobHeight = .08f;
    public float BobSpeed = 1.8f;
    public float RotationSpeed = 24f;
    public Transform Aura;
    private Vector3 origin;
    private Quaternion rotation;
    private void Awake() { origin=transform.localPosition; rotation=transform.localRotation; }
    private void Update() {
        transform.localPosition=origin+Vector3.up*(Mathf.Sin(Time.time*BobSpeed)*BobHeight);
        transform.localRotation=Quaternion.AngleAxis(Time.time*RotationSpeed,Vector3.up)*rotation;
        if(Aura != null) Aura.localScale=Vector3.one*(1.5f+Mathf.Sin(Time.time*2f)*.06f);
    }
}
