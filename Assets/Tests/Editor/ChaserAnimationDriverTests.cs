using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public sealed class ChaserAnimationDriverTests
{
    private readonly List<Object> _created = new();
    private Random.State _randomState;
    private int _pauseLocks;

    [SetUp]
    public void SetUp()
    {
        _randomState = Random.state;
        _pauseLocks = GameplayPause.LockCount;
        GameplayPause.Reset();
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = _created.Count - 1; i >= 0; i--)
            if (_created[i] != null) Object.DestroyImmediate(_created[i]);
        _created.Clear();
        Random.state = _randomState;
        GameplayPause.Reset();
        for (int i = 0; i < _pauseLocks; i++) GameplayPause.Push();
    }

    [TestCase(2f, 30f, 12f, 1.2f)]
    [TestCase(1.5f, 38f, 14f, 1.5f)]
    [TestCase(2f, 10f, 12f, 1.2f)]
    public void ChargeLane_UsesActualTimerAndCommittedDashEvenWhenPlayerSidesteps(
        float windup, float speed, float maxDistance, float radius)
    {
        Rig rig = CreateRig();
        Set(rig.Charger, "_chargeSeconds", windup);
        Set(rig.Charger, "_dashSpeed", speed);
        Set(rig.Charger, "_dashDuration", .5f);
        Set(rig.Charger, "_dashMaxDistance", maxDistance);
        Set(rig.Charger, "_contactRadius", radius);

        Vector3 origin = new(530f, 65f, 470f);
        rig.Root.transform.position = origin;
        Ground(origin + new Vector3(0f, -.25f, 5f), new Vector3(14f, .5f, 30f));
        Transform target = GiveChargerTarget(rig.Charger, origin + Vector3.forward * 3f);
        Physics.SyncTransforms();
        Invoke(rig.Charger, "TickChase");

        var lane = rig.Root.GetComponentInChildren<ChargerChargeLaneVfx>(true);
        Assert.That(lane, Is.Not.Null);
        var renderer = lane.GetComponent<MeshRenderer>();
        var material = new MaterialPropertyBlock();
        var mesh = lane.GetComponent<MeshFilter>().sharedMesh;
        float expectedDistance = Mathf.Min(maxDistance, Get<float>(rig.Charger, "_committedDashSpeed") * .5f);
        Assert.That(renderer.enabled, Is.True);
        Assert.That(mesh.bounds.min.x, Is.EqualTo(-radius).Within(.002f));
        Assert.That(mesh.bounds.max.x, Is.EqualTo(radius).Within(.002f));
        Assert.That(mesh.bounds.max.z, Is.EqualTo(expectedDistance + radius).Within(.002f));
        renderer.GetPropertyBlock(material);
        Assert.That(material.GetFloat("_Progress"), Is.Zero);

        target.position = origin + Vector3.right * 8f;
        Invoke(rig.Charger, "TickCharging", windup * .5f);
        renderer.GetPropertyBlock(material);
        Assert.That(material.GetFloat("_Progress"), Is.EqualTo(.5f).Within(.001f));
        Assert.That(rig.Root.transform.position, Is.EqualTo(origin));
        Invoke(rig.Charger, "TickCharging", windup * .5f);
        renderer.GetPropertyBlock(material);
        Assert.That(material.GetFloat("_Progress"), Is.EqualTo(1f));
        Assert.That(rig.Charger.CurrentPresentationPhase, Is.EqualTo(ChargerEnemyBehavior.PresentationPhase.Dashing));
        Assert.That(rig.Root.transform.position, Is.EqualTo(origin));
        Invoke(rig.Charger, "TickDashing", 1f); // Prove a long frame does not overshoot the warning.
        Assert.That(renderer.enabled, Is.False);
        Assert.That(rig.Root.transform.position.x, Is.EqualTo(origin.x));
        Assert.That(rig.Root.transform.position.z, Is.EqualTo(origin.z + expectedDistance).Within(.002f));
    }

    [Test]
    public void ElitePrefab_ProjectsChargeLaneBelowItsSpawnSeatedPivot()
    {
        Vector3 surface = new(530f, 65f, 470f);
        Ground(surface + new Vector3(0f, -.25f, 5f), new Vector3(14f, .5f, 30f));
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Chaser_Elite.prefab");
        Assert.That(prefab, Is.Not.Null);
        var elite = Track(Object.Instantiate(prefab, surface, Quaternion.identity));
        SpawnGroundUtility.SeatAboveSurface(elite.transform, surface, .02f);
        Physics.SyncTransforms();
        Assert.That(elite.transform.position.y - surface.y, Is.GreaterThan(2.5f),
            "The prefab must reproduce the old pivot-based ground probe miss.");

        var charger = elite.GetComponent<ChargerEnemyBehavior>();
        GiveChargerTarget(charger, surface + Vector3.forward * 3f);
        Invoke(charger, "TickChase");

        var lane = elite.GetComponentInChildren<ChargerChargeLaneVfx>(true);
        Assert.That(lane, Is.Not.Null);
        Assert.That(lane.GetComponent<MeshRenderer>().enabled, Is.True);
        var mesh = lane.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(mesh.triangles.Length, Is.GreaterThan(0));
        foreach (int index in mesh.triangles)
            Assert.That(lane.transform.TransformPoint(mesh.vertices[index]).y,
                Is.EqualTo(surface.y + .025f).Within(.001f));
    }

    [Test]
    public void ChargeLane_DoesNotProjectOntoLowerFloorAndIsClearedOnDespawn()
    {
        Rig rig = CreateRig();
        Vector3 origin = new(530f, 65f, 470f);
        rig.Root.transform.position = origin;
        Ground(origin + new Vector3(0f, -.25f, 0f), new Vector3(10f, .5f, 6f));
        Ground(origin + new Vector3(0f, -5f, 8f), new Vector3(18f, .5f, 30f));
        GiveChargerTarget(rig.Charger, origin + Vector3.forward * 2f);
        Physics.SyncTransforms();
        Invoke(rig.Charger, "TickChase");
        var lane = rig.Root.GetComponentInChildren<ChargerChargeLaneVfx>(true);
        var renderer = lane.GetComponent<MeshRenderer>();
        var mesh = lane.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(renderer.enabled, Is.True);
        Assert.That(mesh.triangles.Length, Is.GreaterThan(0));
        foreach (int index in mesh.triangles)
        {
            Vector3 world = lane.transform.TransformPoint(mesh.vertices[index]);
            Assert.That(world.y, Is.GreaterThan(65f));
            Assert.That(world.z, Is.LessThanOrEqualTo(origin.z + 3.01f));
        }
        rig.Charger.OnPoolDespawn();
        Assert.That(renderer.enabled, Is.False);
    }

    [Test]
    public void ChargeLane_ShowsOnANarrowSpawnerSurfaceAndKeepsTheWindupVisible()
    {
        var spawnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ZoneSpawner_Chaser.prefab");
        Assert.That(spawnerPrefab, Is.Not.Null);
        Vector3 origin = new(530f, 65f, 470f);
        var spawner = Track(Object.Instantiate(spawnerPrefab, origin, Quaternion.identity));
        foreach (Collider collider in spawner.GetComponentsInChildren<Collider>())
            collider.enabled = false;
        var deck = Track(new GameObject("Narrow raised spawner deck"));
        deck.transform.SetParent(spawner.transform, true);
        deck.transform.position = origin + new Vector3(0f, .4f, 0f);
        var support = deck.AddComponent<BoxCollider>();
        support.size = new Vector3(.9f, .5f, 4f);

        Rig rig = CreateRig();
        rig.Root.transform.position = origin;
        Ground(origin + new Vector3(0f, -5f, 8f), new Vector3(18f, .5f, 30f));
        GiveChargerTarget(rig.Charger, origin + Vector3.forward * 2f);
        Physics.SyncTransforms();
        Invoke(rig.Charger, "TickChase");

        var lane = rig.Root.GetComponentInChildren<ChargerChargeLaneVfx>(true);
        Assert.That(lane, Is.Not.Null);
        Assert.That(lane.GetComponent<MeshRenderer>().enabled, Is.True);
        Mesh mesh = lane.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = mesh.vertices;
        Vector2[] uv = mesh.uv;
        float last = 0f;
        foreach (int index in mesh.triangles)
        {
            Vector3 world = lane.transform.TransformPoint(vertices[index]);
            Assert.That(world.y, Is.EqualTo(support.bounds.max.y + .06f).Within(.001f));
            Assert.That(Mathf.Abs(world.x - origin.x), Is.LessThanOrEqualTo(.45f));
            Assert.That(world.z, Is.LessThanOrEqualTo(origin.z + 2f));
            last = Mathf.Max(last, uv[index].y);
        }
        Assert.That(last, Is.EqualTo(1f).Within(.001f));
    }


    private void Ground(Vector3 center, Vector3 size)
    {
        var tile = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        tile.transform.position = center;
        tile.transform.localScale = size;
    }

    private Transform GiveChargerTarget(ChargerEnemyBehavior charger, Vector3 point)
    {
        var target = Track(new GameObject("Charge lane target")).transform;
        target.position = point;
        typeof(EnemyBehaviorBase).GetField("_player", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(charger, target);
        return target;
    }

    [Test]
    public void Charge_PlaysAnticipationThenHoldsWithoutAdvancingGameplayTimer()
    {
        Rig rig = CreateRig();
        Set(rig.Charger, "_chargeSeconds", 2f);
        SetPhase(rig.Charger, "Charging", 2f);
        rig.Driver.TickPresentation(0.02f);
        AssertState(rig, "Charge");
        Assert.That(rig.Driver.PhaseNormalized, Is.Zero);

        Set(rig.Charger, "_stateTimer", 1.8f);
        rig.Driver.TickPresentation(0.02f);
        Assert.That(rig.Animator.GetFloat("ChargePhase"), Is.EqualTo(0.6f).Within(0.0001f));
        Set(rig.Charger, "_stateTimer", 0.9f);
        rig.Driver.TickPresentation(5f);
        Assert.That(rig.Animator.GetFloat("ChargePhase"), Is.EqualTo(1f));
        Assert.That(Get<float>(rig.Charger, "_stateTimer"), Is.EqualTo(0.9f));
        Assert.That(rig.Charger.CurrentPresentationPhase, Is.EqualTo(ChargerEnemyBehavior.PresentationPhase.Charging));
        Assert.That(rig.Root.transform.position, Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void Dash_FollowsEitherDistanceOrTimeLimitWithoutMovingTheRoot()
    {
        Rig rig = CreateRig();
        Set(rig.Charger, "_dashDuration", 0.5f);
        Set(rig.Charger, "_dashMaxDistance", 12f);
        SetPhase(rig.Charger, "Dashing", 0.4f);
        Set(rig.Charger, "_dashTravelled", 6f);
        rig.Driver.TickPresentation(0.02f);
        AssertState(rig, "Dash");
        Assert.That(rig.Animator.GetFloat("DashPhase"), Is.EqualTo(0.5f).Within(0.0001f));
        Set(rig.Charger, "_stateTimer", 0.05f);
        rig.Driver.TickPresentation(0.02f);
        Assert.That(rig.Animator.GetFloat("DashPhase"), Is.EqualTo(0.9f).Within(0.0001f));
        Assert.That(rig.Root.transform.position, Is.EqualTo(Vector3.zero));
        Assert.That(Get<float>(rig.Charger, "_dashTravelled"), Is.EqualTo(6f));
    }

    [Test]
    public void EarlyCrash_ImmediatelyEntersRecoveryWithoutRewindingOutgoingDash()
    {
        Rig rig = CreateRig();
        Set(rig.Driver, "_blendSeconds", 0.06f);
        SetPhase(rig.Charger, "Dashing", 0.4f);
        Set(rig.Charger, "_dashTravelled", 3f);
        Set(rig.Charger, "_pushForce", 0f);
        GameObject target = Track(new GameObject("Inert crash target"));
        // An already-dead target keeps this presentation test independent of global player effects.
        PlayerHealth playerHealth = target.AddComponent<PlayerHealth>();
        Set(playerHealth, "_currentHealth", 0);
        Set(rig.Charger, "_playerHealth", playerHealth);
        rig.Driver.TickPresentation(0.02f);
        float outgoingPhase = rig.Animator.GetFloat("DashPhase");

        Invoke(rig.Charger, "OnCrash");
        rig.Driver.TickPresentation(0.02f);

        Assert.That(rig.Driver.CurrentStateName, Is.EqualTo("Recover"));
        Assert.That(rig.Animator.GetFloat("RecoverPhase"), Is.Zero);
        Assert.That(rig.Animator.GetFloat("DashPhase"), Is.EqualTo(outgoingPhase));
        Assert.That(Get<float>(rig.Charger, "_stateTimer"), Is.EqualTo(0.6f));
        Set(rig.Charger, "_stateTimer", 0.3f);
        rig.Driver.TickPresentation(0.02f);
        Assert.That(rig.Animator.GetFloat("RecoverPhase"), Is.EqualTo(0.5f).Within(0.0001f));
    }

    [TestCase(1f)]
    [TestCase(2f)]
    public void Walk_UsesActualPlanarMovementAndInstanceScale(float scale)
    {
        Rig rig = CreateRig();
        rig.Root.transform.localScale = Vector3.one * scale;
        Set(rig.Driver, "_speedSmoothingSeconds", 0f);
        rig.Driver.OnPoolSpawn();
        rig.Driver.TickPresentation(0f);
        rig.Root.transform.position = new Vector3(2.125f * scale * 0.1f, 20f, 0f);
        rig.Driver.TickPresentation(0.1f);
        AssertState(rig, "Walk");
        Assert.That(rig.Animator.GetFloat("WalkSpeed"), Is.EqualTo(1f).Within(0.0001f));
        rig.Driver.TickPresentation(0.1f);
        AssertState(rig, "Idle");
        Assert.That(rig.Animator.GetFloat("WalkSpeed"), Is.Zero);
    }

    [Test]
    public void Overheat_UsesMeasuredSlowWalkEvenThoughGenericFollowerIsDisabled()
    {
        Rig rig = CreateRig();
        Set(rig.Driver, "_speedSmoothingSeconds", 0f);
        SetPhase(rig.Charger, "Overheat", 2f);
        rig.Follow.enabled = false;
        rig.Root.transform.position = Vector3.forward * 0.1f;
        rig.Driver.TickPresentation(0.1f);
        AssertState(rig, "Walk");
        Assert.That(rig.Driver.WalkPlaybackSpeed, Is.EqualTo(1f / 2.125f).Within(0.0001f));
        Assert.That(rig.Follow.enabled, Is.False);
    }

    [Test]
    public void DisabledTutorialBehavior_RemainsIdleAndNeverEnablesMovement()
    {
        Rig rig = CreateRig();
        SetPhase(rig.Charger, "Dashing", 0.25f);
        rig.Charger.enabled = false;
        rig.Follow.enabled = false;
        rig.Body.isKinematic = true;
        rig.Root.transform.position = Vector3.right * 5f;
        rig.Driver.TickPresentation(0.1f);
        AssertState(rig, "Idle");
        Assert.That(rig.Charger.enabled, Is.False);
        Assert.That(rig.Follow.enabled, Is.False);
        Assert.That(rig.Body.isKinematic, Is.True);
        Assert.That(rig.Root.transform.position, Is.EqualTo(Vector3.right * 5f));
    }

    [Test]
    public void EmergenceGate_HoldsNeutralUntilGameplayIsReady()
    {
        Rig rig = CreateRig();
        EnemyEmergence emergence = rig.Root.AddComponent<EnemyEmergence>();
        rig.Driver.OnPoolSpawn();
        SetPhase(rig.Charger, "Dashing", 0.25f);
        SetEnum(emergence, "_phase", "Emerging");
        rig.Driver.TickPresentation(0.02f);
        AssertState(rig, "Idle");
        SetEnum(emergence, "_phase", "Ready");
        rig.Driver.TickPresentation(0.02f);
        AssertState(rig, "Dash");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Dormancy_SuspendsEvaluationAndRestoresOnlyThePreviousAnimatorEnableState(bool originallyEnabled)
    {
        Rig rig = CreateRig();
        EnemyVerticalEngagement engagement = rig.Root.AddComponent<EnemyVerticalEngagement>();
        rig.Driver.OnPoolSpawn();
        rig.Animator.enabled = originallyEnabled;
        Set(engagement, "_dormant", true);
        rig.Driver.TickPresentation(0.1f);
        Assert.That(rig.Animator.enabled, Is.False);
        rig.Root.transform.position = Vector3.right * 100f;
        rig.Driver.TickPresentation(0.1f);
        Set(engagement, "_dormant", false);
        rig.Driver.TickPresentation(0.1f);
        Assert.That(rig.Animator.enabled, Is.EqualTo(originallyEnabled));
        Assert.That(rig.Driver.WalkPlaybackSpeed, Is.Zero, "Sleeping displacement must not produce a fast walk on wake.");
        Assert.That(rig.Charger.enabled, Is.True);
    }

    [Test]
    public void PoolReuse_ClearsAttackParametersAndVisualOffsetWithoutCountingSpawnTeleportAsWalking()
    {
        Rig rig = CreateRig();
        SetPhase(rig.Charger, "Recover", 0.3f);
        rig.Driver.TickPresentation(0.02f);
        rig.Animator.transform.localPosition += Vector3.right * 10f;
        rig.Animator.speed = 0.2f;
        rig.Driver.OnPoolDespawn();
        rig.Root.transform.position = Vector3.forward * 300f;
        SetPhase(rig.Charger, "Chase", 0f);
        rig.Driver.OnPoolSpawn();
        rig.Driver.TickPresentation(0.02f);
        AssertState(rig, "Idle");
        Assert.That(rig.Animator.transform.localPosition, Is.EqualTo(Vector3.up * 0.25f));
        Assert.That(rig.Animator.speed, Is.EqualTo(1f));
        Assert.That(rig.Animator.GetFloat("ChargePhase"), Is.Zero);
        Assert.That(rig.Animator.GetFloat("DashPhase"), Is.Zero);
        Assert.That(rig.Animator.GetFloat("RecoverPhase"), Is.Zero);
        Assert.That(rig.Animator.GetFloat("WalkSpeed"), Is.Zero);
        Assert.That(rig.Animator.applyRootMotion, Is.False);
    }

    [Test]
    public void Death_HoldsTheLastPoseForSnapshotInsteadOfStartingAnotherState()
    {
        Rig rig = CreateRig();
        SetPhase(rig.Charger, "Dashing", 0.25f);
        rig.Driver.TickPresentation(0.02f);
        AssertState(rig, "Dash");
        float phase = rig.Animator.GetFloat("DashPhase");
        Set(rig.Health, "_currentHealth", 0);
        SetPhase(rig.Charger, "Recover", 0.3f);
        rig.Driver.TickPresentation(0.02f);
        Assert.That(rig.Driver.CurrentStateName, Is.EqualTo("Dash"));
        Assert.That(rig.Animator.GetFloat("DashPhase"), Is.EqualTo(phase));
        Assert.That(rig.Animator.speed, Is.Zero);
        Assert.That(rig.Root.activeSelf, Is.True, "Presentation must not own gameplay despawn.");
    }

    private Rig CreateRig()
    {
        GameObject root = Track(new GameObject("Chaser presentation fixture"));
        root.SetActive(false);
        Rigidbody body = root.AddComponent<Rigidbody>();
        SimpleFollow follow = root.AddComponent<SimpleFollow>();
        ChargerEnemyBehavior charger = root.AddComponent<ChargerEnemyBehavior>();
        EnemyHealth health = root.AddComponent<EnemyHealth>();
        health.ApplyConfiguredMaxHealth(100);
        GameObject visual = new("Visual");
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = Vector3.up * 0.25f;
        GameObject bone = new("Bone");
        bone.transform.SetParent(visual.transform, false);
        Animator animator = visual.AddComponent<Animator>();
        AnimatorController controller = Track(new AnimatorController());
        foreach (string parameter in new[] { "WalkSpeed", "ChargePhase", "DashPhase", "RecoverPhase" })
            controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
        AnimatorStateMachine machine = Track(new AnimatorStateMachine());
        controller.AddLayer(new AnimatorControllerLayer { name = "Base Layer", defaultWeight = 1f, stateMachine = machine });
        foreach (string name in new[] { "Idle", "Walk", "Charge", "Dash", "Recover" })
        {
            AnimationClip clip = Track(new AnimationClip { name = name, frameRate = 30f });
            clip.SetCurve("Bone", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1f, name == "Idle" ? 0f : 1f));
            AnimatorState state = Track(machine.AddState(name));
            state.motion = clip;
            if (name == "Idle") machine.defaultState = state;
            else if (name == "Walk")
            {
                state.speedParameter = "WalkSpeed";
                state.speedParameterActive = true;
            }
            else
            {
                state.speed = 0f;
                state.timeParameter = name + "Phase";
                state.timeParameterActive = true;
            }
        }
        animator.runtimeAnimatorController = controller;
        ChaserAnimationDriver driver = root.AddComponent<ChaserAnimationDriver>();
        Set(driver, "_blendSeconds", 0f);
        root.SetActive(true);
        animator.Rebind();
        animator.Update(0f);
        Invoke(charger, "Awake");
        Invoke(charger, "OnEnable");
        driver.Configure(animator);
        driver.TickPresentation(0f);
        return new Rig { Root = root, Body = body, Follow = follow, Charger = charger, Health = health, Animator = animator, Driver = driver };
    }

    private static void AssertState(Rig rig, string expected)
    {
        rig.Animator.Update(0f);
        Assert.That(rig.Driver.CurrentStateName, Is.EqualTo(expected));
        Assert.That(rig.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash, Is.EqualTo(Animator.StringToHash(expected)));
    }

    private static void SetPhase(ChargerEnemyBehavior charger, string phase, float timer)
    {
        SetEnum(charger, "_state", phase);
        Set(charger, "_stateTimer", timer);
    }

    private static void SetEnum(object target, string field, string value)
    {
        FieldInfo info = Field(target, field);
        info.SetValue(target, Enum.Parse(info.FieldType, value));
    }

    private static FieldInfo Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
    private static void Set(object target, string name, object value) => Field(target, name).SetValue(target, value);
    private static T Get<T>(object target, string name) => (T)Field(target, name).GetValue(target);
    private static void Invoke(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    private T Track<T>(T value) where T : Object { _created.Add(value); return value; }

    private sealed class Rig
    {
        public GameObject Root;
        public Rigidbody Body;
        public SimpleFollow Follow;
        public ChargerEnemyBehavior Charger;
        public EnemyHealth Health;
        public Animator Animator;
        public ChaserAnimationDriver Driver;
    }
}
