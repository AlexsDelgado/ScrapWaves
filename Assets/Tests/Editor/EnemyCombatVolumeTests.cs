using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class EnemyCombatVolumeTests
{
    [TestCase("EnemyPro")]
    [TestCase("Drone")]
    [TestCase("Chaser")]
    public void OuterEdgeTakesWeaponsWithoutDealingContact(string enemyName)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{enemyName}.prefab");
        var actor = (GameObject)PrefabUtility.InstantiatePrefab(source);
        actor.transform.position = new Vector3(4800f, 4800f, 4800f);
        try
        {
            var body = actor.GetComponent<BoxCollider>();
            var outer = actor.transform.Find("Weapon Hurtbox").GetComponent<BoxCollider>();
            var inner = actor.transform.Find("Contact Hitbox").GetComponent<BoxCollider>();
            Assert.That(body.isTrigger, Is.False);
            Assert.That(outer.isTrigger && inner.isTrigger, Is.True);
            Assert.That(outer.size.x, Is.GreaterThan(body.size.x));
            Assert.That(inner.size.x, Is.LessThan(body.size.x));
            Physics.SyncTransforms();

            var grazingPoint = outer.transform.TransformPoint(outer.center + Vector3.right * (body.size.x * .52f));
            Assert.That(Vector3.Distance(outer.ClosestPoint(grazingPoint), grazingPoint), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(inner.ClosestPoint(grazingPoint), grazingPoint), Is.GreaterThan(.02f));
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(outer), Is.SameAs(actor.GetComponent<EnemyHealth>()));
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(inner), Is.Null);
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(body), Is.Null);
            Assert.That(EnemyCombatVolumes.ResolveContact(outer), Is.Null);
            Assert.That(EnemyCombatVolumes.ResolveContact(body), Is.Null);
            Assert.That(EnemyCombatVolumes.ResolveContact(inner), Is.SameAs(actor.GetComponent<EnemyContactDamage>()));
            Assert.That(Vector3.Distance(EnemyRegistry.GetAimPoint(actor.transform), outer.bounds.center), Is.LessThan(.001f));
            if (enemyName == "Drone")
                Assert.That(inner.bounds.min.y, Is.GreaterThan(actor.transform.position.y));
        }
        finally { Object.DestroyImmediate(actor); }
    }

    [TestCase("Slime (variant)")]
    [TestCase("Drone (variant)")]
    [TestCase("Chaser (variant)")]
    [TestCase("Slime_Elite")]
    [TestCase("Drone_Elite")]
    [TestCase("Chaser_Elite")]
    [TestCase("Boss")]
    [TestCase("Boss_2")]
    [TestCase("Enemy")]
    [TestCase("Stalker")]
    [TestCase("Destroyer_Boss")]
    public void RosterRetainsCombatOwnershipAndBossWeakPoints(string enemyName)
    {
        var actor = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{enemyName}.prefab");
        Assert.That(actor.GetComponent<EnemyCombatVolumes>(), Is.Not.Null);
        var contact = actor.GetComponent<EnemyContactDamage>();
        var body = actor.GetComponent<EnemyHealth>();
        var contactShapes = actor.GetComponentsInChildren<Collider>(true)
            .Where(c => EnemyCombatVolumes.ResolveContact(c) == contact).ToArray();
        Assert.That(contactShapes.Length, Is.EqualTo(enemyName == "Stalker" ? 8 : 1));
        foreach (var collider in contactShapes)
        {
            Assert.That(collider.isTrigger, Is.True);
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(collider), Is.Null);
        }

        var hurtShapes = actor.GetComponentsInChildren<Collider>(true)
            .Where(c => ReferenceEquals(EnemyCombatVolumes.ResolveWeaponReceiver(c), body)).ToArray();
        Assert.That(hurtShapes.Length, Is.EqualTo(enemyName == "Stalker" ? 7 : 1));
        foreach (var collider in hurtShapes)
        {
            Assert.That(collider.isTrigger, Is.True);
            Assert.That(EnemyCombatVolumes.ResolveContact(collider), Is.Null);
        }
        if (enemyName == "Stalker")
        {
            var head = actor.transform.Find("Head");
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(head.GetComponent<Collider>()),
                Is.SameAs(head.GetComponent<EnemyDamageHitZone>()));
        }
        if (enemyName == "Destroyer_Boss")
        {
            var mouth = actor.GetComponentInChildren<DestroyerMouthWeakPoint>(true);
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(mouth.GetComponent<Collider>()), Is.SameAs(mouth));
        }
    }

    [Test]
    public void TutorialUsesTheSameSplitOnItsUnpackedEnemies()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/GameplayScene.unity");
        try
        {
            var tutorial = scene.GetRootGameObjects().Single(root => root.name == "TutorialWorld");
            var enemies = tutorial.GetComponentsInChildren<EnemyContactDamage>(true);
            Assert.That(enemies.Length, Is.GreaterThanOrEqualTo(4));
            foreach (var enemy in enemies)
                Assert.That(enemy.GetComponent<EnemyCombatVolumes>(), Is.Not.Null, enemy.name);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void RadialDamageUsesOuterZonesAndHitsOneHealthOwnerOnce()
    {
        var previousTracker = ChallengeProgressTracker.Instance;
        var trackerObject = new GameObject("Damage tracker fixture");
        var tracker = trackerObject.AddComponent<ChallengeProgressTracker>();
        var instance = typeof(ChallengeProgressTracker).GetProperty(nameof(ChallengeProgressTracker.Instance));
        instance.SetValue(null, tracker);
        var actor = new GameObject("Split radial fixture");
        actor.transform.position = new Vector3(4800f, 4800f, 4800f);
        try
        {
            var health = actor.AddComponent<EnemyHealth>();
            health.ApplyConfiguredMaxHealth(100);
            var profile = actor.AddComponent<EnemyCombatVolumes>();
            var outerA = AddTrigger(actor.transform, "A", 2f);
            var outerB = AddTrigger(actor.transform, "B", 2.1f);
            var inner = AddTrigger(actor.transform, "Inner", .8f);
            profile.Configure(new Collider[] { outerA, outerB }, new Collider[] { inner });
            Assert.That(WeaponRadialDamage.Apply(actor.transform.position + Vector3.right * .94f,
                .12f, 10, 0f, 0f, showVfx: false), Is.EqualTo(1));
            Assert.That(health.CurrentHealth, Is.EqualTo(90));

            outerA.enabled = outerB.enabled = false;
            Assert.That(WeaponRadialDamage.Apply(actor.transform.position,
                .12f, 10, 0f, 0f, showVfx: false), Is.Zero);
            Assert.That(health.CurrentHealth, Is.EqualTo(90));
        }
        finally
        {
            instance.SetValue(null, previousTracker);
            Object.DestroyImmediate(actor);
            Object.DestroyImmediate(trackerObject);
        }
    }

    [UnityTest]
    public IEnumerator NativePhysics_IgnoresOuterTouch_AndInnerContactHurts()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        yield return PlayContactScenario();
        yield return new ExitPlayMode();
    }

    private static IEnumerator PlayContactScenario()
    {
        var actor = new GameObject("Test enemy") { layer = LayerMask.NameToLayer("Enemy") };
        actor.transform.position = new Vector3(0f, 40f, 0f);
        actor.AddComponent<EnemyHealth>();
        actor.AddComponent<EnemyContactDamage>();
        var owner = actor.AddComponent<EnemyCombatVolumes>();
        var outer = AddTrigger(actor.transform, "Outer", 2f);
        var inner = AddTrigger(actor.transform, "Inner", 1f);
        owner.Configure(new Collider[] { outer }, new Collider[] { inner });

        var player = new GameObject("Test recipient");
        player.transform.position = actor.transform.position + Vector3.right * .85f;
        var health = player.AddComponent<PlayerHealth>();
        var rigidbody = player.AddComponent<Rigidbody>();
        rigidbody.isKinematic = true;
        rigidbody.useGravity = false;
        var trigger = player.AddComponent<CapsuleCollider>();
        trigger.radius = .1f;
        trigger.height = .2f;
        trigger.isTrigger = true;
        player.AddComponent<PlayerContactHurtbox>();
        int initial = health.CurrentHealth;
        Assert.That(initial, Is.GreaterThan(0));
        for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
        Assert.That(health.CurrentHealth, Is.EqualTo(initial));

        Vector3 inside = actor.transform.position + Vector3.right * .3f;
        rigidbody.position = inside;
        player.transform.position = inside;
        Physics.SyncTransforms();
        Assert.That(Physics.OverlapSphere(inside, .1f, LayerMask.GetMask("Enemy"),
            QueryTriggerInteraction.Collide), Does.Contain(inner), "The fixture must overlap the inner trigger.");
        Assert.That(EnemyCombatVolumes.ResolveContact(inner, authoredOnly: true), Is.Not.Null);
        Assert.That(EntranceCinematic.StartupHeld, Is.False);
        Assert.That(health.IsInvulnerable, Is.False);
        for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
        Assert.That(health.CurrentHealth, Is.EqualTo(initial - 5));
        for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
        Assert.That(health.CurrentHealth, Is.EqualTo(initial - 5), "Multiple collider callbacks must not bypass player i-frames.");
    }

    private static BoxCollider AddTrigger(Transform parent, string name, float width)
    {
        var go = new GameObject(name) { layer = parent.gameObject.layer };
        go.transform.SetParent(parent, false);
        var collider = go.AddComponent<BoxCollider>();
        collider.size = Vector3.one * width;
        collider.isTrigger = true;
        return collider;
    }

    [UnityTearDown]
    public IEnumerator RestoreMode()
    {
        if (Application.isPlaying) yield return new ExitPlayMode();
    }
}
