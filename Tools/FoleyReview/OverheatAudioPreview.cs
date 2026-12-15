using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Unity.Collections;
using U = UnityEngine.Object;

// Only compiled by Tools/FoleyReview/run.py, never loaded by a production scene.
public sealed class OverheatAudioPreview : MonoBehaviour
{
    [SerializeField] private HeatManager _heat;
    public static float Yaw = 90f, Pitch = 9f;
    public static bool Firing;
    public static int Frame = -1;
    public static void Mark(AudioClip c) => Debug.Log("SOUND " + Frame + " " + c.name);
    const int FPS = 24;
    const int Total = 40 * FPS;
    Dictionary<string,AudioClip> bank = new();
    Dictionary<WeaponType,WeaponData> weapons = new();
    PlayerMovement player;
    PlayerHealth hp;
    WeaponManager wm;
    AudioManager am;
    GameObject target;
    ParticleSystem fire;
    void Awake()
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Time.captureFramerate = FPS;
        EntranceCinematic.PrepareRetry();
        UnityEngine.Random.InitState(450);
    }
    void Bind()
    {
        am=AudioManager.Instance;
        am.MusicVolume=0;am.SfxVolume=.72f;
        foreach (string key in File.ReadAllLines("clips.txt"))
        {
            string path = Path.Combine("audio", key + ".pcm");
            byte[] bytes=File.ReadAllBytes(path);
            float[] samples=new float[bytes.Length/2];
            for(int i=0;i<samples.Length;i++)samples[i]=BitConverter.ToInt16(bytes,i*2)/32768f;
            AudioClip c=AudioClip.Create(key,samples.Length,1,48000,false);
            c.SetData(samples,0);bank[key]=c;
        }
        am._playerHurtOverride=bank["01_vida_C"];
        am._shieldBlock=bank["02_bloqueo"];am._shieldBreak=bank["03_ultimo_escudo"];
        am._burnA=bank["04_quemadura_A"];am._burnB=bank["04_quemadura_B"];
        am._lowAmmo=bank["25_municion_baja_v2"];am._itemPickup=bank["26_pickup_v2"];
        am._overheatStartOverride=bank["overheat_100_manual_wazel"];
        am._abilityReady=bank["habilidad_lista_manual_wazel"];am._dashOverride=bank["dash_manual_wazel"];
        var routes=File.ReadAllLines("routes.txt").Select(r=>r.Split('|')).ToDictionary(a=>int.Parse(a[0]));
        foreach(var w in Resources.FindObjectsOfTypeAll<WeaponData>())
        {
            if(w.PresentationProfile==null)continue;
            weapons[w.WeaponType]=w;
            foreach(var c in w.PresentationProfile.Cues)
            {
                if(!routes.TryGetValue((int)c.Cue,out var entry))continue;
                c.OverrideBasicAudio=true;
                c.Volume=float.Parse(entry[1],CultureInfo.InvariantCulture);
                c.MinimumDistance=float.Parse(entry[2],CultureInfo.InvariantCulture);
                c.BasicAttackClip=entry.Length>3 ? bank[entry[3]] : null;
                c.LoopStartClip=entry.Length>4 ? bank[entry[4]] : null;
            }
        }
        Debug.Log("Weapons "+string.Join(",",weapons.Keys));
    }
    void Equip(WeaponType type)
    {
        wm.ClearEquippedWeapons();
        wm.AddWeapon(weapons[type]);
    }
    void RemoveTarget(){if(target!=null){EnemyRegistry.Unregister(target.transform);target.SetActive(false);Destroy(target);}target=null;}
    void Spawn(string match,float distance,float height,bool freeze)
    {
        RemoveTarget();
        var e=Resources.FindObjectsOfTypeAll<EnemyHealth>().FirstOrDefault(t=>!t.gameObject.scene.IsValid() && t.name==match);
        if(e==null){Debug.Log("Missing "+match);return;}
        var pos=player.transform.position+Quaternion.Euler(0,Yaw,0)*Vector3.forward*distance+Vector3.up*height;
        target=Instantiate(e.gameObject,pos,Quaternion.LookRotation(Vector3.left));
        target.SetActive(true);EnemyRegistry.Register(target.transform);
        target.GetComponent<EnemyHealth>().ApplyConfiguredMaxHealth(9999);
        if(freeze)
        {
            foreach(var m in target.GetComponents<MonoBehaviour>())
                if(m is EnemyBehaviorBase || m is SimpleFollow || m is EnemyFollow)m.enabled=false;
            if(target.TryGetComponent<Rigidbody>(out var rb))rb.isKinematic=true;
        }
    }
    void Step(int i)
    {
        float Pan(int a,int b,float from,float to)=>Mathf.SmoothStep(from,to,Mathf.InverseLerp(a,b,i));
        Yaw=i<114?Pan(0,53,48,90):i<197?Pan(115,143,90,112):i<274?Pan(197,225,112,63):i<360?90:i<479?Pan(364,469,77,107):i<576?90:i<679?Pan(580,677,90,129):i<788?Pan(679,711,129,90):Pan(790,965,90,32);
        Pitch=i<115?Pan(0,55,-8,5):i<197?6:i<275?16:i<361?9:i<479?4:i<576?-5:i<680?10:i<788?5:Pan(788,945,5,-12);
        Firing=(i>=62 && i<101)||(i==145)||(i==227)||(i==299||i==331)||(i>=382 && i<467);
        switch(i)
        {
            case 0: Equip(WeaponType.AutomaticCannon); break;
            case 52: Spawn("Slime (variant)",7,.08f,true);break;
            case 61: wm.GetCurrentManualWeapon().CurrentAmmo=WeaponMath.GetMaxManualAmmo(wm.GetCurrentManualWeapon(),player.GetComponent<PlayerStats>())*.10f+7;break;
            case 115: RemoveTarget();Equip(WeaponType.RocketLauncher);break;
            case 142: Spawn("Slime (variant)",7,.08f,true);break;
            case 197: RemoveTarget(); Equip(WeaponType.Mortar);Pitch=18;break;
            case 275: Equip(WeaponType.RotatingBlade);Pitch=6;Spawn("Slime (variant)",1.9f,.08f,true);break;
            case 361: RemoveTarget(); Equip(WeaponType.Flamethrower);Pitch=11;break;
            case 372: Spawn("Slime (variant)",3.5f,.08f,true);break;
            case 479: Pitch=-7;hp.SetShieldConfig(2,60);hp.RefillShields();Spawn("Drone",7,3,false);break;
            case 576: RemoveTarget();if(hp.ShieldCharges==2)hp.TakeDamage(8); break;
            case 619: hp.TakeDamage(8); break;
            case 663: hp.TakeDamage(12);break;
            case 703: player.ApplyWeaponDash(Vector3.right,16,.21f);break;
            case 729: am.PlayItemPickup();break;
            case 757: am.PlayAbilityReady();break;
            case 789: _heat.AddHeat(_heat.TotalHeatCapacity);break;
            case 886: hp.SetShieldConfig(0,30);hp.TakeUpperLevelOverheatDamage(5);if(fire!=null)fire.Play();break;
            case 934: hp.TakeUpperLevelOverheatDamage(5);if(fire!=null)fire.Play();break;
        }
    }

    IEnumerator Start()
    {
        foreach(var s in FindObjectsByType<OrbitalSpawner>(FindObjectsSortMode.None))s.enabled=false;
        var cam=Camera.main;
        var rt=new RenderTexture(1280,720,24);
        var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);
        cam.targetTexture=rt;
        yield return null;
        Bind();
        foreach(var guide in FindObjectsByType<GuideArrowController>(FindObjectsSortMode.None))guide.enabled=false;
        foreach(var arrow in FindObjectsByType<GuideArrow>(FindObjectsSortMode.None))arrow.gameObject.SetActive(false);
        player=FindAnyObjectByType<PlayerMovement>();
        hp=player.GetComponent<PlayerHealth>();wm=player.GetComponent<WeaponManager>();
        for(int i=0;i<12;i++)yield return null;
        var upper=player.GetComponent<PlayerUpperLevelOverheat>();
        if(upper!=null){
            var fx=(ParticleSystem)typeof(PlayerUpperLevelOverheat).GetField("_fireBurst",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(upper);
            if(fx!=null){fire=Instantiate(fx,fx.transform.parent);fire.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}
        }
        bool capture=AudioRenderer.Start();
        Debug.Log("AUDIO "+capture+" "+AudioSettings.speakerMode+" "+AudioSettings.outputSampleRate);
        int stride=File.Exists("pilot")?24:1;
        using(var file=File.Create("mix.f32"))
        {
            for(int i=0;i<Total;i++)
            {
                Frame=i;
                Step(i);
                yield return null;
                yield return new WaitForEndOfFrame();
                if(i%stride==0)
                {
                    float normal=cam.fieldOfView;
                    cam.fieldOfView=normal*(i<45?1.0f:i<270?.86f:i<360?.78f:i<480?.81f:i<576?.73f:i<682?.76f:.89f);
                    cam.Render();
                    cam.fieldOfView=normal;
                    RenderTexture.active=rt;
                    tex.ReadPixels(new Rect(0,0,1280,720),0,0,false);
                    RenderTexture.active=null;
                    File.WriteAllBytes($"frames/{i:D4}.jpg",tex.EncodeToJPG(93));
                }
                int n=AudioRenderer.GetSampleCountForCaptureFrame()*2;
                if(n>0)
                {
                    using var samples=new NativeArray<float>(n,Allocator.Temp);
                    AudioRenderer.Render(samples);
                    var a=samples.ToArray();var bytes=new byte[a.Length*4];
                    Buffer.BlockCopy(a,0,bytes,0,bytes.Length);file.Write(bytes,0,bytes.Length);
                }
                if(i%48==0)Debug.Log("FRAME "+i+" player "+player.transform.position+" health "+hp.CurrentHealth+" paused "+GameplayPause.IsUiPaused+" "+(target!=null?target.transform.position.ToString():""));
            }
        }
        AudioRenderer.Stop();
        Debug.Log("FINISHED "+Total);
        Application.Quit();
    }
}
