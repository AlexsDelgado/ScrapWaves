using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

public static class PickupVfxLabBuilder
{
    const string Root="Assets/Prototypes/PickupVfxLab";
    static readonly string[] Names={"00  BASELINE","01  FRESNEL","02  CEL SHADE","03  GLOW","04  AURA","05  FRESNEL + GLOW","06  FRESNEL + AURA","07  CEL + FRESNEL + AURA"};
    static readonly string[] Notes={"Original materials / no added cue","Bright silhouette / preserves texture","Three light bands / harder form","Emissive surface / bloom","Ground ring / powerup emphasis","Stronger silhouette + body","Light rim + location cue","Graphic shading + both cues"};
    static readonly string[] Models={"Gear","MetalSheet","powerups/PowerUp_FullHeal","powerups/PowerUp_Nuke"};
    static readonly string[] Labels={"GEAR","METAL SHEET","FULL HEAL","NUKE"};
    static readonly Color[] Accents={new Color(.24f,.7f,1),new Color(.24f,.7f,1),new Color(.18f,1,.52f),new Color(1,.42f,.12f)};
    static List<Transform> views;
    static List<GameObject> clutter;
    static Material floor;
    static Camera camera;

    [MenuItem("ScrapWaves/Prototypes/Pickup VFX/Create comparison scene")]
    public static void Create()
    {
        if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory(Root+"/Materials");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        RenderSettings.ambientMode=AmbientMode.Flat;
        RenderSettings.ambientLight=new Color(.34f,.39f,.46f);
        RenderSettings.fog=false;
        var sun=new GameObject("Lab key light").AddComponent<Light>(); sun.type=LightType.Directional;
        sun.intensity=1.3f; sun.transform.rotation=Quaternion.Euler(45,-30,0); sun.shadows=LightShadows.Soft;
        floor=Save(new Material(Shader.Find("Universal Render Pipeline/Lit")),"LabFloor");
        floor.color=new Color(.1f,.13f,.16f); floor.SetFloat("_Smoothness",.18f);
        camera=new GameObject("Preview Camera - 40 degree showcase perspective").AddComponent<Camera>();
        camera.tag="MainCamera"; camera.fieldOfView=40; camera.nearClipPlane=.05f; camera.farClipPlane=80;
        camera.backgroundColor=new Color(.035f,.045f,.065f); camera.clearFlags=CameraClearFlags.SolidColor;
        camera.allowHDR=true;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;
        var volume=new GameObject("Local prototype bloom").AddComponent<Volume>();
        volume.isGlobal=true;
        var profile=ScriptableObject.CreateInstance<VolumeProfile>();
        var bloom=profile.Add<Bloom>(true); bloom.intensity.Override(.55f); bloom.threshold.Override(1.1f);
        var tone=profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
        var oldProfile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(Root+"/Materials/LabVolume.asset"); if(oldProfile!=null) {Object.DestroyImmediate(profile);profile=oldProfile;} else AssetDatabase.CreateAsset(profile,Root+"/Materials/LabVolume.asset");
        volume.sharedProfile=profile;
        views=new List<Transform>(); clutter=new List<GameObject>();
        for(int i=0;i<Names.Length;i++) Station(i);
        var nav=new GameObject("LAB CONTROLS - arrows change view, C toggles clutter").AddComponent<PickupLabNavigation>();
        nav.PreviewCamera=camera; nav.Viewpoints=views.ToArray(); nav.Clutter=clutter.ToArray(); nav.ViewIndex=6; nav.Apply();
        EditorSceneManager.SaveScene(scene,Root+"/PickupVfxLab.unity");
        AssetDatabase.SaveAssets();
        Validate();
        Debug.Log("Pickup VFX lab created. Production assets and build scene list unchanged.");
    }
    static void Station(int index)
    {
        Vector3 offset=Vector3.right*(index*16);
        var root=new GameObject(Names[index]); root.transform.position=offset;
        var ground=GameObject.CreatePrimitive(PrimitiveType.Cube); ground.name="Neutral dark floor";ground.transform.SetParent(root.transform);
        ground.transform.localPosition=new Vector3(0,-.15f,0);ground.transform.localScale=new Vector3(12,.3f,11);ground.GetComponent<Renderer>().sharedMaterial=floor;
        var view=new GameObject(Names[index]+" viewpoint").transform;view.SetParent(root.transform);
        view.localPosition=new Vector3(0,3.3f,-7.5f);view.LookAt(offset+new Vector3(0,.85f,0));views.Add(view);
        camera.transform.SetPositionAndRotation(view.position,view.rotation);
        Text(root.transform,Names[index],new Vector3(0,2.7f,.3f),.085f,Color.white);
        Text(root.transform,Notes[index],new Vector3(0,2.13f,.3f),.04f,new Color(.62f,.77f,.87f));
        Text(root.transform,"ARROWS: compare   |   C: clutter   |   Visuals only - no collection",new Vector3(0,.08f,-2.6f),.025f,new Color(.55f,.65f,.73f));
        bool rim=index==1||index>=5;
        bool cel=index==2||index==7;
        bool glow=index==3||index==5;
        bool aura=index==4||index==6||index==7;
        for(int j=0;j<Models.Length;j++)
        {
            float x=(j-1.5f)*1.95f;
            var pivot=new GameObject(Labels[j]+" display").transform;pivot.SetParent(root.transform);pivot.localPosition=new Vector3(x,0,0);
            var model=Visual(Models[j],pivot);
            // Keep authored prefab size and rotation; only lift it above the sample floor.
            var rs=model.GetComponentsInChildren<Renderer>();Bounds b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
            model.transform.position+=new Vector3(pivot.position.x-b.center.x,.35f-b.min.y,pivot.position.z-b.center.z);
            var motion=model.AddComponent<PickupLabMotion>();
            motion.RotationSpeed=0; // Side-by-side comparison starts in the authored pose.
            if(index!=0 && index!=4) {
                foreach(var r in rs) {
                    var mats=r.sharedMaterials;
                    for(int k=0;k<mats.Length;k++) {
                        var old=mats[k];var m=new Material(Shader.Find("DumpsterFire/Prototype/PickupReadability"));
                        if(old!=null) {
                            string tex=old.HasProperty("_BaseMap")?"_BaseMap":old.HasProperty("_MainTex")?"_MainTex":null;
                            if(tex!=null){m.SetTexture("_BaseMap",old.GetTexture(tex));m.SetTextureScale("_BaseMap",old.GetTextureScale(tex));m.SetTextureOffset("_BaseMap",old.GetTextureOffset(tex));}
                            string col=old.HasProperty("_BaseColor")?"_BaseColor":old.HasProperty("_Color")?"_Color":null;
                            if(col!=null)m.SetColor("_BaseColor",old.GetColor(col));
                        }
                        m.SetColor("_Accent",Accents[j]);m.SetFloat("_Rim",rim?1.5f:0);m.SetFloat("_Cel",cel?1:0);m.SetFloat("_Glow",glow?.9f:0);
                        mats[k]=Save(m,$"V{index}_{j}_{r.name}_{k}");
                    }
                    r.sharedMaterials=mats;
                }
            }
            if(aura) {
                var a=GameObject.CreatePrimitive(PrimitiveType.Quad);a.name="Aura - local material, no hitbox";Object.DestroyImmediate(a.GetComponent<Collider>());
                a.transform.SetParent(pivot);a.transform.localPosition=new Vector3(0,.018f,0);a.transform.localRotation=Quaternion.Euler(90,0,0);a.transform.localScale=Vector3.one*1.5f;
                var mat=new Material(Shader.Find("DumpsterFire/Prototype/PickupAura"));mat.SetColor("_Color",Accents[j]);mat.SetFloat("_Intensity",j<2?.55f:1.2f);a.GetComponent<Renderer>().sharedMaterial=Save(mat,$"V{index}_Aura{j}");
                motion.Aura=a.transform;
            }
            Text(root.transform,Labels[j],new Vector3(x,.13f,-1.35f),.035f,Accents[j]);
            Text(root.transform,j<2?"CRAFTING MATERIAL":"POWERUP",new Vector3(x,.04f,-1.65f),.022f,new Color(.65f,.7f,.73f));
        }
        var junk=new GameObject("Toggleable clutter - visual clones only");junk.transform.SetParent(root.transform);junk.transform.localPosition=Vector3.zero;
        for(int k=0;k<10;k++) {
            var v=Visual(k%2==0?"Tube":"Wires",junk.transform);
            v.transform.localPosition=new Vector3((k%5-2)*1.65f, .1f, 1.2f+(k/5)*.8f);v.transform.Rotate(Vector3.up,k*37,Space.World);
        }
        clutter.Add(junk);junk.SetActive(false);
    }
    static GameObject Visual(string name,Transform parent)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Pickups/"+name+".prefab");
        if(prefab==null) throw new Exception("Missing real art prefab: "+name);
        var model=Object.Instantiate(prefab,parent);model.name=name.Split('/').Last()+" - visual copy";
        foreach(var script in model.GetComponentsInChildren<MonoBehaviour>(true).OrderBy(s=>s is WorldPickup?1:0))Object.DestroyImmediate(script);
        foreach(var col in model.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(col);
        foreach(var body in model.GetComponentsInChildren<Rigidbody>(true))Object.DestroyImmediate(body);
        return model;
    }
    static Material Save(Material m,string name)
    {
        foreach(char c in Path.GetInvalidFileNameChars())name=name.Replace(c,'_');
        var p=Root+"/Materials/"+name+".mat"; var existing=AssetDatabase.LoadAssetAtPath<Material>(p);
        if(existing!=null){EditorUtility.CopySerialized(m,existing);Object.DestroyImmediate(m);return existing;}
        AssetDatabase.CreateAsset(m,p);return m;
    }
    static void Text(Transform parent,string text,Vector3 pos,float size,Color color)
    {
        var t=new GameObject(text).AddComponent<TextMesh>();t.transform.SetParent(parent);t.transform.localPosition=pos;
        t.transform.rotation=camera.transform.rotation;t.text=text;t.fontSize=64;t.characterSize=size;t.anchor=TextAnchor.MiddleCenter;t.color=color;
    }
    [MenuItem("ScrapWaves/Prototypes/Pickup VFX/Validate scene")]
    public static void Validate()
    {
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(scene.path!=Root+"/PickupVfxLab.unity")throw new Exception("Open the lab scene first.");
        int renderers=0;
        foreach(var go in scene.GetRootGameObjects()) {
            foreach(var m in go.GetComponentsInChildren<MonoBehaviour>(true))
                if(m!=null && !(m is PickupLabMotion) && !(m is PickupLabNavigation) && !(m is Volume) && !(m is UniversalAdditionalCameraData) && !(m is UniversalAdditionalLightData))
                    throw new Exception("Unexpected gameplay behaviour: "+m.GetType().Name);
            foreach(var r in go.GetComponentsInChildren<Renderer>(true))foreach(var mat in r.sharedMaterials) {
                if(mat==null||mat.shader==null||ShaderUtil.ShaderHasError(mat.shader))throw new Exception("Invalid material on "+r.name);
                renderers++;
            }
        }
        if(EditorBuildSettings.scenes.Any(s=>s.path==scene.path))throw new Exception("Lab must not be in production build list.");
        var nav=Object.FindAnyObjectByType<PickupLabNavigation>();
        if(nav==null || nav.Viewpoints.Length!=8 || nav.Clutter.Length!=8)throw new Exception("Expected eight complete comparison stations.");
        if(Object.FindObjectsByType<PickupLabMotion>(FindObjectsSortMode.None).Length!=32)throw new Exception("Expected four samples per station.");
        int originalView=nav.ViewIndex;bool originalClutter=nav.ShowClutter;
        for(int pass=0;pass<2;pass++)for(int i=0;i<8;i++) {
            nav.ViewIndex=i;nav.ShowClutter=pass==1;nav.Apply();
            if(Vector3.Distance(nav.PreviewCamera.transform.position,nav.Viewpoints[i].position)>.001f)throw new Exception("Camera preset failed.");
            foreach(var c in nav.Clutter)if(c.activeSelf!=nav.ShowClutter)throw new Exception("Clutter toggle failed.");
        }
        nav.ViewIndex=originalView;nav.ShowClutter=originalClutter;nav.Apply();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/PickupVfxLabValidation.txt",$"PASS: 8 variants, 4 real asset types; {renderers} material slots validated; no gameplay behaviours; not in build list; repeated camera and clutter selection passed.");
    }
    public static void ValidateSaved() { EditorSceneManager.OpenScene(Root+"/PickupVfxLab.unity"); Validate(); }
    public static void CreateAndCapture()
    {
        Create(); Capture();
    }
    [MenuItem("ScrapWaves/Prototypes/Pickup VFX/Capture comparison sheets")]
    public static void Capture()
    {
        var nav=Object.FindAnyObjectByType<PickupLabNavigation>();
        if(nav==null)throw new Exception("Open lab before capture.");
        Directory.CreateDirectory("Logs/PickupVfxPreview"); ShaderUtil.allowAsyncCompilation=false;
        for(int mode=0;mode<3;mode++) {
            var sheet=new Texture2D(800,4000,TextureFormat.RGB24,false);
            for(int i=0;i<8;i++) {
                nav.ViewIndex=i;nav.ShowClutter=mode!=0;nav.Apply(); nav.PreviewCamera.fieldOfView=mode==2?90:40; if(mode==2) { nav.PreviewCamera.transform.position=new Vector3(i*16+.6f,1.5f,-3.5f);nav.PreviewCamera.transform.LookAt(new Vector3(i*16,.6f,0)); }
                var rt=new RenderTexture(800,500,24,RenderTextureFormat.ARGB32);
                nav.PreviewCamera.targetTexture=rt;nav.PreviewCamera.aspect=1.6f;
                nav.PreviewCamera.Render(); nav.PreviewCamera.Render();
                RenderTexture.active=rt;var frame=new Texture2D(800,500,TextureFormat.RGB24,false);frame.ReadPixels(new Rect(0,0,800,500),0,0);frame.Apply();
                sheet.SetPixels(0,(7-i)*500,800,500,frame.GetPixels());
                File.WriteAllBytes($"Logs/PickupVfxPreview/{(mode==0?"clean":mode==1?"clutter":"gameplay90")}_{i}.png",frame.EncodeToPNG());
                nav.PreviewCamera.targetTexture=null;RenderTexture.active=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(frame);
            }
            sheet.Apply();File.WriteAllBytes($"Logs/PickupVfxPreview/{(mode==0?"clean":mode==1?"clutter":"gameplay90")}_comparison.png",sheet.EncodeToPNG());Object.DestroyImmediate(sheet);
        }
        nav.ViewIndex=6;nav.ShowClutter=false;nav.PreviewCamera.fieldOfView=40;nav.Apply();
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log("Pickup VFX screenshots exported.");
    }
}






