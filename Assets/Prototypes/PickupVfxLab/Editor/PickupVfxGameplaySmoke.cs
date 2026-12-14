using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[InitializeOnLoad]
internal static class PickupVfxGameplaySmoke
{
    private const string Run = "PickupVfxSmoke.Running";
    private const string Exit = "PickupVfxSmoke.Exit";
    private static int _stage, _variant;
    private static double _after, _deadline;
    private static MaterialDrop _drop;
    private static TemporaryPowerupPickup _powerup;
    private static MeshRenderer _materials, _powers;
    private static Transform _player;
    private static Material[] _originalMaterials, _originalPowers;

    static PickupVfxGameplaySmoke()
    {
        if (SessionState.GetBool(Run, false)) EditorApplication.update += Tick;
    }

    public static void Begin()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SCRAPWAVES_TEST_SAVE_DIRECTORY")))
            throw new Exception("Provide isolated profile.");
        SessionState.SetBool(Run, true);
        EditorSceneManager.OpenScene("Assets/Scenes/TitleScreen.unity");
        GameplayPickupVfxTool.SetStyles(GroundPickupReadability.ProductionStyle, GroundPickupReadability.ProductionStyle);
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        if (_deadline == 0) _deadline = now + 90;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetInt(Exit, -1) >= 0)
            {
                SessionState.SetBool(Run, false);
                EditorApplication.Exit(SessionState.GetInt(Exit, 1));
            }
            return;
        }
        try
        {
            Check(now < _deadline, "Smoke timed out at stage " + _stage);
            if (now < _after) return;
            var scene = SceneManager.GetActiveScene();
            switch (_stage)
            {
                case 0:
                    if (scene.name != "TitleScreen" || GameplayPickupVfxTool.PreviewObject == null) return;
                    Check(GameplayPickupVfxTool.PreviewObject.activeInHierarchy, "Tester missing on TitleScreen.");
                    Check(GameplayPickupVfxTool.PreviewObject.GetComponent<GameplayPickupVfxPreview>() != null, "Tester Inspector marker missing.");
                    Check(SceneNavigation.LoadPlay(), "Gameplay scene navigation failed.");
                    _stage++;
                    break;
                case 1:
                    if (scene.name != "GameplayScene" || GameplayPickupVfxTool.PreviewObject == null) return;
                    // Spawn real pooled pickups above a small temporary floor outside the play area,
                    // so collection/magnets cannot interfere with visual comparison assertions.
                    var point = new Vector3(350, 25, 350);
                    var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    floor.transform.position = point - Vector3.up * .25f;
                    floor.transform.localScale = new Vector3(10, .5f, 10);
                    Physics.SyncTransforms();
                    Check(MaterialPool.GetInstance().TrySpawn(point + Vector3.up * .5f, MaterialType.Gears, 1), "Material spawn failed.");
                    Check(TemporaryPowerupPool.GetInstance().TrySpawn(point + Vector3.right * 2, TemporaryPowerupType.FullHeal), "Power-up spawn failed.");
                    _drop = Object.FindObjectsByType<MaterialDrop>(FindObjectsSortMode.None).Single(d => d.transform.position.x > 345f);
                    _powerup = Object.FindObjectsByType<TemporaryPowerupPickup>(FindObjectsSortMode.None).Single(d => d.transform.position.x > 345f);
                    _materials = _drop.transform.Find("Visuals").GetComponentsInChildren<MeshRenderer>().First(r => r.enabled);
                    _powers = _powerup.GetComponentsInChildren<MeshRenderer>().First(r => r.enabled);
                    _after = now + .5;
                    _stage = 6;
                    break;
                case 2:
                    Check(_materials.sharedMaterial.shader.name == "DumpsterFire/Prototype/PickupReadability", "Fresnel did not reach real material.");
                    Check(_powers.sharedMaterials.SequenceEqual(_originalPowers), "Independent power-up baseline changed.");
                    GameplayPickupVfxTool.SetStyles(_variant, _variant);
                    _stage++;
                    _after = now + .45;
                    break;
                case 3:
                    foreach (var renderer in new[] { _materials, _powers })
                    {
                        Material mat = renderer.sharedMaterial;
                        if (_variant == 4)
                        {
                            Check(renderer.sharedMaterials.SequenceEqual(renderer == _materials ? _originalMaterials : _originalPowers), "Aura-only changed original surfaces.");
                            continue;
                        }
                        Check(mat.shader.isSupported, "Preview shader is not supported.");
                        Check(mat.shader.name == "DumpsterFire/Prototype/PickupReadability", "Preview shader not applied.");
                        Check(mat.GetFloat("_Rim") == (_variant == 1 || _variant >= 5 ? 1.5f : 0), "Wrong rim.");
                        Check(mat.GetFloat("_Cel") == (_variant == 2 || _variant == 7 ? 1 : 0), "Wrong cel.");
                        Check(mat.GetFloat("_Glow") == (_variant == 3 || _variant == 5 ? .9f : 0), "Wrong glow.");
                    }
                    var auras = new[] { Aura(_drop), Aura(_powerup) };
                    int expected = _variant == 4 || _variant >= 6 ? 2 : 0;
                    Check(auras.Count(r => r != null && r.enabled) == expected, "Wrong visible aura count at " + _variant);
                    Check(auras.All(r => r == null || r.GetComponent<Collider>() == null), "Aura added colliders.");
                    Debug.Log("PICKUP_VFX_SMOKE variant " + _variant + " passed");
                    if (++_variant <= 7) GameplayPickupVfxTool.SetStyles(_variant, _variant);
                    else
                    {
                        MaterialPool.GetInstance().Release(_drop.gameObject);
                        TemporaryPowerupPool.GetInstance().Release(_powerup.gameObject);
                        _stage++;
                    }
                    _after = now + .45;
                    break;
                case 4:
                    Check(!Aura(_drop).enabled && !Aura(_powerup).enabled, "Pool release left an aura on.");
                    Check(MaterialPool.GetInstance().TrySpawn(new Vector3(352, 25.5f, 352), MaterialType.Gears, 1), "Material respawn failed.");
                    Check(TemporaryPowerupPool.GetInstance().TrySpawn(new Vector3(350, 25, 352), TemporaryPowerupType.FullHeal), "Power-up respawn failed.");
                    _drop = Object.FindObjectsByType<MaterialDrop>(FindObjectsSortMode.None).Single(d => d.transform.position.x > 345f);
                    _powerup = Object.FindObjectsByType<TemporaryPowerupPickup>(FindObjectsSortMode.None).Single(d => d.transform.position.x > 345f);
                    GameplayPickupVfxTool.SetStyles(GroundPickupReadability.ProductionStyle, GroundPickupReadability.ProductionStyle);
                    _after = now + .5;
                    _stage = 10;
                    break;
                case 5:
                    if (scene.name != "TitleScreen" || GameplayPickupVfxTool.PreviewObject == null) return;
                    Debug.Log("PICKUP_VFX_SMOKE PASS title, gameplay, independent selectors, all variants, real pools and restoration");
                    End(0);
                    break;
                case 6:
                    if (Aura(_drop) == null || Aura(_powerup) == null) return;
                    Check(Aura(_drop).enabled && Aura(_powerup).enabled, "Default ground aura missing.");
                    Check(_materials.sharedMaterial.GetFloat("_Rim") == 1.5f && _powers.sharedMaterial.GetFloat("_Rim") == 1.5f,
                        "Default Fresnel missing.");
                    _player = PlayerMovement.PlayerTransform;
                    var receiver = MaterialPickupReceiver.Instance;
                    if (receiver == null || _player == null) return;
                    var startPosition = _player.position;
                    Vector3 receiverOffset = receiver.PickupPoint - startPosition;
                    SetPlayerPosition(_drop.transform.position + Vector3.forward * 4f - receiverOffset);
                    TickPickup(_drop);
                    Check(!Aura(_drop).enabled, "Material aura stayed visible in attraction range.");

                    var worldPickup = _powerup.GetComponent<WorldPickup>();
                    float powerupRange = PlayerStatMath.GetPickupRange(_player.GetComponentInParent<PlayerStats>(), worldPickup.PickupRadius);
                    worldPickup.MagnetRadius = powerupRange + 2f;
                    worldPickup.MagnetSpeed = 1f;
                    SetPlayerPosition(_powerup.transform.position + Vector3.forward * (powerupRange + 1f));
                    TickPickup(worldPickup);
                    Check(!Aura(_powerup).enabled, "Power-up aura stayed visible in attraction range.");
                    Check(_drop.gameObject.activeInHierarchy && _powerup.gameObject.activeInHierarchy,
                        "Pickups were collected before the aura check.");
                    Check(_materials.sharedMaterial.GetFloat("_Rim") == 1.5f && _powers.sharedMaterial.GetFloat("_Rim") == 1.5f,
                        "Crossing pickup range removed Fresnel.");
                    SetPlayerPosition(startPosition);
                    TickPickup(_drop);
                    TickPickup(worldPickup);
                    Check(Aura(_drop).enabled && Aura(_powerup).enabled, "Auras did not return after leaving attraction range.");
                    GameplayPickupVfxTool.SetStyles(0, 0);
                    _after = now + .4;
                    _stage = 9;
                    break;
                case 9:
                    _originalMaterials = _materials.sharedMaterials;
                    _originalPowers = _powers.sharedMaterials;
                    _variant = 1;
                    GameplayPickupVfxTool.SetStyles(1, 0);
                    _after = now + .45;
                    _stage = 2;
                    break;
                case 10:
                    if (Aura(_drop) == null || Aura(_powerup) == null) return;
                    Check(Aura(_drop).enabled && Aura(_powerup).enabled, "Respawned pickups did not show their auras.");
                    Check(SceneNavigation.LoadTitle(), "Return to Title failed.");
                    _stage = 5;
                    break;
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("PICKUP_VFX_SMOKE FAIL " + ex);
            End(1);
        }
    }

    private static MeshRenderer Aura(Component pickup) =>
        pickup.transform.Find("Ground Pickup Aura")?.GetComponent<MeshRenderer>();

    private static void TickPickup(MonoBehaviour pickup) =>
        pickup.GetType().GetMethod("Update", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).Invoke(pickup, null);

    private static void SetPlayerPosition(Vector3 position)
    {
        if (_player.TryGetComponent(out Rigidbody body)) body.position = position;
        _player.position = position;
        Physics.SyncTransforms();
    }

    private static void Check(bool pass, string why)
    {
        if (!pass) throw new Exception(why);
    }

    private static void End(int code)
    {
        SessionState.SetInt(Exit, code);
        EditorApplication.ExitPlaymode();
    }
}
