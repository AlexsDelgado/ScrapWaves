using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Inspectable camera presets; no production cameras or input maps are changed.</summary>
public sealed class PickupLabNavigation : MonoBehaviour
{
    public Camera PreviewCamera;
    public Transform[] Viewpoints;
    public GameObject[] Clutter;
    public bool ShowClutter;
    public int ViewIndex;
    private void Start() { Apply(); }
    private void Update() {
        var k=Keyboard.current; if(k==null) return;
        if(k.rightArrowKey.wasPressedThisFrame) {ViewIndex=(ViewIndex+1)%Viewpoints.Length;Apply();}
        if(k.leftArrowKey.wasPressedThisFrame) {ViewIndex=(ViewIndex+Viewpoints.Length-1)%Viewpoints.Length;Apply();}
        if(k.cKey.wasPressedThisFrame) {ShowClutter=!ShowClutter;Apply();}
    }
    [ContextMenu("Apply selected viewpoint")]
    public void Apply() {
        if(PreviewCamera!=null && Viewpoints!=null && Viewpoints.Length>0) {
            var t=Viewpoints[Mathf.Clamp(ViewIndex,0,Viewpoints.Length-1)];
            PreviewCamera.transform.SetPositionAndRotation(t.position,t.rotation);
        }
        if(Clutter!=null) foreach(var c in Clutter) if(c!=null) c.SetActive(ShowClutter);
    }
}
