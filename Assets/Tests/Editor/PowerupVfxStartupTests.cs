using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

/// <summary>
/// Los VFX de powerups cuelgan del player y arrancan encendidos (OnPlay). Los apaga PlayerPowerupVfx, que crea el
/// TemporaryPowerupController, que a su vez agrega SpecMetaBootstrap. Entrando desde el menú ese bootstrap
/// solo corría para TitleScreen y los efectos quedaban siempre activos.
/// </summary>
public sealed class PowerupVfxStartupTests
{
    private const string GameplayScenePath = "Assets/Scenes/GameplayScene.unity";

    [Test]
    public void PlayerPowerupVfx_HidesLinkedEffectsOnAwake_AndShowsThemForTheirBuff()
    {
        var root = new GameObject("Powerup VFX fixture");
        try
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>("Assets/Art/Visual_Effects/Vfx_Damage.vfx");
            Assert.That(asset, Is.Not.Null);
            var child = new GameObject("Vfx_Damage");
            child.transform.SetParent(root.transform, false);
            var effect = child.AddComponent<VisualEffect>();
            effect.visualEffectAsset = asset;
            Assert.That(child.activeSelf, Is.True, "El efecto arranca encendido.");

            var vfx = root.AddComponent<PlayerPowerupVfx>();
            typeof(PlayerPowerupVfx).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(vfx, null);

            Assert.That(child.activeSelf, Is.False, "Hasta que se recoja el powerup no debe haber VFX.");
            Assert.That(vfx.Has(TemporaryPowerupType.ExtraDamage), Is.True);
            Assert.That(vfx.Show(TemporaryPowerupType.ExtraDamage), Is.True);
            Assert.That(child.activeSelf, Is.True);
            Assert.That(vfx.Show(TemporaryPowerupType.Nuke), Is.False, "Un tipo sin VFX enlazado no cambia nada.");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [UnityTest]
    public IEnumerator EnteringGameplayFromAnotherScene_AddsPowerupControllerAndKeepsVfxOff()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        // Cargar GameplayScene sin pasar por el menú loguea errores ajenos (p. ej. PauseMenuUI sin servicio de ajustes).
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Time.timeScale = 1f;
            // Lo que pasa al abrir el juego en TitleScreen: el hook de arranque corre una vez, sin player.
            typeof(SpecMetaBootstrap).GetMethod("OnSceneLoaded", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Assert.That(Object.FindAnyObjectByType<PlayerMovement>(), Is.Null);

            // Y después se entra a la partida desde el menú.
            yield return EditorSceneManager.LoadSceneInPlayMode(GameplayScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            float deadline = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < deadline &&
                   (Object.FindAnyObjectByType<PlayerMovement>() == null || TemporaryPowerupController.Instance == null))
                yield return null;

            PlayerMovement player = Object.FindAnyObjectByType<PlayerMovement>();
            Assert.That(player, Is.Not.Null, "La escena de juego debe tener player.");
            Assert.That(TemporaryPowerupController.Instance, Is.Not.Null,
                "Entrando desde otra escena el player debe recibir el controlador de powerups.");
            Assert.That(player.GetComponent<MetaProgressionApplier>(), Is.Not.Null);
            Assert.That(player.GetComponent<PlayerPowerupVfx>(), Is.Not.Null);

            VisualEffect[] effects = player.GetComponentsInChildren<VisualEffect>(true)
                .Where(e => e.visualEffectAsset != null && e.visualEffectAsset.name.StartsWith("Vfx_")).ToArray();
            Assert.That(effects, Is.Not.Empty, "Los VFX de powerups cuelgan del player.");
            foreach (VisualEffect effect in effects)
                Assert.That(effect.gameObject.activeSelf, Is.False, $"{effect.gameObject.name} no debe estar activo sin powerup.");
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
            Time.timeScale = 1f;
            GameplayPause.Reset();
        }
        yield return null;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator InvulnerabilityPowerup_ConfiguresAndReusesParticlesWithoutStartupWarning()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        var root = new GameObject("Buff particle fixture");
        try
        {
            var powerups = root.AddComponent<TemporaryPowerupController>();
            powerups.Apply(TemporaryPowerupType.Invulnerability);

            var particles = root.GetComponentInChildren<ParticleSystem>();
            Assert.That(particles, Is.Not.Null);
            Assert.That(particles.main.duration, Is.EqualTo(1f));
            Assert.That(particles.main.playOnAwake, Is.False);
            Assert.That(particles.isPlaying, Is.True);
            LogAssert.NoUnexpectedReceived();

            powerups.Apply(TemporaryPowerupType.Invulnerability);
            Assert.That(root.GetComponentsInChildren<ParticleSystem>(true), Has.Length.EqualTo(1));
            Assert.That(particles.isPlaying, Is.True);
            LogAssert.NoUnexpectedReceived();
        }
        finally
        {
            Object.Destroy(root);
        }

        yield return null;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator TestBalance_SpawnsSharedSpeedEffectAndFollowsAnimatedBodyThroughDash()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Time.timeScale = 1f;
            yield return EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Testing/test_balance.unity", new LoadSceneParameters(LoadSceneMode.Single));
            var sceneTester = Object.FindAnyObjectByType<BalanceTestingController>();
            var player = Object.FindAnyObjectByType<PlayerMovement>();
            Assert.That(sceneTester, Is.Not.Null);
            Assert.That(player, Is.Not.Null);

            var animation = player.GetComponent<PlayerAnimationDriver>();
            Assert.That(animation.BodyVfxAnchor, Is.Not.Null);
            var effects = player.GetComponentsInChildren<VisualEffect>(true)
                .Where(effect => effect.visualEffectAsset != null && effect.visualEffectAsset.name == "Vfx_Speed").ToArray();
            Assert.That(effects, Has.Length.EqualTo(2));
            Assert.That(effects.All(effect => !effect.gameObject.activeSelf), Is.True);
            var offsets = effects.Select(effect => effect.transform.localPosition).ToArray();
            Assert.That(PowerupBalanceProfile.Current, Is.EqualTo(
                AssetDatabase.LoadAssetAtPath<PowerupBalanceProfile>("Assets/Data/Balance/PowerupBalanceProfile.asset")));

            sceneTester.SpawnPowerup(TemporaryPowerupType.ExtraSpeed);
            var pickup = Object.FindObjectsByType<TemporaryPowerupPickup>(FindObjectsSortMode.None)
                .Single(item => item.Type == TemporaryPowerupType.ExtraSpeed);
            Assert.That(pickup.UsesAuthoredVisual, Is.True);
            var body = player.GetComponent<Rigidbody>();
            body.position = pickup.transform.position;
            body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();

            float timeout = Time.realtimeSinceStartup + 5f;
            while (TemporaryPowerupController.Instance.ActiveBuff != TemporaryPowerupType.ExtraSpeed && Time.realtimeSinceStartup < timeout)
                yield return null;

            Assert.That(TemporaryPowerupController.Instance.ActiveBuff, Is.EqualTo(TemporaryPowerupType.ExtraSpeed));
            Assert.That(effects.All(effect => effect.gameObject.activeSelf), Is.True);
            player.ApplyWeaponDash(Vector3.forward, 20f, .4f);
            yield return null;
            yield return null;
            Assert.That(player.IsDashing, Is.True);

            for (int i = 0; i < effects.Length; i++)
            {
                Transform emitter = effects[i].transform;
                Vector3 expected = animation.BodyVfxAnchor.position + emitter.parent.TransformVector(offsets[i]);
                Assert.That(Vector3.Distance(emitter.position, expected), Is.LessThan(.08f));
            }
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
            Time.timeScale = 1f;
            GameplayPause.Reset();
        }
        yield return new ExitPlayMode();
    }


    [UnityTearDown]
    public IEnumerator RestoreMode()
    {
        if (Application.isPlaying) { Time.timeScale = 1f; yield return new ExitPlayMode(); }
    }
}
