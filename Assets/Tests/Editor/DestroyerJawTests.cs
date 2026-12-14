using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class DestroyerJawTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Prefab = "Assets/Prefabs/Destroyer_Boss.prefab";
    private GameObject _root;
    private DestroyerBehavior _boss;
    private EnemyHealth _health;
    private DestroyerMouthWeakPoint _weakPoint;
    private Transform _jaw;
    private Quaternion _closed;

    [SetUp]
    public void SetUp()
    {
        _root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab), Vector3.one * 400f, Quaternion.identity);
        _boss = _root.GetComponent<DestroyerBehavior>();
        _health = _root.GetComponent<EnemyHealth>();
        _weakPoint = _root.GetComponentInChildren<DestroyerMouthWeakPoint>(true);
        _jaw = _root.transform.Find("VisualRoot/Jaw Hinge");
        Assert.That(_jaw, Is.Not.Null);
        _closed = _jaw.localRotation;
        Call(_boss, "Awake");
        _health.ApplyConfiguredMaxHealth(1000);
        Call(_boss, "OnEnable");
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.DestroyImmediate(_root);
    }

    [Test]
    public void SuctionOpensJawAndExposesTheRecessedWeakPoint()
    {
        Assert.That(_root.GetComponent<MeshRenderer>(), Is.Null);
        Assert.That(_root.GetComponent<CharacterController>(), Is.Not.Null);
        Assert.That(_root.GetComponent<SphereCollider>(), Is.Null);
        foreach (var filter in _jaw.parent.GetComponentsInChildren<MeshFilter>())
        {
            Assert.That(filter.sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(filter.GetComponent<MeshRenderer>().sharedMaterials.Length, Is.EqualTo(filter.sharedMesh.subMeshCount));
        }
        Assert.That(_weakPoint.gameObject.activeSelf, Is.False);
        var core = _jaw.parent.Find("DestroyerMouthCore");
        Assert.That(core, Is.Not.Null);
        var rest = core.localPosition;
        Assert.That(_health.ApplyDamage(250), Is.True);
        Assert.That((bool)Call(_boss, "ShouldBeginSuction"), Is.True);
        OpenJaw();

        Physics.SyncTransforms();
        Assert.That(core.localPosition, Is.EqualTo(rest));
        var coreMesh = core.GetComponent<MeshFilter>().sharedMesh;
        float frontLip = _root.transform.Find("Mouth").localPosition.z;
        Assert.That(rest.z + coreMesh.bounds.max.z, Is.LessThan(frontLip - .1f));
        var targetSphere = _weakPoint.GetComponent<SphereCollider>();
        Assert.That(_weakPoint.transform.localPosition.z + targetSphere.radius, Is.LessThan(frontLip));
        Assert.That(_weakPoint.GetComponent<Collider>().bounds.Contains(core.position), Is.True);
        Vector3 target = _weakPoint.transform.position;
        Vector3 origin = target + _root.transform.forward * 7f + Vector3.down * 2f;
        var first = Physics.RaycastAll(origin, (target - origin).normalized, 10f, ~0, QueryTriggerInteraction.Collide)
            .Where(hit => hit.collider.transform.IsChildOf(_root.transform) &&
                EnemyCombatVolumes.IsHurtbox(hit.collider))
            .OrderBy(hit => hit.distance)
            .FirstOrDefault();
        Assert.That(first.collider, Is.SameAs(_weakPoint.GetComponent<Collider>()));
        Assert.That(_weakPoint.ApplyDamage(_weakPoint.MaxHealth), Is.True);
        Assert.That(_health.CurrentHealth, Is.EqualTo(550));
        Assert.That(_health.IsInvincible, Is.False);
        CheckClosed();
        Assert.That(core.localPosition, Is.EqualTo(rest));
    }

    [Test]
    public void TimeoutAndSwallowCloseTheJaw()
    {
        OpenJaw();
        typeof(DestroyerBehavior).GetField("_suctionTimer", Private).SetValue(_boss, 15f);
        Call(_boss, "TickSuction");
        CheckClosed();

        var player = new GameObject("Suction target");
        var trackerInstance = typeof(ChallengeProgressTracker).GetProperty("Instance");
        var previousTracker = ChallengeProgressTracker.Instance;
        try
        {
            var tracker = player.AddComponent<ChallengeProgressTracker>();
            trackerInstance.SetValue(null, tracker);
            var playerHealth = player.AddComponent<PlayerHealth>();
            typeof(PlayerHealth).GetMethod("OnEnable", Private).Invoke(playerHealth, null);
            typeof(EnemyBehaviorBase).GetField("_player", Private).SetValue(_boss, player.transform);
            player.transform.position = _root.transform.Find("Mouth").position;
            OpenJaw();
            Call(_boss, "CheckPlayerSwallowed", player.transform.position);
            Assert.That(playerHealth.CurrentHealth, Is.LessThan(playerHealth.MaxHealth));
            CheckClosed();
        }
        finally
        {
            trackerInstance.SetValue(null, previousTracker);
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void DeathAndDisableResetTheJawImmediately()
    {
        OpenJaw();
        _health.ForceKill();
        Assert.That(Quaternion.Angle(_closed, _jaw.localRotation), Is.LessThan(.01f));
        _health.ApplyConfiguredMaxHealth(1000);
        OpenJaw();
        Call(_boss, "OnDisable");
        Assert.That(Quaternion.Angle(_closed, _jaw.localRotation), Is.LessThan(.01f));
    }

    [Test]
    public void WalkingKeepsWheelsAndSupportFeetOnTheFloorAndStopsInSuction()
    {
        var gait = _root.GetComponent<DestroyerGait>();
        var visual = _root.transform.Find("VisualRoot");
        var left = visual.Find("DestroyerRearLegL");
        var right = visual.Find("DestroyerRearLegR");
        var leftWheel = visual.Find("DestroyerFrontWheelL");
        var rightWheel = visual.Find("DestroyerFrontWheelR");
        var mouth = _root.transform.Find("Mouth");
        Assert.That(gait, Is.Not.Null);

        float groundY = _root.transform.position.y - 2.82f;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            floor.layer = LayerMask.NameToLayer("Terrain");
            floor.transform.position = new Vector3(_root.transform.position.x, groundY - .5f, _root.transform.position.z);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            Physics.SyncTransforms();
            Vector3 mouthRest = mouth.localPosition;
            typeof(DestroyerGait).GetMethod("Awake", Private).Invoke(gait, null);
            typeof(DestroyerGait).GetMethod("OnEnable", Private).Invoke(gait, null);
            var tick = typeof(DestroyerGait).GetMethod("TickGait", Private);
            void Tick(float delta) => tick.Invoke(gait, new object[] { delta });
            void AssertPlanted(Transform limb) =>
                Assert.That(LowestWorldY(limb), Is.EqualTo(groundY).Within(.003f), limb.name);

            Tick(.2f);
            foreach (var limb in new[] { left, right, leftWheel, rightWheel })
                AssertPlanted(limb);

            bool leftLifted = false;
            bool rightLifted = false;
            for (int i = 0; i < 32; i++)
            {
                _root.transform.position += Vector3.forward * .15f;
                if (i == 8) _root.transform.position += Vector3.down * .22f;
                Tick(.1f);
                float leftClearance = LowestWorldY(left) - groundY;
                float rightClearance = LowestWorldY(right) - groundY;
                Assert.That(leftClearance, Is.GreaterThanOrEqualTo(-.003f));
                Assert.That(rightClearance, Is.GreaterThanOrEqualTo(-.003f));
                Assert.That(Mathf.Min(leftClearance, rightClearance), Is.LessThan(.003f));
                AssertPlanted(leftWheel);
                AssertPlanted(rightWheel);
                leftLifted |= leftClearance > .08f;
                rightLifted |= rightClearance > .08f;
            }
            Assert.That(leftLifted && rightLifted, Is.True);

            OpenJaw();
            Tick(.2f);
            AssertPlanted(left);
            AssertPlanted(right);
            Assert.That(Quaternion.Angle(left.localRotation, Quaternion.identity), Is.LessThan(.01f));
            Assert.That(mouth.localPosition, Is.EqualTo(mouthRest));
        }
        finally
        {
            Object.DestroyImmediate(floor);
        }
    }

    private static float LowestWorldY(Transform limb) =>
        limb.GetComponent<MeshFilter>().sharedMesh.vertices.Min(v => limb.TransformPoint(v).y);

    [Test]
    public void CombatVolumesFitTheDestroyerAndKeepTheStalkerChannelsSeparate()
    {
        var owner = _root.GetComponent<EnemyCombatVolumes>();
        var hurt = (Collider[])typeof(EnemyCombatVolumes).GetField("_hurtboxes", Private).GetValue(owner);
        var contact = (Collider[])typeof(EnemyCombatVolumes).GetField("_contactHitboxes", Private).GetValue(owner);
        Assert.That(hurt, Does.Contain(_weakPoint.GetComponent<Collider>()));
        Assert.That(contact, Has.Length.EqualTo(6));
        foreach (var volume in contact.Cast<BoxCollider>())
        {
            string name = volume.name.Replace("Contact Hitbox", "Weapon Hurtbox");
            var receiver = hurt.Single(c => c.name == name) as BoxCollider;
            Assert.That(receiver.center, Is.EqualTo(volume.center));
            Assert.That(receiver.size.x, Is.GreaterThan(volume.size.x));
            Assert.That(receiver.size.y, Is.GreaterThan(volume.size.y));
            Assert.That(receiver.size.z, Is.GreaterThan(volume.size.z));
            Assert.That(EnemyCombatVolumes.ResolveContact(volume), Is.Not.Null);
            Assert.That(EnemyCombatVolumes.ResolveContact(receiver), Is.Null);
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(receiver), Is.SameAs(_health));
            Assert.That(EnemyCombatVolumes.ResolveWeaponReceiver(volume), Is.Null);
        }

        var stalker = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Stalker.prefab");
        var stalkerOwner = stalker.GetComponent<EnemyCombatVolumes>();
        Assert.That(stalkerOwner, Is.Not.Null);
        var stalkerHurt = (Collider[])typeof(EnemyCombatVolumes).GetField("_hurtboxes", Private).GetValue(stalkerOwner);
        var stalkerContact = (Collider[])typeof(EnemyCombatVolumes).GetField("_contactHitboxes", Private).GetValue(stalkerOwner);
        Assert.That(stalkerHurt.Length, Is.GreaterThan(1));
        Assert.That(stalkerContact, Has.Length.EqualTo(stalkerHurt.Length));
        Assert.That(stalkerContact.Intersect(stalkerHurt), Is.Empty);
        for (int i = 0; i < stalkerHurt.Length; i++)
        {
            if (stalkerHurt[i] is BoxCollider box)
                Assert.That(box.size.sqrMagnitude, Is.GreaterThan(((BoxCollider)stalkerContact[i]).size.sqrMagnitude));
            if (stalkerHurt[i] is SphereCollider sphere)
                Assert.That(sphere.radius, Is.GreaterThan(((SphereCollider)stalkerContact[i]).radius));
        }
    }

    [Test]
    public void UpperLipLiftsTheTeethWithoutMovingTheEyeSocketsOrWeakPoint()
    {
        _root.transform.localScale = Vector3.one;
        var visual = _root.transform.Find("VisualRoot");
        var hinge = visual.Find("Upper Lip Hinge");
        var skin = visual.Find("Destroyer Body").GetComponent<SkinnedMeshRenderer>();
        var eye = visual.Find("LeftEyeMuzzle");
        Assert.That(hinge, Is.Not.Null);
        Assert.That(skin, Is.Not.Null);
        Assert.That(eye, Is.Not.Null);

        var rest = skin.sharedMesh.vertices;
        var leftEyePosition = eye.localPosition;
        var weakPointPosition = _weakPoint.transform.localPosition;
        var weights = skin.sharedMesh.boneWeights;
        int tooth = Enumerable.Range(0, rest.Length).Where(i =>
            weights[i].boneIndex0 == 1 && weights[i].weight0 > .99f &&
            rest[i].y > .50f && rest[i].y < .74f && rest[i].z > .65f && Mathf.Abs(rest[i].x) < .4f).DefaultIfEmpty(-1).First();
        Assert.That(tooth, Is.GreaterThanOrEqualTo(0));
        int eyeVertex = System.Array.FindIndex(rest, v => v.y > 1.65f && v.x < -.4f && v.z > .04f);
        Assert.That(eyeVertex, Is.GreaterThanOrEqualTo(0));

        var baked = new Mesh();
        try
        {
            skin.BakeMesh(baked);
            Vector3[] closed = baked.vertices;
            Assert.That(Vector3.Distance(closed[tooth], rest[tooth]), Is.LessThan(.001f));
            Assert.That(weights.Length, Is.EqualTo(rest.Length));
            OpenJaw();
            skin.BakeMesh(baked);
            var opened = baked.vertices;
            Assert.That(Quaternion.Angle(Quaternion.identity, hinge.localRotation), Is.InRange(24.9f, 25.1f));
            Assert.That(opened[tooth].y - closed[tooth].y, Is.GreaterThan(.12f));
            Assert.That(Vector3.Distance(opened[eyeVertex], closed[eyeVertex]), Is.LessThan(.001f));
            Assert.That(eye.localPosition, Is.EqualTo(leftEyePosition));
            Assert.That(_weakPoint.transform.localPosition, Is.EqualTo(weakPointPosition));

            Call(_boss, "EndSuction");
            CheckClosed();
            skin.BakeMesh(baked);
            Assert.That(Vector3.Distance(baked.vertices[tooth], closed[tooth]), Is.LessThan(.001f));
        }
        finally
        {
            Object.DestroyImmediate(baked);
        }
    }

    [Test]
    public void SuctionFlowAllowsADustComparisonAndStopsOnExitOrDeath()
    {
        var effect = _root.transform.Find("Mouth/Suction VFX").GetComponent<DestroyerSuctionVfx>();
        var renderer = effect.GetComponent<MeshRenderer>();
        Assert.That(renderer.enabled, Is.False);
        Assert.That(renderer.sharedMaterial, Is.Not.Null);
        Assert.That(effect.GetComponentsInChildren<Collider>(), Is.Empty);
        OpenJaw();
        Assert.That(effect.IsEmitting, Is.True);

        var tick = typeof(DestroyerSuctionVfx).GetMethod("TickFlow", Private);
        tick.Invoke(effect, new object[] { .23f });
        var mesh = effect.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(renderer.enabled, Is.True);
        int combined = mesh.vertexCount;
        Assert.That(combined, Is.GreaterThan(0));
        typeof(DestroyerSuctionVfx).GetField("_includeDust", Private).SetValue(effect, false);
        tick.Invoke(effect, new object[] { 0f });
        Assert.That(mesh.vertexCount, Is.InRange(1, combined - 1));
        Assert.That(mesh.vertices.All(v => Mathf.Abs(v.x) >= .20f), Is.True,
            "The airflow should leave the middle of the mouth clear.");

        Assert.That(_weakPoint.ApplyDamage(_weakPoint.MaxHealth), Is.True);
        Assert.That(effect.IsEmitting, Is.False);
        tick.Invoke(effect, new object[] { .20f });
        Assert.That(renderer.enabled, Is.False);

        OpenJaw();
        tick.Invoke(effect, new object[] { .23f });
        Assert.That(renderer.enabled, Is.True);
        _health.ForceKill();
        Assert.That(effect.IsEmitting, Is.False);
        Assert.That(renderer.enabled, Is.False);
    }

    private void OpenJaw()
    {
        Call(_boss, "BeginSuction");
        Assert.That(_weakPoint.gameObject.activeSelf, Is.True);
        Assert.That(_health.IsInvincible, Is.True);
        Call(_boss, "TickJaw", .3f);
        Assert.That(Quaternion.Angle(_closed, _jaw.localRotation), Is.InRange(59.9f, 60.1f));
        Call(_boss, "TickJaw", .3f);
        Assert.That(Quaternion.Angle(_closed, _jaw.localRotation), Is.InRange(59.9f, 60.1f));
    }

    private void CheckClosed()
    {
        Assert.That(_weakPoint.gameObject.activeSelf, Is.False);
        Call(_boss, "TickJaw", .25f);
        Assert.That(Quaternion.Angle(_closed, _jaw.localRotation), Is.LessThan(.01f));
    }

    private static object Call(DestroyerBehavior target, string name, params object[] args) =>
        typeof(DestroyerBehavior).GetMethod(name, Private).Invoke(target, args);
}
