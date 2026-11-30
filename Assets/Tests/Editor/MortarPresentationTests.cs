using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class MortarPresentationTests
{
    private const string ProfilePath = "Assets/ScriptableObjects/WeaponPresentation/MortarPresentation.asset";

    private sealed class RecordingPresentationSink : IWeaponPresentationSink
    {
        public readonly List<WeaponPresentationCue> Cues = new();

        public void Emit(in WeaponPresentationContext context) => Cues.Add(context.Cue);
        public WeaponPresentationLoopHandle BeginLoop(in WeaponPresentationContext context) => default;
        public void UpdateLoop(WeaponPresentationLoopHandle handle, in WeaponPresentationContext context) { }
        public void EndLoop(WeaponPresentationLoopHandle handle, in WeaponPresentationContext context) { }
    }

    [Test]
    public void ProductionMortar_ReferencesCompleteAuthoredProfile()
    {
        WeaponData production = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        WeaponData sandbox = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Scripts/Weapon/Testing/SO/Sandbox_Mortar.asset");
        Assert.That(production, Is.Not.Null);
        Assert.That(sandbox, Is.Not.Null);
        Assert.That(production.PresentationProfile, Is.Not.Null);
        Assert.That(sandbox.PresentationProfile, Is.SameAs(production.PresentationProfile));
        Assert.That(production.PresentationProfile.WeaponType, Is.EqualTo(WeaponType.Mortar));
        Assert.That(production.PresentationProfile.HasDuplicateCues, Is.False);

        WeaponPresentationCue[] required =
        {
            WeaponPresentationCue.MortarAutomaticLaunch,
            WeaponPresentationCue.MortarManualLaunch,
            WeaponPresentationCue.MortarActiveBarrage,
            WeaponPresentationCue.MortarImpact,
            WeaponPresentationCue.MortarGrapeshotAirburst,
            WeaponPresentationCue.MortarGrapeshotImpact,
            WeaponPresentationCue.MortarMultiChargedImpact,
            WeaponPresentationCue.MortarMultiChargedRepeat
        };
        for (int i = 0; i < required.Length; i++)
            Assert.That(production.PresentationProfile.TryGetCueData(required[i], out _), Is.True, required[i].ToString());
    }

    [Test]
    public void AuthoredShell_ReplacesRuntimeSphereAndFullTrajectoryLine()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        GameObject prefab = profile.Mortar.ShellPrefab;
        Assert.That(prefab, Is.Not.Null);
        Assert.That(prefab.GetComponent<MortarShellImpact>(), Is.Not.Null);
        MortarShellVfx vfx = prefab.GetComponent<MortarShellVfx>();
        Assert.That(vfx, Is.Not.Null);
        Assert.That(vfx.ShellRendererCount, Is.GreaterThanOrEqualTo(2));
        Assert.That(vfx.HasLandingIndicator, Is.True);
        Assert.That(profile.Mortar.LandingIndicatorPrefab, Is.Not.Null);
        Assert.That(profile.Mortar.LandingIndicatorPrefab.GetComponent<MortarLandingIndicatorVfx>(), Is.Not.Null);
        Assert.That(prefab.GetComponent<LineRenderer>(), Is.Null, "Production shells must not expose the complete debug trajectory.");
        Assert.That(prefab.GetComponentsInChildren<TrailRenderer>(true), Has.Length.EqualTo(1));
        Assert.That(profile.Mortar.ShellPrewarmCount, Is.GreaterThanOrEqualTo(16));
        Assert.That(profile.Mortar.ShellPoolCapacity, Is.GreaterThanOrEqualTo(64));
    }

    [Test]
    public void ManualLandingPrediction_CommunicatesRadiusTravelTimeAndUpgradePath()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        GameObject instance = null;
        try
        {
            instance = Object.Instantiate(profile.Mortar.LandingIndicatorPrefab);
            MortarLandingIndicatorVfx marker = instance.GetComponent<MortarLandingIndicatorVfx>();
            marker.Configure(new Vector3(3f, 0.04f, 5f), Vector3.up, 2.9f, 0.55f, WeaponUpgradePath.PathB);
            Assert.That(marker.BlastRadius, Is.EqualTo(2.9f).Within(0.001f));
            Assert.That(marker.TravelTime, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(marker.CurrentPath, Is.EqualTo(WeaponUpgradePath.PathB));
            Assert.That(Vector3.Distance(instance.transform.position, new Vector3(3f, 0.04f, 5f)), Is.LessThan(0.0001f));
        }
        finally
        {
            if (instance != null)
                Object.DestroyImmediate(instance);
        }
    }

    [Test]
    public void ManualLandingTargeter_UsesProvidedSlopeNormal()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        GameObject instance = null;
        try
        {
            instance = Object.Instantiate(profile.Mortar.LandingIndicatorPrefab);
            MortarLandingIndicatorVfx marker = instance.GetComponent<MortarLandingIndicatorVfx>();
            Vector3 normal = new Vector3(-0.35f, 0.82f, 0.45f).normalized;
            marker.Configure(Vector3.one, normal, 2.9f, 0.55f, WeaponUpgradePath.None);
            Assert.That(Vector3.Dot(instance.transform.up, normal), Is.GreaterThan(0.999f));
        }
        finally
        {
            if (instance != null)
                Object.DestroyImmediate(instance);
        }
    }

    [Test]
    public void LandingIndicator_RemainsAtWorldImpactWhenShellMoves()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        MortarShellImpact shell = null;
        GameObject floor = null;
        try
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(2f, -0.05f, 1f);
            floor.transform.localScale = new Vector3(20f, 0.1f, 20f);
            Physics.SyncTransforms();
            Vector3 target = new(4f, 0f, 2f);
            shell = LaunchAuthored(profile, target, MortarUpgradePayload.None, null, default);
            MortarShellVfx vfx = shell.GetComponent<MortarShellVfx>();
            Assert.That(shell.HasPredictedPresentationCollision, Is.True);
            Assert.That(vfx.LandingIndicatorVisible, Is.True);
            Vector3 before = vfx.LandingIndicatorPosition;
            shell.transform.position = new Vector3(100f, 20f, -50f);
            Invoke(vfx, "LateUpdate");
            Assert.That(Vector3.Distance(vfx.LandingIndicatorPosition, before), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(before, shell.PredictedPresentationCollisionPoint + Vector3.up * 0.035f), Is.LessThan(0.001f));
        }
        finally
        {
            if (shell != null)
                Object.DestroyImmediate(shell.gameObject);
            if (floor != null)
                Object.DestroyImmediate(floor);
        }
    }

    [TestCase("enemy", 0f)]
    [TestCase("dynamic", 0f)]
    [TestCase("station", 15f)]
    public void FiredShellIndicator_ProjectsUnderModelsWithoutChangingCollision(string modelKind, float slope)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Vector3 anchor = new(6000f, 100f, 6000f);
        GameObject floor = null, model = null;
        MortarShellImpact shell = null;
        try
        {
            floor = CreateMarkerSupport(anchor, slope);
            model = CreateMarkerObstruction(anchor, modelKind);
            Physics.SyncTransforms();
            shell = LaunchManualMarkerShell(profile, anchor, MortarUpgradePayload.None);
            MortarShellVfx vfx = shell.GetComponent<MortarShellVfx>();

            Assert.That(shell.HasPredictedPresentationCollision, Is.True);
            Assert.That(shell.PredictedPresentationCollisionPoint.y, Is.GreaterThan(anchor.y + .5f),
                "Physical prediction must still hit the model above the floor.");
            AssertGroundedShellIndicator(vfx, floor.GetComponent<Collider>(), model.GetComponent<Collider>());
            vfx.UpdateFlight(Vector3.forward, .5f);
            AssertGroundedShellIndicator(vfx, floor.GetComponent<Collider>(), model.GetComponent<Collider>());

            AdvanceShellToImpact(shell);
            Assert.That(GetField<Collider>(shell, "_impactCollider"), Is.SameAs(model.GetComponent<Collider>()));
            Assert.That(GetField<Vector3>(shell, "_target").y, Is.GreaterThan(anchor.y + .5f),
                "The visual ground projection must not relocate the physical explosion.");
        }
        finally
        {
            if (shell != null) Object.DestroyImmediate(shell.gameObject);
            if (model != null) Object.DestroyImmediate(model);
            if (floor != null) Object.DestroyImmediate(floor);
        }
    }

    [Test]
    public void RepeatedShellIndicator_StaysGroundedAndCannotReappearAfterPooledVoidLaunch()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Vector3 anchor = new(6100f, 100f, 6100f);
        MortarUpgradePayload payload = new(false, 0, 0f, 0f, 3, 1f);
        GameObject floor = null, model = null;
        MortarShellImpact shell = null;
        try
        {
            floor = CreateMarkerSupport(anchor, 0f);
            model = CreateMarkerObstruction(anchor, "dynamic");
            Physics.SyncTransforms();
            shell = LaunchManualMarkerShell(profile, anchor, payload);
            MortarShellVfx vfx = shell.GetComponent<MortarShellVfx>();
            AdvanceShellToImpact(shell);
            Assert.That(GetField<Collider>(shell, "_impactCollider"), Is.SameAs(model.GetComponent<Collider>()));
            AssertGroundedShellIndicator(vfx, floor.GetComponent<Collider>(), model.GetComponent<Collider>());
            vfx.UpdateRepeatCountdown(.5f);
            Invoke(shell, "Tick", 1.01f);
            AssertGroundedShellIndicator(vfx, floor.GetComponent<Collider>(), model.GetComponent<Collider>());

            Invoke(shell, "ReleaseShell");
            Assert.That(vfx.LandingIndicatorVisible, Is.False);
            floor.SetActive(false);
            Physics.SyncTransforms();
            MortarShellImpact pooled = shell;
            shell = LaunchManualMarkerShell(profile, anchor, payload);
            Assert.That(shell, Is.SameAs(pooled));
            vfx = shell.GetComponent<MortarShellVfx>();
            Assert.That(shell.HasPredictedPresentationCollision, Is.True,
                "A model still blocks the shot even when no valid ground exists beneath it.");
            Assert.That(vfx.LandingIndicatorVisible, Is.False);
            AdvanceShellToImpact(shell);
            Assert.That(GetField<Collider>(shell, "_impactCollider"), Is.SameAs(model.GetComponent<Collider>()));
            Assert.That(vfx.LandingIndicatorVisible, Is.False, "Impact/countdown must not revive a marker over void.");
            vfx.UpdateRepeatCountdown(.5f);
            Invoke(shell, "Tick", 1.01f);
            Assert.That(vfx.LandingIndicatorVisible, Is.False, "Repeat pulses must preserve the missing-ground state.");
        }
        finally
        {
            if (shell != null) Object.DestroyImmediate(shell.gameObject);
            if (model != null) Object.DestroyImmediate(model);
            if (floor != null) Object.DestroyImmediate(floor);
        }
    }

    [Test]
    public void ShellLandingCountdown_RemainsAlignedToResolvedSurface()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        GameObject instance = null;
        try
        {
            instance = Object.Instantiate(profile.Mortar.ShellPrefab);
            MortarShellVfx vfx = instance.GetComponent<MortarShellVfx>();
            vfx.Configure(
                MortarShellVisualStyle.Base,
                Vector3.zero,
                Vector3.up,
                3f,
                0.5f,
                0.5f,
                true,
                true);

            Transform countdownRing = GetField<Transform>(vfx, "_countdownRing");
            Quaternion expectedRotation = countdownRing.localRotation;
            countdownRing.localRotation *= Quaternion.Euler(0f, 67f, 0f);

            vfx.UpdateFlight(Vector3.forward, 0.5f);

            Assert.That(Quaternion.Angle(countdownRing.localRotation, expectedRotation), Is.LessThan(0.001f));
        }
        finally
        {
            if (instance != null)
                Object.DestroyImmediate(instance);
        }
    }

    [Test]
    public void LandingIndicator_StaysHiddenWhenTrajectoryHasNoMapCollision()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        MortarShellImpact shell = null;
        try
        {
            shell = LaunchAuthored(profile, new Vector3(4f, 8f, 2f), MortarUpgradePayload.None, null, default);
            MortarShellVfx vfx = shell.GetComponent<MortarShellVfx>();
            Assert.That(shell.HasPredictedPresentationCollision, Is.False);
            Assert.That(vfx.LandingIndicatorVisible, Is.False);
        }
        finally
        {
            if (shell != null)
                Object.DestroyImmediate(shell.gameObject);
        }
    }

    [Test]
    public void ShellWithoutCollision_ReleasesWithoutLandingOrImpactEffect()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        WeaponInstance runtime = new() { Data = data, Level = 1 };
        WeaponFeedbackContext feedback = new(
            runtime,
            WeaponFeedbackMode.Manual,
            0.5f,
            Vector3.up * 2f,
            Vector3.forward,
            explosionRadius: 2f);
        RecordingPresentationSink sink = new();
        MortarShellImpact shell = null;
        try
        {
            shell = LaunchAuthored(profile, new Vector3(4f, 8f, 2f), MortarUpgradePayload.None, sink, feedback);
            Invoke(shell, "Tick", 10f);

            Assert.That(shell.gameObject.activeSelf, Is.False);
            Assert.That(sink.Cues, Is.Empty);
        }
        finally
        {
            if (shell != null)
                Object.DestroyImmediate(shell.gameObject);
        }
    }

    [Test]
    public void AuthoredShellPool_ReusesReleasedShellInstance()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        MortarShellImpact first = null;
        MortarShellImpact second = null;
        try
        {
            first = LaunchAuthored(profile, Vector3.forward * 3f, MortarUpgradePayload.None, null, default);
            Invoke(first, "Detonate", Vector3.forward * 3f);
            Assert.That(first.gameObject.activeSelf, Is.False);

            second = LaunchAuthored(profile, Vector3.forward * 5f, MortarUpgradePayload.None, null, default);
            Assert.That(second, Is.SameAs(first));
            Assert.That(second.gameObject.activeSelf, Is.True);
        }
        finally
        {
            if (second != null)
                Object.DestroyImmediate(second.gameObject);
            else if (first != null)
                Object.DestroyImmediate(first.gameObject);
        }
    }

    [Test]
    public void MultiChargedShell_EmitsPresentationForEveryDamagePulse()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        WeaponInstance runtime = new() { Data = data, Level = 6, SelectedPath = WeaponUpgradePath.PathB };
        WeaponFeedbackContext feedback = new(runtime, WeaponFeedbackMode.Manual, 0.5f, Vector3.up * 2f, Vector3.down, explosionRadius: 2f);
        RecordingPresentationSink sink = new();
        MortarShellImpact shell = null;
        try
        {
            MortarUpgradePayload payload = new(false, 0, 0f, 0f, 3, 2f);
            shell = LaunchAuthored(profile, Vector3.zero, payload, sink, feedback);
            Invoke(shell, "Detonate", Vector3.zero);
            SetField(shell, "_repeatExplosionTimer", 0f);
            Invoke(shell, "Update");
            SetField(shell, "_repeatExplosionTimer", 0f);
            Invoke(shell, "Update");

            Assert.That(sink.Cues, Is.EqualTo(new[]
            {
                WeaponPresentationCue.MortarMultiChargedImpact,
                WeaponPresentationCue.MortarMultiChargedRepeat,
                WeaponPresentationCue.MortarMultiChargedRepeat
            }));
        }
        finally
        {
            if (shell != null)
                Object.DestroyImmediate(shell.gameObject);
        }
    }

    [Test]
    public void ImpactPrefabs_SeparateBaseAirburstChildAndChargedGrammar()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        AssertCueStyle(profile, WeaponPresentationCue.MortarImpact, MortarCueStyle.Impact, 3);
        AssertCueStyle(profile, WeaponPresentationCue.MortarGrapeshotAirburst, MortarCueStyle.GrapeshotAirburst, 1);
        AssertCueStyle(profile, WeaponPresentationCue.MortarGrapeshotImpact, MortarCueStyle.GrapeshotImpact, 2);
        Assert.That(profile.TryGetCueData(WeaponPresentationCue.MortarGrapeshotImpact, out WeaponPresentationCueData grapeshotImpact), Is.True);
        Assert.That(grapeshotImpact.EssentialGameplayCue, Is.True, "Every damaging submunition must retain a visible impact confirmation.");
        AssertCueStyle(profile, WeaponPresentationCue.MortarMultiChargedImpact, MortarCueStyle.MultiChargedImpact, 3);
        AssertCueStyle(profile, WeaponPresentationCue.MortarMultiChargedRepeat, MortarCueStyle.MultiChargedRepeat, 3);
    }

    [Test]
    public void ActiveBarrageWarning_KeepsFeedbackCueWithoutDecorativeRain()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile.TryGetCueData(WeaponPresentationCue.MortarActiveBarrage, out WeaponPresentationCueData data), Is.True);
        Assert.That(data.VfxPrefab, Is.Null);
        AssertResolved(profile, WeaponFeedbackMode.Active, WeaponPresentationCue.MortarActiveBarrage);
    }

    [Test]
    public void PresentationSurface_UsesLargeSlopePointAndNormal()
    {
        GameObject slope = null;
        try
        {
            slope = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slope.transform.position = Vector3.zero;
            slope.transform.localScale = new Vector3(20f, 0.5f, 20f);
            slope.transform.rotation = Quaternion.Euler(0f, 0f, 24f);
            Physics.SyncTransforms();

            Assert.That(Physics.Raycast(new Vector3(0f, 8f, 0f), Vector3.down, out RaycastHit hit, 20f), Is.True);
            RaycastHit[] supportHits = new RaycastHit[16];
            MortarPresentationSurface.Resolve(hit, 2f, null, supportHits, out Vector3 position, out Vector3 normal);

            Assert.That(Vector3.Distance(position, hit.point), Is.LessThan(0.0001f));
            Assert.That(Vector3.Dot(normal, hit.normal.normalized), Is.GreaterThan(0.999f));
            Assert.That(Vector3.Angle(normal, Vector3.up), Is.GreaterThan(10f));
        }
        finally
        {
            if (slope != null)
                Object.DestroyImmediate(slope);
        }
    }

    [Test]
    public void PresentationSurface_DoesNotRotateWhenSlopeCoversMinorityOfArea()
    {
        GameObject floor = null;
        GameObject ramp = null;
        try
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(24f, 0.2f, 24f);
            ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.transform.position = new Vector3(0f, 0.35f, 0f);
            ramp.transform.localScale = new Vector3(2.4f, 0.3f, 2.4f);
            ramp.transform.rotation = Quaternion.Euler(0f, 0f, 24f);
            Physics.SyncTransforms();

            Assert.That(Physics.Raycast(new Vector3(0f, 5f, 0f), Vector3.down, out RaycastHit hit, 10f), Is.True);
            Assert.That(hit.collider, Is.EqualTo(ramp.GetComponent<Collider>()));
            Assert.That(Vector3.Angle(hit.normal, Vector3.up), Is.GreaterThan(10f));
            RaycastHit[] supportHits = new RaycastHit[16];
            MortarPresentationSurface.Resolve(hit, 3f, null, supportHits, out Vector3 position, out Vector3 normal);

            Assert.That(Vector3.Dot(normal, Vector3.up), Is.GreaterThan(0.999f));
            Assert.That(position.y, Is.EqualTo(0f).Within(0.02f));
            Assert.That(position.x, Is.EqualTo(hit.point.x).Within(0.001f));
            Assert.That(position.z, Is.EqualTo(hit.point.z).Within(0.001f));
        }
        finally
        {
            if (ramp != null)
                Object.DestroyImmediate(ramp);
            if (floor != null)
                Object.DestroyImmediate(floor);
        }
    }

    [Test]
    public void PresentationSurface_AnchorsSmallStoneEffectsToSupportingGround()
    {
        GameObject floor = null;
        GameObject stone = null;
        try
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(20f, 0.2f, 20f);
            stone = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stone.transform.position = new Vector3(0f, 0.3f, 0f);
            stone.transform.localScale = Vector3.one * 0.6f;
            Physics.SyncTransforms();

            Assert.That(Physics.Raycast(new Vector3(0f, 3f, 0f), Vector3.down, out RaycastHit hit, 10f), Is.True);
            Assert.That(hit.collider, Is.EqualTo(stone.GetComponent<Collider>()));
            RaycastHit[] supportHits = new RaycastHit[16];
            MortarPresentationSurface.Resolve(hit, 2f, null, supportHits, out Vector3 position, out Vector3 normal);

            Assert.That(position.y, Is.EqualTo(0f).Within(0.002f));
            Assert.That(Vector3.Dot(normal, Vector3.up), Is.GreaterThan(0.999f));
        }
        finally
        {
            if (stone != null)
                Object.DestroyImmediate(stone);
            if (floor != null)
                Object.DestroyImmediate(floor);
        }
    }

    [Test]
    public void Profile_RoutesAutomaticManualAndActiveLaunches()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        AssertResolved(profile, WeaponFeedbackMode.Automatic, WeaponPresentationCue.MortarAutomaticLaunch);
        AssertResolved(profile, WeaponFeedbackMode.Manual, WeaponPresentationCue.MortarManualLaunch);
        AssertResolved(profile, WeaponFeedbackMode.Active, WeaponPresentationCue.MortarActiveBarrage);
    }

    [Test]
    public void ActiveBarrageWarning_RequiresPredictedMapCollision()
    {
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        GameObject owner = new("Mortar Active Prediction Owner");
        GameObject floor = null;
        try
        {
            MortarWeapon weapon = new(null, null, owner.transform);
            WeaponInstance runtime = new() { Data = data, Level = 1, State = WeaponState.Manual };
            weapon.Setup(runtime, owner.transform, null, null);
            MethodInfo method = typeof(MortarWeapon).GetMethod(
                "TryGetActiveBarrageCollision",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            object[] noMapArguments = { new Vector3(0f, 8f, 4f), data.Mortar, null };
            Assert.That((bool)method.Invoke(weapon, noMapArguments), Is.False);

            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.05f, 4f);
            floor.transform.localScale = new Vector3(20f, 0.1f, 20f);
            Physics.SyncTransforms();
            object[] mapArguments = { new Vector3(0f, 8f, 4f), data.Mortar, null };
            Assert.That((bool)method.Invoke(weapon, mapArguments), Is.True);
            RaycastHit hit = (RaycastHit)mapArguments[2];
            Assert.That(hit.collider, Is.EqualTo(floor.GetComponent<Collider>()));
        }
        finally
        {
            if (floor != null)
                Object.DestroyImmediate(floor);
            Object.DestroyImmediate(owner);
        }
    }

    [Test]
    public void ActiveBarrage_WithoutTargeterGroundDoesNotSpendOrStartCooldown()
    {
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        GameObject owner = new("Mortar Active Surface Owner");
        try
        {
            MortarWeapon weapon = new(null, null, owner.transform);
            WeaponInstance runtime = new() { Data = data, Level = 1, State = WeaponState.Manual, CurrentAmmo = 100f };
            owner.transform.position = new Vector3(0f, 1000f, 0f);
            weapon.Setup(runtime, owner.transform, null, null);

            Assert.That(weapon.TryGetManualTerrainImpact(Vector3.forward, out _), Is.False);
            weapon.UseActiveAbility(Vector3.forward);
            Assert.That(runtime.CurrentAmmo, Is.EqualTo(100f));
            Assert.That(runtime.AbilityCooldownTimer, Is.Zero);
            Assert.That(Object.FindObjectsByType<MortarShellImpact>(FindObjectsSortMode.None), Is.Empty);
        }
        finally { Object.DestroyImmediate(owner); }
    }

    [Test]
    public void ActiveBarrage_UsesAuthoredSubVolleySequencesUntilEveryShellReleases()
    {
        WeaponData source = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        WeaponData data = Object.Instantiate(source);
        WeaponPresentationProfile profile = ScriptableObject.CreateInstance<WeaponPresentationProfile>();
        GameObject owner = new("Mortar Sequence Owner");
        GameObject floor = null;
        MortarShellImpact[] shells = null;
        DamageFeedbackSequenceRuntime.Configure(64, 10f);
        try
        {
            profile.Mortar.DamageFeedbackSubVolleyShellCount = 2;
            data.PresentationProfile = profile;
            WeaponInstance runtime = new()
            {
                Data = data,
                Level = 1,
                State = WeaponState.Manual,
                CurrentAmmo = 100f
            };
            MortarWeapon weapon = new(null, null, owner.transform);
            weapon.Setup(runtime, owner.transform, null, null);

            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            owner.transform.position = Vector3.up;
            floor.name = "Mortar Sequence Floor";
            floor.transform.position = new Vector3(0f, -0.5f, data.BaseRange);
            floor.transform.localScale = new Vector3(100f, 1f, 100f);
            Physics.SyncTransforms();

            weapon.UseActiveAbility(Vector3.forward);

            shells = Object.FindObjectsByType<MortarShellImpact>(FindObjectsSortMode.None);
            Assert.That(shells, Has.Length.EqualTo(5));
            System.Array.Sort(shells, (left, right) =>
                GetField<float>(left, "_travelTime").CompareTo(GetField<float>(right, "_travelTime")));
            int[] sequenceIds = new int[shells.Length];
            for (int i = 0; i < shells.Length; i++)
            {
                sequenceIds[i] = GetField<WeaponDamageContext>(shells[i], "_weaponDamageContext").ActionSequenceId;
                Assert.That(sequenceIds[i], Is.GreaterThan(0));
                Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceIds[i]), Is.False);
            }

            Assert.That(sequenceIds[1], Is.EqualTo(sequenceIds[0]));
            Assert.That(sequenceIds[2], Is.Not.EqualTo(sequenceIds[0]));
            Assert.That(sequenceIds[3], Is.EqualTo(sequenceIds[2]));
            Assert.That(sequenceIds[4], Is.Not.EqualTo(sequenceIds[3]));

            Invoke(shells[0], "ReleaseShell");
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceIds[0]), Is.False);
            Invoke(shells[1], "ReleaseShell");
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceIds[0]), Is.True);

            Invoke(shells[2], "ReleaseShell");
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceIds[2]), Is.False);
            Invoke(shells[3], "ReleaseShell");
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceIds[2]), Is.True);

            Invoke(shells[4], "ReleaseShell");
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceIds[4]), Is.True);
        }
        finally
        {
            if (shells != null)
            {
                for (int i = 0; i < shells.Length; i++)
                    if (shells[i] != null)
                        Object.DestroyImmediate(shells[i].gameObject);
            }
            if (floor != null)
                Object.DestroyImmediate(floor);
            Object.DestroyImmediate(owner);
            Object.DestroyImmediate(data);
            Object.DestroyImmediate(profile);
            DamageFeedbackSequenceRuntime.Configure(64, 1.25f);
        }
    }

    [Test]
    public void GrapeshotChildren_InheritShellSequenceAndOwnContributorCompletion()
    {
        const int grapeshotCount = 2;
        MortarShellImpact parent = null;
        MortarShellImpact[] children = null;
        DamageFeedbackSequenceRuntime.Configure(16, 10f);
        int sequenceId = DamageFeedbackSequenceRuntime.BeginSequence(
            DamageFeedbackKind.Explosion,
            1 + grapeshotCount);
        try
        {
            WeaponDamageContext damageContext = default(WeaponDamageContext).WithFeedbackMetadata(
                sequenceId,
                DamageFeedbackKind.Explosion);
            WeaponFeedbackContext feedback = new(
                null,
                WeaponFeedbackMode.Manual,
                0f,
                Vector3.zero,
                Vector3.forward,
                actionSequenceId: sequenceId,
                damageKind: DamageFeedbackKind.Explosion);
            parent = MortarShellImpact.LaunchAuthored(
                Vector3.zero,
                Vector3.forward * 4f,
                1f,
                0f,
                20,
                2f,
                0f,
                0f,
                0.2f,
                null,
                new MortarUpgradePayload(true, grapeshotCount, 70f, 0.5f, 1, 0f),
                useGrapeshotVfx: true,
                damageContext,
                null,
                0,
                true,
                true,
                null,
                feedback,
                completesSequenceContributor: true);
            DamageFeedbackSequenceRuntime.CompleteSequence(sequenceId);

            Invoke(parent, "Detonate", Vector3.up * 2f);

            children = Object.FindObjectsByType<MortarShellImpact>(FindObjectsSortMode.None);
            Assert.That(children, Has.Length.EqualTo(grapeshotCount));
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceId), Is.False,
                "The airburst parent must not close the sequence before its descendants finish.");
            for (int i = 0; i < children.Length; i++)
            {
                WeaponDamageContext childContext = GetField<WeaponDamageContext>(children[i], "_weaponDamageContext");
                WeaponFeedbackContext childFeedback = GetField<WeaponFeedbackContext>(children[i], "_feedbackTemplate");
                Assert.That(childContext.ActionSequenceId, Is.EqualTo(sequenceId));
                Assert.That(childContext.DamageKind, Is.EqualTo(DamageFeedbackKind.Fragment));
                Assert.That(childFeedback.ActionSequenceId, Is.EqualTo(sequenceId));
                Assert.That(GetField<bool>(children[i], "_completesDamageSequenceContributor"), Is.True);
            }

            Invoke(children[0], "ReleaseShell");
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceId), Is.False);
            Invoke(children[1], "ReleaseShell");
            Assert.That(DamageFeedbackSequenceRuntime.IsComplete(sequenceId), Is.True);
        }
        finally
        {
            if (parent != null)
                Object.DestroyImmediate(parent.gameObject);
            if (children != null)
            {
                for (int i = 0; i < children.Length; i++)
                    if (children[i] != null)
                        Object.DestroyImmediate(children[i].gameObject);
            }
            foreach (WeaponUpgradeVfx vfx in Object.FindObjectsByType<WeaponUpgradeVfx>(FindObjectsSortMode.None))
                Object.DestroyImmediate(vfx.gameObject);
            DamageFeedbackSequenceRuntime.Configure(64, 1.25f);
        }
    }

    private static GameObject CreateMarkerSupport(Vector3 anchor, float slope)
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.rotation = Quaternion.Euler(0f, 0f, slope);
        floor.transform.position = anchor - floor.transform.up * .1f;
        floor.transform.localScale = new Vector3(24f, .2f, 24f);
        floor.AddComponent<Rigidbody>().isKinematic = true;
        return floor;
    }

    private static GameObject CreateMarkerObstruction(Vector3 anchor, string kind)
    {
        GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cube);
        model.transform.position = anchor + Vector3.up;
        model.transform.localScale = Vector3.one * 2f;
        if (kind == "enemy")
        {
            model.layer = LayerMask.NameToLayer("Enemy");
            model.AddComponent<MortarPresentationTestDamageable>();
        }
        else if (kind == "dynamic")
            model.AddComponent<Rigidbody>().useGravity = false;
        else
            model.AddComponent<CraftingStation>();
        return model;
    }

    private static MortarShellImpact LaunchManualMarkerShell(
        WeaponPresentationProfile profile, Vector3 anchor, MortarUpgradePayload payload)
    {
        Vector3 start = anchor + new Vector3(0f, 2f, -8f);
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        WeaponInstance weapon = new() { Data = data, Level = 1 };
        WeaponFeedbackContext feedback = new(weapon, WeaponFeedbackMode.Manual, .5f,
            start, Vector3.forward, explosionRadius: 2f);
        return MortarShellImpact.LaunchAuthored(
            start, anchor, .5f, 2f, 10, 2f, .5f, 0f, .12f, null, payload, false, default,
            profile.Mortar.ShellPrefab, profile.Mortar.ShellPoolCapacity,
            true, true, new RecordingPresentationSink(), feedback,
            manualTargeting: true, manualLandingNormal: Vector3.up);
    }

    private static void AdvanceShellToImpact(MortarShellImpact shell)
    {
        for (int i = 0; i < 120 && !GetField<bool>(shell, "_detonated"); i++)
            Invoke(shell, "Tick", .01f);
        Assert.That(GetField<bool>(shell, "_detonated"), Is.True, "The actual flight must reach the obstruction.");
    }

    private static void AssertGroundedShellIndicator(MortarShellVfx vfx, Collider floor, Collider model)
    {
        Assert.That(vfx.LandingIndicatorVisible, Is.True);
        Vector3 normal = floor.transform.up;
        Assert.That(floor.Raycast(new Ray(vfx.LandingIndicatorPosition + normal, -normal),
            out RaycastHit anchorHit, 2f), Is.True);
        Assert.That(Vector3.Dot(vfx.LandingIndicatorPosition - anchorHit.point, normal),
            Is.EqualTo(.035f).Within(.003f));
        int renderedIndices = 0, underModel = 0;
        float maximumRadius = 0f;
        foreach (Renderer renderer in GetField<Renderer[]>(vfx, "_indicatorRenderers"))
        {
            if (renderer == null || !renderer.gameObject.activeInHierarchy) continue;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            Mesh mesh = filter.sharedMesh;
            Vector3[] vertices = mesh.vertices;
            foreach (int index in mesh.triangles)
            {
                Vector3 world = filter.transform.TransformPoint(vertices[index]);
                Assert.That(floor.Raycast(new Ray(world + normal, -normal), out RaycastHit hit, 2f), Is.True);
                Assert.That(Vector3.Dot(world - hit.point, normal), Is.EqualTo(.035f).Within(.003f),
                    "Every rendered marker vertex must lie on the floor, including beneath the model.");
                maximumRadius = Mathf.Max(maximumRadius,
                    Vector3.ProjectOnPlane(world - vfx.LandingIndicatorPosition, normal).magnitude);
                Bounds bounds = model.bounds;
                if (world.x > bounds.min.x + .02f && world.x < bounds.max.x - .02f
                    && world.z > bounds.min.z + .02f && world.z < bounds.max.z - .02f) underModel++;
                renderedIndices++;
            }
        }
        Assert.That(renderedIndices, Is.GreaterThan(24), "Grounded marker geometry must remain visible.");
        Assert.That(underModel, Is.GreaterThan(0), "The model must occlude ground geometry, not remove it.");
        Assert.That(maximumRadius, Is.GreaterThan(1.5f), "The impact ring must extend visibly around the model footprint.");
    }

    private static float ExpectedBlastExpansion(float seconds) =>
        Mathf.Lerp(.08f, 1f, Mathf.SmoothStep(0f, 1f, seconds / .18f));

    [Test]
    public void ManualShellIndicator_ShowsOnlyThePinnedDotAndRestoresRingsForOtherShots()
    {
        var profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        var root = Object.Instantiate(profile.Mortar.ShellPrefab);
        try
        {
            var marker = root.GetComponent<MortarShellVfx>();
            var contact = new Vector3(12f, 0f, 20f);
            marker.Configure(MortarShellVisualStyle.Base, contact, Vector3.up, 3f, .5f, 0f, true, true, dotOnly: true);
            var layers = GetField<Renderer[]>(marker, "_indicatorRenderers");
            var dot = GetField<Transform>(marker, "_landingCore");
            Assert.That(layers.Where(renderer => !renderer.forceRenderingOff).Select(renderer => renderer.transform),
                Is.EqualTo(new[] { dot }));
            var point = marker.LandingIndicatorPosition;
            root.transform.position = new Vector3(10, 5, 12);
            marker.UpdateFlight(Vector3.forward, .4f);
            Assert.That(Vector3.Distance(marker.LandingIndicatorPosition, point), Is.LessThan(.001f));
            marker.ShowImpact(false);
            Assert.That(marker.LandingIndicatorVisible, Is.False);
            marker.ResetVisuals();
            marker.Configure(MortarShellVisualStyle.Base, contact, Vector3.up, 3f, .5f, 0f, true, true);
            Assert.That(layers.Any(renderer => renderer.transform != dot && !renderer.forceRenderingOff), Is.True);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AuthoredFlight_UsesResolvedCollisionRadiusAndRestoresSizeAcrossPoolReuse(bool detailed)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        MortarShellVfx source = profile.Mortar.ShellPrefab.GetComponent<MortarShellVfx>();
        Vector3 shellScale = GetField<Transform>(source, "_shellRoot").localScale;
        ParticleSystem sourceSmoke = GetField<ParticleSystem>(source, "_flightSmoke");
        Vector3 smokeScale = sourceSmoke.transform.localScale;
        MortarShellImpact shell = null;
        GameObject floor = null;
        Vector3 origin = new(7200f, 0f, 7200f);
        try
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = origin + Vector3.down * .1f;
            floor.transform.localScale = new Vector3(80f, .2f, 80f);
            Physics.SyncTransforms();
            foreach (float collisionRadius in new[] { .72f, .09f, .18f })
            {
                MortarShellImpact previous = shell;
                if (shell != null)
                    Invoke(shell, "ReleaseShell");
                shell = MortarShellImpact.LaunchAuthored(
                    origin + Vector3.up * 4f, origin + Vector3.forward * 6f, .5f, 2f,
                    10, 3.5f, .5f, 1f, collisionRadius, null, MortarUpgradePayload.None,
                    false, default, profile.Mortar.ShellPrefab, profile.Mortar.ShellPoolCapacity,
                    detailed, true, null, default);
                if (previous != null)
                    Assert.That(shell, Is.SameAs(previous), "Exercise the same pooled visual instance.");
                MortarShellVfx vfx = shell.GetComponent<MortarShellVfx>();
                float scale = collisionRadius / .18f;
                Assert.That(Vector3.Distance(GetField<Transform>(vfx, "_shellRoot").localScale,
                    shellScale * scale), Is.LessThan(.0001f));
                Assert.That(GetField<TrailRenderer>(vfx, "_trail").widthMultiplier,
                    Is.EqualTo((detailed ? .11f : .045f) * scale).Within(.0001f));
                ParticleSystem smoke = GetField<ParticleSystem>(vfx, "_flightSmoke");
                Assert.That(Vector3.Distance(smoke.transform.localScale, smokeScale * scale), Is.LessThan(.0001f));
                Assert.That(smoke.main.scalingMode, Is.EqualTo(ParticleSystemScalingMode.Hierarchy));
                Assert.That(smoke.main.maxParticles, Is.EqualTo(sourceSmoke.main.maxParticles));
                Assert.That(smoke.emission.rateOverTime.constant, Is.EqualTo(detailed ? 14f : 0f));
                Assert.That(GetField<float>(shell, "_collisionRadius"), Is.EqualTo(collisionRadius));
                Assert.That(GetField<float>(shell, "_explosionRadius"), Is.EqualTo(3.5f));
                Assert.That(shell.transform.localScale, Is.EqualTo(Vector3.one), "Visual sizing cannot scale gameplay root.");
                Transform ring = GetField<Transform>(vfx, "_blastRadiusRing");
                Assert.That(ring.localScale.x, Is.EqualTo(7f).Within(.0001f), "Flight sizing must not multiply the blast marker.");
                Assert.That(ring.localScale.z, Is.EqualTo(7f).Within(.0001f));
                Vector3 anchored = vfx.LandingIndicatorPosition;
                shell.transform.position += Vector3.right * 20f;
                vfx.UpdateFlight(Vector3.forward, .5f);
                Assert.That(Vector3.Distance(vfx.LandingIndicatorPosition, anchored), Is.LessThan(.001f));
            }
        }
        finally
        {
            if (shell != null) Object.DestroyImmediate(shell.gameObject);
            if (floor != null) Object.DestroyImmediate(floor);
        }
    }

    [TestCase(WeaponPresentationCue.MortarImpact)]
    [TestCase(WeaponPresentationCue.MortarGrapeshotImpact)]
    [TestCase(WeaponPresentationCue.MortarMultiChargedImpact)]
    [TestCase(WeaponPresentationCue.MortarMultiChargedRepeat)]
    public void ImpactCoreAndFaintExteriorRing_ExpandTogetherOnPooledReuse(WeaponPresentationCue cue)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile.TryGetCueData(cue, out WeaponPresentationCueData data), Is.True);
        GameObject instance = Object.Instantiate(data.VfxPrefab);
        try
        {
            PooledWeaponVfx pooled = instance.GetComponent<PooledWeaponVfx>();
            pooled.Initialize();
            MortarCueVfx vfx = instance.GetComponent<MortarCueVfx>();
            Vector3 normal = new Vector3(.3f, 1f, -.2f).normalized;
            foreach (float radius in new[] { .08f, 2f, 20f, 0f, .2f })
            {
                WeaponPresentationContext context = new(cue, null, Vector3.zero, Vector3.forward,
                    impactNormal: normal, explosionRadius: radius, quality: GameFeelQualityLevel.Low);
                pooled.Play(in context, 2f, 0f, false);
                Renderer footprint = GetField<Renderer>(vfx, "_damageFootprint");
                Assert.That(footprint, Is.Not.Null);
                Assert.That(footprint.enabled, Is.EqualTo(radius > 0f));
                Assert.That(Vector3.Dot(footprint.transform.up, normal), Is.GreaterThan(.999f));
                Renderer core = GetField<Renderer>(vfx, "_impactCore");
                Assert.That(core, Is.Not.Null);
                Assert.That(core.enabled, Is.EqualTo(radius > 0f));
                foreach (float age in new[] { 0f, .16f, .5f, .95f })
                {
                    Invoke(vfx, "ApplyFrame", age);
                    if (radius <= 0f) continue;
                    float actualRadius = 0f;
                    foreach (Vector3 vertex in footprint.GetComponent<MeshFilter>().sharedMesh.vertices)
                    {
                        Vector3 offset = footprint.transform.TransformPoint(vertex) - footprint.transform.position;
                        actualRadius = Mathf.Max(actualRadius, Vector3.ProjectOnPlane(offset, normal).magnitude);
                    }
                    float expectedCore = radius * ExpectedBlastExpansion(age * new SerializedObject(vfx).FindProperty("_lifetime").floatValue);
                    MaterialPropertyBlock properties = new();
                    footprint.GetPropertyBlock(properties);
                    Assert.That(properties.GetColor("_BaseColor").a, Is.LessThanOrEqualTo(.141f));
                    float coreRadius = core.GetComponent<MeshFilter>().sharedMesh.vertices.Max(vertex =>
                        (core.transform.TransformPoint(vertex) - core.transform.position).magnitude);
                    Assert.That(coreRadius, Is.EqualTo(expectedCore).Within(Mathf.Max(.001f, expectedCore * .015f)));
                    Assert.That(actualRadius, Is.EqualTo(expectedCore * 1.34f).Within(.001f));
                    float innerEdge = footprint.GetComponent<MeshFilter>().sharedMesh.vertices.Min(vertex =>
                        Vector3.ProjectOnPlane(footprint.transform.TransformPoint(vertex) - footprint.transform.position, normal).magnitude);
                    Assert.That(innerEdge, Is.GreaterThan(coreRadius));
                    Assert.That(properties.GetFloat("_Dissolve"), Is.Zero);
                    Assert.That(properties.GetFloat("_VertexJitter"), Is.Zero);
                }
                pooled.Release();
            }
        }
        finally { Object.DestroyImmediate(instance); }
    }

    [TestCase(WeaponPresentationCue.MortarImpact)]
    [TestCase(WeaponPresentationCue.MortarGrapeshotImpact)]
    [TestCase(WeaponPresentationCue.MortarMultiChargedRepeat)]
    public void LightweightImpacts_PreserveFlashAndRingAndRestoreParticlesOnReuse(WeaponPresentationCue cue)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile.TryGetCueData(cue, out WeaponPresentationCueData data), Is.True);
        GameObject instance = Object.Instantiate(data.VfxPrefab);
        try
        {
            var pooled = instance.GetComponent<PooledWeaponVfx>();
            pooled.Initialize();
            var vfx = instance.GetComponent<MortarCueVfx>();
            var layers = GetField<ParticleSystem[]>(vfx, "_particleLayers");
            var convertLegacy = typeof(CombatFeedbackDirector).GetMethod("ConvertLegacy",
                BindingFlags.Static | BindingFlags.NonPublic);
            foreach (bool suppress in new[] { false, true, false })
            {
                WeaponPresentationContext impact = new(cue, null, Vector3.zero, Vector3.forward,
                    mode: WeaponFeedbackMode.Active, explosionRadius: 3f, suppressMortarImpactParticles: suppress);
                var feedback = (WeaponFeedbackContext)convertLegacy.Invoke(null, new object[] { impact });
                WeaponPresentationContext resolved = WeaponPresentationContext.FromFeedback(cue, in feedback,
                    profile, data, GameFeelQualityLevel.High, false);
                pooled.Play(in resolved, 2f, 0f, false);
                Assert.That(layers.All(layer => layer.emission.enabled == !suppress), Is.True);
                Assert.That(GetField<Renderer>(vfx, "_impactCore").enabled, Is.True);
                Assert.That(GetField<Renderer>(vfx, "_damageFootprint").enabled, Is.True);
                pooled.Release();
            }
        }
        finally { Object.DestroyImmediate(instance); }
    }

    [Test]
    public void ImpactParticles_FollowUncappedRadiusWithStableQualityBudgetAndNoCompounding()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile.TryGetCueData(WeaponPresentationCue.MortarImpact, out WeaponPresentationCueData data), Is.True);
        GameObject instance = Object.Instantiate(data.VfxPrefab);
        try
        {
            PooledWeaponVfx pooled = instance.GetComponent<PooledWeaponVfx>();
            pooled.Initialize();
            MortarCueVfx vfx = instance.GetComponent<MortarCueVfx>();
            ParticleSystem[] particles = GetField<ParticleSystem[]>(vfx, "_particleLayers");
            int[] budgets = GetField<int[]>(vfx, "_baseMaxParticles");
            foreach (float radius in new[] { 1f, 12f, .5f, 1f })
            {
                WeaponPresentationContext context = new(WeaponPresentationCue.MortarImpact, null,
                    Vector3.zero, Vector3.forward, explosionRadius: radius, quality: GameFeelQualityLevel.Low);
                pooled.Play(in context, 2f, 0f, false);
                Invoke(vfx, "ApplyFrame", .16f);
                for (int i = 0; i < particles.Length; i++)
                {
                    Assert.That(particles[i].main.scalingMode, Is.EqualTo(ParticleSystemScalingMode.Hierarchy));
                    float growth = ExpectedBlastExpansion(.16f * new SerializedObject(vfx).FindProperty("_lifetime").floatValue);
                    Assert.That(particles[i].transform.lossyScale.x, Is.EqualTo(radius * 2f * growth).Within(.001f));
                    Assert.That(particles[i].main.maxParticles, Is.EqualTo(Mathf.Max(1, Mathf.RoundToInt(budgets[i] * .45f))));
                }
                pooled.Release();
            }
        }
        finally { Object.DestroyImmediate(instance); }
    }

    [TestCase(WeaponPresentationCue.MortarGrapeshotAirburst)]
    [TestCase(WeaponPresentationCue.MortarAutomaticLaunch)]
    public void NonDamagingMortarCues_DoNotAcquireDamageFootprint(WeaponPresentationCue cue)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile.TryGetCueData(cue, out WeaponPresentationCueData data), Is.True);
        GameObject instance = Object.Instantiate(data.VfxPrefab);
        try
        {
            MortarCueVfx vfx = instance.GetComponent<MortarCueVfx>();
            WeaponPresentationContext context = new(cue, null, Vector3.zero, Vector3.forward, explosionRadius: 20f);
            vfx.ApplyContext(in context);
            Assert.That(GetField<Renderer>(vfx, "_damageFootprint"), Is.Null);
        }
        finally { Object.DestroyImmediate(instance); }
    }

    private static MortarShellImpact LaunchAuthored(
        WeaponPresentationProfile profile,
        Vector3 target,
        MortarUpgradePayload payload,
        IWeaponPresentationSink sink,
        WeaponFeedbackContext feedback)
    {
        return MortarShellImpact.LaunchAuthored(
            Vector3.up * 2f,
            target,
            0.5f,
            2f,
            10,
            2f,
            0.5f,
            1f,
            0.12f,
            null,
            payload,
            payload.UseGrapeshot,
            default,
            profile.Mortar.ShellPrefab,
            profile.Mortar.ShellPoolCapacity,
            true,
            true,
            sink,
            feedback);
    }

    private static void AssertCueStyle(
        WeaponPresentationProfile profile,
        WeaponPresentationCue cue,
        MortarCueStyle style,
        int minimumParticles)
    {
        Assert.That(profile.TryGetCueData(cue, out WeaponPresentationCueData data), Is.True);
        Assert.That(data.VfxPrefab, Is.Not.Null);
        MortarCueVfx vfx = data.VfxPrefab.GetComponent<MortarCueVfx>();
        Assert.That(vfx, Is.Not.Null);
        Assert.That(vfx.Style, Is.EqualTo(style));
        Assert.That(vfx.RuntimeParticleSystemCount, Is.GreaterThanOrEqualTo(minimumParticles));
    }

    private static void AssertResolved(
        WeaponPresentationProfile profile,
        WeaponFeedbackMode mode,
        WeaponPresentationCue expected)
    {
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/Mortar.asset");
        WeaponInstance runtime = new() { Data = data, Level = 1 };
        WeaponFeedbackContext context = new(runtime, mode, 0.5f, Vector3.zero, Vector3.forward);
        Assert.That(profile.TryResolveCue(WeaponFeedbackEvent.ShotFired, in context, out WeaponPresentationCueData resolved), Is.True);
        Assert.That(resolved.Cue, Is.EqualTo(expected));
    }

    private static void Invoke(object target, string methodName, params object[] args)
    {
        System.Type[] signature = new System.Type[args.Length];
        for (int i = 0; i < args.Length; i++)
            signature[i] = args[i].GetType();
        MethodInfo method = target.GetType().GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            signature,
            null);
        Assert.That(method, Is.Not.Null, methodName);
        method.Invoke(target, args);
    }

    private static void SetField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, fieldName);
        field.SetValue(target, value);
    }

    private static T GetField<T>(object target, string fieldName)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, fieldName);
        return (T)field.GetValue(target);
    }
}

// Preserve damageable collision/filtering semantics without invoking progression in presentation fixtures.
public sealed class MortarPresentationTestDamageable : MonoBehaviour, IDamageable
{
    public bool ApplyDamage(int amount) => false;
}
