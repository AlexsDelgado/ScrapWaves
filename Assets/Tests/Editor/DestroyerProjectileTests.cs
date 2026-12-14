using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class DestroyerProjectileTests
{
    private const string PrefabPath = "Assets/Prefabs/DestroyerMissile.prefab";
    private static readonly MethodInfo AdvanceShot = typeof(EnemySeekingMissile)
        .GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

    [UnityTest]
    public IEnumerator MovingTargetDoesNotStopProjectile()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();

        var target = new GameObject("Lateral movement target");
        Vector3 origin = Vector3.up * 40f;
        target.transform.position = origin + Vector3.forward * 20f;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        EnemySeekingMissile.Launch(prefab, origin, Vector3.forward, target.transform, 12, 10f, 90f);
        var missile = Object.FindAnyObjectByType<EnemySeekingMissile>();
        Assert.That(missile, Is.Not.Null);
        var body = missile.GetComponent<Rigidbody>();
        var initialMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        try
        {
            float step = Time.fixedDeltaTime;
            for (int i = 0; i < 4; i++)
                SimulateShot(missile, step);

            Vector3 previous = body.position;
            Assert.That(previous.z, Is.GreaterThan(origin.z));
            float minDistance = float.PositiveInfinity;
            for (int i = 0; i < 28; i++)
            {
                target.transform.position += Vector3.right * .3f;
                SimulateShot(missile, step);
                Assert.That(missile != null, Is.True, "An unobstructed shot must remain alive.");
                Vector3 position = body.position;
                minDistance = Mathf.Min(minDistance, Vector3.Distance(previous, position));
                previous = position;
            }

            Assert.That(minDistance, Is.EqualTo(10f * step).Within(.005f),
                "The shot must keep its speed while turning toward a moving target.");
            Assert.That(body.position.x, Is.GreaterThan(.1f), "The shot should turn with the moving target.");
        }
        finally
        {
            Physics.simulationMode = initialMode;
        }

        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator ShotFromBossMuzzleReachesAPlayerStrafingOnTerrain()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();

        const float surfaceY = 40f;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.layer = LayerMask.NameToLayer("Terrain");
        floor.transform.position = new Vector3(0f, surfaceY - .5f, 0f);
        floor.transform.localScale = new Vector3(100f, 1f, 100f);

        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/player.prefab");
        var playerCollider = playerPrefab.GetComponent<CapsuleCollider>();
        Assert.That(playerCollider, Is.Not.Null);
        float rootHeight = surfaceY + playerCollider.height * .5f - playerCollider.center.y;
        var player = new GameObject("Strafing player") { layer = playerPrefab.layer };
        player.transform.position = new Vector3(0f, rootHeight, 13f);
        var capsule = player.AddComponent<CapsuleCollider>();
        capsule.height = playerCollider.height;
        capsule.radius = playerCollider.radius;
        capsule.center = playerCollider.center;
        var health = player.AddComponent<PlayerHealth>();
        var playerBody = player.AddComponent<Rigidbody>();
        playerBody.isKinematic = true;
        playerBody.useGravity = false;

        var bossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Destroyer_Boss.prefab");
        var bossBody = bossPrefab.GetComponent<CharacterController>();
        var muzzle = bossPrefab.transform.Find("VisualRoot/LeftEyeMuzzle");
        Assert.That(muzzle, Is.Not.Null);
        float bossRootHeight = surfaceY + (bossBody.height * .5f - bossBody.center.y) * bossPrefab.transform.localScale.y;
        Vector3 origin = new Vector3(0f, bossRootHeight, 0f) + Vector3.Scale(muzzle.localPosition, bossPrefab.transform.localScale);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Vector3 shotDirection = player.transform.position - origin;
        shotDirection.y = 0f;
        EnemySeekingMissile.Launch(prefab, origin, shotDirection.normalized, player.transform, 12, 10f, 90f);
        var missile = Object.FindAnyObjectByType<EnemySeekingMissile>();
        Assert.That(missile, Is.Not.Null);
        var missileBody = missile.GetComponent<Rigidbody>();

        var initialMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        try
        {
            int initial = health.CurrentHealth;
            float step = Time.fixedDeltaTime;
            for (int tick = 0; tick < 200 && missile != null && health.CurrentHealth == initial; tick++)
            {
                playerBody.position += Vector3.right * (4f * step);
                SimulateShot(missile, step);
                if (missile != null)
                    Assert.That(missileBody.position.y, Is.GreaterThan(surfaceY), "The shot should not stop at the floor.");
            }

            Assert.That(health.CurrentHealth, Is.EqualTo(initial - 12), "The strafing player should take one hit.");
        }
        finally
        {
            Physics.simulationMode = initialMode;
        }

        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator BossAlternatesEyeLaunchesAndResamplesTheDelay()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();

        var target = new GameObject("Eye shot target");
        target.transform.position = Vector3.forward * 18f;
        var boss = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Destroyer_Boss.prefab"))
            .GetComponent<DestroyerBehavior>();
        var left = boss.transform.Find("VisualRoot/LeftEyeMuzzle");
        var right = boss.transform.Find("VisualRoot/RightEyeMuzzle");
        Assert.That(left, Is.Not.Null);
        Assert.That(right, Is.Not.Null);

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(EnemyBehaviorBase).GetField("_player", flags).SetValue(boss, target.transform);
        var timer = typeof(DestroyerBehavior).GetField("_missileTimer", flags);
        var tick = typeof(DestroyerBehavior).GetMethod("TickHunt", flags);
        var firstDelay = (float)timer.GetValue(boss);
        Assert.That(firstDelay, Is.InRange(.8f, 1.6f));

        tick.Invoke(boss, null);
        Assert.That(Object.FindAnyObjectByType<EnemySeekingMissile>(), Is.Null);
        bool sawDifferentDelay = false;
        for (int i = 0; i < 4; i++)
        {
            timer.SetValue(boss, 0f);
            tick.Invoke(boss, null);
            var shot = Object.FindAnyObjectByType<EnemySeekingMissile>();
            Assert.That(shot, Is.Not.Null);
            var eye = i % 2 == 0 ? left : right;
            Assert.That(Vector3.Distance(shot.transform.position, eye.position), Is.LessThan(.001f));
            var next = (float)timer.GetValue(boss);
            Assert.That(next, Is.InRange(.8f, 1.6f));
            sawDifferentDelay |= Mathf.Abs(firstDelay - next) > .01f;
            Object.DestroyImmediate(shot.gameObject);
        }

        Assert.That(sawDifferentDelay, Is.True);
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator TerrainAndDefaultWorldSurfacesStopTheRocketAndPlayOneImpact()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var initialMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        try
        {
            foreach (string layer in new[] { "Terrain", "Default" })
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = layer + " thin test surface";
                floor.layer = LayerMask.NameToLayer(layer);
                floor.transform.position = Vector3.up * 40f;
                floor.transform.localScale = new Vector3(12f, .02f, 12f);

                var trigger = new GameObject("Non-solid trigger above the surface") { layer = floor.layer };
                trigger.transform.position = Vector3.up * 41f;
                var box = trigger.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(10f, .02f, 10f);

                Physics.SyncTransforms();
                EnemySeekingMissile.Launch(prefab, Vector3.up * 42f, Vector3.down, null, 12, 180f, 0f);
                var missile = Object.FindAnyObjectByType<EnemySeekingMissile>();
                Assert.That(missile, Is.Not.Null);
                SimulateShot(missile, Time.fixedDeltaTime);
                SimulateShot(missile, Time.fixedDeltaTime);

                var effects = Object.FindObjectsByType<PooledWeaponVfx>(FindObjectsSortMode.None);
                Assert.That(effects, Has.Length.EqualTo(1));
                var impact = effects[0];
                Assert.That(impact.IsActive, Is.True);
                Assert.That(impact.name, Does.StartWith("Rocket_Impact"));
                Assert.That(impact.transform.position.y, Is.EqualTo(40.045f).Within(.01f),
                    "Play the explosion at the solid surface, not the trigger or the end of the movement step.");
                Assert.That(impact.GetComponentsInChildren<ParticleSystem>().Length, Is.GreaterThan(0));
                Assert.That(missile.GetComponent<Rigidbody>().position.y, Is.GreaterThanOrEqualTo(40f));
                Object.DestroyImmediate(impact.gameObject);
                Object.DestroyImmediate(missile.gameObject);
                Object.DestroyImmediate(trigger);
                Object.DestroyImmediate(floor);
            }
        }
        finally
        {
            Physics.simulationMode = initialMode;
        }

        yield return new ExitPlayMode();
    }

    private static void SimulateShot(EnemySeekingMissile missile, float step)
    {
        AdvanceShot.Invoke(missile, null);
        Physics.Simulate(step);
    }

    [UnityTearDown]
    public IEnumerator RestoreMode()
    {
        if (Application.isPlaying)
            yield return new ExitPlayMode();
    }
}

