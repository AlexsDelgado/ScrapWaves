using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class GameplayAimTests
{
    private readonly List<Object> _objects = new();

    [TearDown]
    public void Cleanup()
    {
        for (int i = _objects.Count - 1; i >= 0; i--)
            if (_objects[i] != null) Object.DestroyImmediate(_objects[i]);
        _objects.Clear();
    }

    [TestCase(WeaponType.AutomaticCannon, 1, WeaponUpgradePath.None, true)]
    [TestCase(WeaponType.AutomaticCannon, 5, WeaponUpgradePath.PathB, true)]
    [TestCase(WeaponType.AutomaticCannon, 6, WeaponUpgradePath.PathB, false)]
    [TestCase(WeaponType.AutomaticCannon, 10, WeaponUpgradePath.PathA, true)]
    [TestCase(WeaponType.RocketLauncher, 10, WeaponUpgradePath.PathB, true)]
    [TestCase(WeaponType.Mortar, 1, WeaponUpgradePath.None, false)]
    public void AimAssistanceOnlyExemptsHeadHunterPrecision(WeaponType type, int level, WeaponUpgradePath path, bool assisted)
    {
        WeaponInstance weapon = Weapon(type);
        weapon.Level = level;
        weapon.SelectedPath = path;
        Assert.That(WeaponAimPolicy.PreferDamageableAimPoint(weapon), Is.EqualTo(assisted));
    }

    [Test]
    public void HeadHunterKeepsCrosshairHitInsteadOfSnappingToBodyCenter()
    {
        Camera camera = CameraAt(new Vector3(0f, 1.8f, 0f));
        ReticleAimProvider provider = Provider(camera);
        GameObject enemy = Go("Offset weak point target");
        enemy.transform.position = new Vector3(0f, 1f, 10f);
        enemy.AddComponent<BoxCollider>().size = Vector3.one * 2f;
        enemy.AddComponent<AimTestDamageable>();
        Physics.SyncTransforms();
        WeaponInstance weapon = Weapon(WeaponType.AutomaticCannon);
        Vector3 muzzle = new(0.7f, 1.2f, 0f);
        AimSolution assisted = provider.ResolveWeaponAim(muzzle, weapon);
        weapon.Level = 6;
        weapon.SelectedPath = WeaponUpgradePath.PathB;
        AimSolution precision = provider.ResolveWeaponAim(muzzle, weapon);
        Assert.That(assisted.TargetPoint.y, Is.EqualTo(1.8f).Within(0.001f));
        Assert.That(precision.TargetPoint.y, Is.EqualTo(1.8f).Within(0.001f));
        Assert.That(precision.TargetPoint.z, Is.EqualTo(9f).Within(0.001f));
        Assert.That(precision.FrameNumber, Is.EqualTo(Time.frameCount));
    }

    [TestCase(1.2f, true, false, true)]
    [TestCase(1.5f, true, false, false)]
    [TestCase(1.2f, false, false, false)]
    [TestCase(1.2f, true, true, false)]
    public void NearbyAssistanceUsesSurfaceAndRespectsRadiusPrecisionAndWalls(float offset, bool assisted, bool wall, bool expectAssist)
    {
        Camera camera = CameraAt(Vector3.zero);
        var provider = Provider(camera);
        var enemy = Go("Nearby enemy");
        enemy.transform.position = new Vector3(offset, 0f, 10f);
        var collider = enemy.AddComponent<BoxCollider>();
        collider.size = Vector3.one * 2f;
        enemy.AddComponent<AimTestDamageable>();
        if (wall)
        {
            var obstacle = Go("Wall");
            obstacle.transform.position = new Vector3(0f, 0f, 5f);
            obstacle.AddComponent<BoxCollider>().size = new Vector3(5f, 5f, 1f);
        }
        Physics.SyncTransforms();
        provider.TryGetAimSolution(Vector3.zero, 25f, assisted, out var aim);
        if (expectAssist)
        {
            Assert.That(aim.TargetPoint.x, Is.EqualTo(offset - 1f).Within(0.001f));
            Assert.That(aim.TargetPoint.z, Is.InRange(8.99f, 11.01f));
            Assert.That(Vector3.Distance(collider.ClosestPoint(aim.TargetPoint), aim.TargetPoint), Is.LessThan(0.001f));
            // Moving away immediately releases assistance; there is no remembered lock.
            camera.transform.position = new Vector3(-2f, 0f, 0f);
            provider.TryGetAimSolution(Vector3.zero, 25f, assisted, out var released);
            Assert.That(released.TargetPoint.x, Is.EqualTo(-2f).Within(0.001f));
        }
        else Assert.That(aim.TargetPoint.x, Is.EqualTo(0f).Within(0.001f));
    }

    [TestCase(0f, 2.4f)]
    [TestCase(2.4f, 2.4f)]
    [TestCase(5f, 2.4f)]
    [TestCase(0f, 20f)]
    public void NoHitFallbackNeverAimsBackward(float lateralOffset, float range)
    {
        Camera camera = CameraAt(new Vector3(lateralOffset, 0f, -3.5f));
        var provider = Provider(camera);
        Set(provider, "_aimMask", (LayerMask)0);
        Assert.That(provider.TryGetAimSolution(Vector3.zero, range, false, out var aim), Is.True);
        Assert.That(Vector3.Dot(aim.Direction, Vector3.forward), Is.GreaterThanOrEqualTo(-0.0001f));
        Assert.That(Vector3.Distance(aim.Origin, aim.TargetPoint), Is.EqualTo(range).Within(0.001f));
        if (lateralOffset > range)
            Assert.That(Vector3.Distance(aim.TargetPoint, Vector3.forward * range), Is.LessThan(0.001f));
    }

    [Test]
    public void ProviderIgnoresPlayerColliders()
    {
        Camera camera = CameraAt(new Vector3(0f, 0f, -5f));
        var provider = Provider(camera);
        provider.gameObject.AddComponent<BoxCollider>();
        GameObject child = Go("Player child");
        child.transform.SetParent(provider.transform, false);
        child.AddComponent<BoxCollider>();
        Set(provider, "_ignoredRoot", provider.transform);
        Physics.SyncTransforms();
        Assert.That(provider.TryGetAimSolution(Vector3.zero, 10f, false, out var aim), Is.True);
        Assert.That(aim.TargetPoint.z, Is.EqualTo(10f).Within(0.001f));
    }

    [Test]
    public void MissingCameraFallbackIsValidAndUsesOwnerForward()
    {
        Assert.That(ReticleAimProvider.TryGetGameplayRay(null, out _), Is.False);
        AimSolution aim = ReticleAimProvider.CreateFallback(Vector3.one, 4f, null, Vector3.right);
        Assert.That(aim.Direction, Is.EqualTo(Vector3.right));
        Assert.That(aim.TargetPoint, Is.EqualTo(Vector3.one + Vector3.right * 4f));
    }

    [Test]
    public void GameplayRayAndResolvedShotIgnorePresentationImpulses()
    {
        Camera camera = CameraAt(Vector3.zero);
        ThirdPersonCamera controller = Controller(camera);
        var provider = Provider(camera);
        Set(provider, "_aimMask", (LayerMask)0);
        Invoke(controller, "Update");
        var before = provider.ResolveWeaponAim(Vector3.zero, Weapon(WeaponType.AutomaticCannon));
        Ray ray = controller.GameplayCenterRay;
        controller.AddPresentationImpulse(new Vector3(0.2f, 0.1f, 0f), new Vector3(3f, 2f, 1f), 4f);
        Invoke(controller, "LateUpdate");
        var after = provider.ResolveWeaponAim(Vector3.zero, Weapon(WeaponType.AutomaticCannon));
        Assert.That(Vector3.Distance(before.Direction, after.Direction), Is.LessThan(0.00001f));
        Assert.That(controller.GameplayCenterRay.origin, Is.EqualTo(ray.origin));
        Assert.That(controller.GameplayCenterRay.direction, Is.EqualTo(ray.direction));
        Assert.That(Vector3.Angle(camera.transform.forward, ray.direction), Is.GreaterThan(0.1f));
        controller.CameraFeedbackScale = 0f;
        Invoke(controller, "LateUpdate");
        Assert.That(controller.GameplayCenterRay.direction, Is.EqualTo(ray.direction));
    }

    [Test]
    public void CurrentMouseLookIsAvailableToWeaponsBeforeLateUpdate()
    {
        Camera camera = CameraAt(Vector3.zero);
        var controller = Controller(camera);
        Set(controller, "_lookBlockedByUi", false);
        Mouse mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(100f, 0f) });
            InputSystem.Update();
            Invoke(controller, "Update");
            Assert.That(Vector3.Angle(Vector3.forward, controller.GameplayForward), Is.EqualTo(12f).Within(0.01f));
            Assert.That(camera.transform.forward, Is.EqualTo(Vector3.forward), "Presentation should wait for LateUpdate.");
            var provider = Provider(camera);
            Set(provider, "_aimMask", (LayerMask)0);
            var aim = provider.ResolveWeaponAim(Vector3.zero, Weapon(WeaponType.AutomaticCannon));
            Invoke(controller, "LateUpdate");
            Assert.That(Vector3.Angle(camera.transform.forward, controller.GameplayForward), Is.LessThan(0.001f));
            Assert.That(aim.FrameNumber, Is.EqualTo(Time.frameCount));
            Assert.That(Vector3.Cross(aim.TargetPoint - controller.GameplayCenterRay.origin, controller.GameplayForward).magnitude,
                Is.LessThan(0.001f));
        }
        finally { InputSystem.RemoveDevice(mouse); }
    }

    [TestCase(16f / 9f, 1f)]
    [TestCase(4f / 3f, 0.75f)]
    [TestCase(21f / 9f, 1.5f)]
    public void ProjectedReticleTracksAimInShakenView(float aspect, float canvasScale)
    {
        Camera camera = CameraAt(Vector3.zero);
        camera.aspect = aspect;
        var controller = Controller(camera);
        Invoke(controller, "Update");
        var provider = Provider(camera);
        Set(provider, "_aimMask", (LayerMask)0);
        AimSolution aim = provider.ResolveWeaponAim(Vector3.zero, Weapon(WeaponType.AutomaticCannon));
        controller.AddPresentationImpulse(new Vector3(0.2f, 0.1f, 0f), new Vector3(3f, 2f, 0f), 4f);
        Invoke(controller, "LateUpdate");
        var canvas = Go("Canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.scaleFactor = canvasScale;
        Canvas.ForceUpdateCanvases();
        var rect = (RectTransform)canvas.transform;
        Assert.That(ReticlePresentationLogic.TryProjectAimPoint(camera, rect, aim.TargetPoint, out var point), Is.True);
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(point));
        Vector2 expected = camera.WorldToScreenPoint(aim.TargetPoint);
        Assert.That(Vector2.Distance(screen, expected), Is.LessThan(0.01f));
        Assert.That(ReticlePresentationLogic.TryProjectAimPoint(camera, rect, camera.transform.position - camera.transform.forward, out _), Is.False);
        Assert.That(ReticlePresentationLogic.TryProjectAimPoint(camera, rect, camera.transform.position + camera.transform.right * 100f + camera.transform.forward, out _), Is.False);
    }

    [Test]
    public void ManagersExposeSameAimAndRefreshWhenSwitchingWeapons()
    {
        Camera camera = CameraAt(new Vector3(0.6f, 1.6f, -3.5f));
        var provider = Provider(camera);
        Set(provider, "_aimMask", (LayerMask)0);
        var manager = provider.gameObject.AddComponent<WeaponManager>();
        Set(manager, "_reticleAimProvider", provider);
        var sandboxObject = Go("Inactive sandbox");
        sandboxObject.SetActive(false);
        var sandbox = sandboxObject.AddComponent<WeaponTestingSandboxManager>();
        Set(sandbox, "_aimProvider", provider);
        Set(sandbox, "<PlayerTransform>k__BackingField", provider.transform);
        var instances = (WeaponInstance[])Get(sandbox, "_instances");
        var behaviours = (IWeaponBehaviour[])Get(sandbox, "_behaviours");
        var equipped = (List<IWeaponBehaviour>)manager.GetEquippedWeapons();
        for (int i = 0; i < 2; i++)
        {
            instances[i] = Weapon(i == 0 ? WeaponType.AutomaticCannon : WeaponType.RotatingBlade);
            instances[i].Data.BaseRange = i == 0 ? 25f : 2.4f;
            var weapon = new BasicProjectileWeapon(null, null, provider.transform);
            weapon.Setup(instances[i], provider.transform, null, null);
            behaviours[i] = weapon;
            equipped.Add(weapon);
        }
        Invoke(manager, "GetAimDirection");
        Invoke(sandbox, "ResolveAimDirection");
        Assert.That(manager.CurrentAimSolution.TargetPoint, Is.EqualTo(sandbox.CurrentAimSolution.TargetPoint));
        Invoke(manager, "StartManualMode", 1);
        sandbox.SelectManualSlot(1);
        Assert.That(manager.CurrentAimSolution.TargetPoint, Is.EqualTo(sandbox.CurrentAimSolution.TargetPoint));
        Assert.That(manager.CurrentAimSolution.Direction.z, Is.GreaterThan(0f));
        Assert.That(manager.CurrentAimSolution.FrameNumber, Is.EqualTo(Time.frameCount));
    }

    [TestCase(WeaponType.RotatingBlade, WeaponUpgradePath.None, WeaponType.AutomaticCannon)]
    [TestCase(WeaponType.RotatingBlade, WeaponUpgradePath.PathA, WeaponType.RocketLauncher)]
    [TestCase(WeaponType.RotatingBlade, WeaponUpgradePath.PathB, WeaponType.AutomaticCannon)]
    [TestCase(WeaponType.Mortar, WeaponUpgradePath.None, WeaponType.RocketLauncher)]
    [TestCase(WeaponType.Mortar, WeaponUpgradePath.PathA, WeaponType.AutomaticCannon)]
    [TestCase(WeaponType.Mortar, WeaponUpgradePath.PathB, WeaponType.RocketLauncher)]
    public void ManagersDropNearbyEnemyAssistanceForSwordAndMortar(WeaponType type, WeaponUpgradePath path, WeaponType assistedType)
    {
        Camera camera = CameraAt(Vector3.zero);
        ReticleAimProvider provider = Provider(camera);
        GameObject enemy = Go("Enemy beside the reticle");
        enemy.transform.position = new Vector3(1.2f, 0f, 10f);
        enemy.AddComponent<BoxCollider>().size = Vector3.one * 2f;
        enemy.AddComponent<AimTestDamageable>();
        Physics.SyncTransforms();

        var manager = provider.gameObject.AddComponent<WeaponManager>();
        Set(manager, "_reticleAimProvider", provider);
        var sandboxObject = Go("Inactive aim exclusion sandbox");
        sandboxObject.SetActive(false);
        var sandbox = sandboxObject.AddComponent<WeaponTestingSandboxManager>();
        Set(sandbox, "_aimProvider", provider);
        Set(sandbox, "<PlayerTransform>k__BackingField", provider.transform);
        var instances = (WeaponInstance[])Get(sandbox, "_instances");
        var behaviours = (IWeaponBehaviour[])Get(sandbox, "_behaviours");
        var equipped = (List<IWeaponBehaviour>)manager.GetEquippedWeapons();
        for (int i = 0; i < 2; i++)
        {
            instances[i] = Weapon(i == 0 ? assistedType : type);
            instances[i].Level = i == 0 || path == WeaponUpgradePath.None ? 1 : 7;
            instances[i].SelectedPath = i == 0 ? WeaponUpgradePath.None : path;
            var behaviour = new BasicProjectileWeapon(null, null, provider.transform);
            behaviour.Setup(instances[i], provider.transform, null, null);
            behaviours[i] = behaviour;
            equipped.Add(behaviour);
        }

        // Both gameplay and sandbox share this result for manual fire and ability input.
        Invoke(manager, "GetAimDirection");
        Invoke(sandbox, "ResolveAimDirection");
        Assert.That(manager.CurrentAimSolution.TargetPoint.x, Is.EqualTo(0.2f).Within(0.001f),
            "The nearby target must actually be eligible for assistance on the cannon or rocket launcher.");
        Assert.That(sandbox.CurrentAimSolution.TargetPoint, Is.EqualTo(manager.CurrentAimSolution.TargetPoint));

        Invoke(manager, "StartManualMode", 1);
        sandbox.SelectManualSlot(1);
        Assert.That(manager.CurrentAimSolution.TargetPoint.x, Is.Zero.Within(0.001f));
        Assert.That(manager.CurrentAimSolution.TargetPoint.z, Is.EqualTo(25f).Within(0.001f));
        Assert.That(sandbox.CurrentAimSolution.TargetPoint, Is.EqualTo(manager.CurrentAimSolution.TargetPoint),
            "Switching to sword or mortar must immediately release the assisted target in both managers.");

        Invoke(manager, "StartManualMode", 0);
        sandbox.SelectManualSlot(0);
        Assert.That(manager.CurrentAimSolution.TargetPoint.x, Is.EqualTo(0.2f).Within(0.001f),
            "The exclusion must not disable assistance for other weapons.");
        Assert.That(sandbox.CurrentAimSolution.TargetPoint, Is.EqualTo(manager.CurrentAimSolution.TargetPoint));
    }

    [TestCase(WeaponType.RotatingBlade)]
    [TestCase(WeaponType.Mortar)]
    public void UnassistedSwordAndMortarKeepExactReticleSurfaceConvergence(WeaponType type)
    {
        Camera camera = CameraAt(new Vector3(0f, 1.8f, 0f));
        ReticleAimProvider provider = Provider(camera);
        GameObject enemy = Go("Directly aimed surface");
        enemy.transform.position = new Vector3(0f, 1f, 10f);
        enemy.AddComponent<BoxCollider>().size = Vector3.one * 2f;
        enemy.AddComponent<AimTestDamageable>();
        Physics.SyncTransforms();
        Vector3 muzzle = new(0.7f, 1.2f, 0f);

        AimSolution aim = provider.ResolveWeaponAim(muzzle, Weapon(type));

        Assert.That(Vector3.Distance(aim.TargetPoint, new Vector3(0f, 1.8f, 9f)), Is.LessThan(0.001f),
            "Disabling assistance must preserve the exact point under the reticle, not snap to the body center.");
        Assert.That(Vector3.Angle(aim.Direction, (aim.TargetPoint - muzzle).normalized), Is.LessThan(0.01f),
            "The muzzle still converges on the reticle despite camera offset.");
    }

    [TestCase(WeaponUpgradePath.None, 0f)]
    [TestCase(WeaponUpgradePath.PathA, 0f)]
    [TestCase(WeaponUpgradePath.PathB, 0f)]
    [TestCase(WeaponUpgradePath.None, 90f)]
    [TestCase(WeaponUpgradePath.PathA, -90f)]
    public void SwordManagersConvergeFromOwnerNotOffsetMuzzle(WeaponUpgradePath path, float pitch)
    {
        Quaternion rotation = Quaternion.Euler(pitch, 0f, 0f);
        Camera camera = CameraAt(rotation * new Vector3(0f, 0.4f, -3f));
        camera.transform.rotation = rotation;
        ReticleAimProvider provider = Provider(camera);
        Transform muzzle = Go("Offset animated muzzle").transform;
        muzzle.position = rotation * new Vector3(0.8f, 1.4f, 0.6f);
        GameObject enemy = Go("Direct enemy beyond the close aim guard");
        enemy.transform.SetPositionAndRotation(rotation * new Vector3(0f, 0.4f, 2.6f), rotation);
        enemy.AddComponent<BoxCollider>().size = Vector3.one * 0.4f;
        enemy.AddComponent<AimTestDamageable>();
        Physics.SyncTransforms();

        var manager = provider.gameObject.AddComponent<WeaponManager>();
        Set(manager, "_reticleAimProvider", provider);
        Set(manager, "_projectileSpawn", muzzle);
        var sandboxObject = Go("Inactive sword origin sandbox");
        sandboxObject.SetActive(false);
        var sandbox = sandboxObject.AddComponent<WeaponTestingSandboxManager>();
        Set(sandbox, "_aimProvider", provider);
        Set(sandbox, "<PlayerTransform>k__BackingField", provider.transform);
        Set(sandbox, "<ProjectileSpawn>k__BackingField", muzzle);
        WeaponInstance instance = Weapon(WeaponType.RotatingBlade);
        instance.Level = path == WeaponUpgradePath.None ? 1 : 7;
        instance.SelectedPath = path;
        var sword = new RotatingBladeWeapon(null, null, muzzle);
        sword.Setup(instance, provider.transform, null, null);
        ((List<IWeaponBehaviour>)manager.GetEquippedWeapons()).Add(sword);
        ((WeaponInstance[])Get(sandbox, "_instances"))[0] = instance;
        ((IWeaponBehaviour[])Get(sandbox, "_behaviours"))[0] = sword;

        Invoke(manager, "GetAimDirection");
        Invoke(sandbox, "ResolveAimDirection");
        Vector3 target = rotation * new Vector3(0f, 0.4f,
            Mathf.Sqrt(sword.ManualSlashRange * sword.ManualSlashRange - 0.16f));
        Assert.That(manager.CurrentAimSolution.Origin, Is.EqualTo(provider.transform.position));
        Assert.That(Vector3.Distance(manager.CurrentAimSolution.TargetPoint, target), Is.LessThan(0.001f));
        Assert.That(Vector3.Angle(manager.CurrentAimSolution.Direction, target.normalized), Is.LessThan(0.01f));
        Assert.That(sandbox.CurrentAimSolution.Origin, Is.EqualTo(manager.CurrentAimSolution.Origin));
        Assert.That(sandbox.CurrentAimSolution.Direction, Is.EqualTo(manager.CurrentAimSolution.Direction));

        // A pose update must not change the sword line; guns must still use their muzzle.
        muzzle.position += rotation * Vector3.right;
        Invoke(manager, "GetAimDirection");
        Assert.That(Vector3.Angle(manager.CurrentAimSolution.Direction, target.normalized), Is.LessThan(0.01f));
        instance.Data.WeaponType = WeaponType.AutomaticCannon;
        Invoke(manager, "GetAimDirection");
        Invoke(sandbox, "ResolveAimDirection");
        Assert.That(manager.CurrentAimSolution.Origin, Is.EqualTo(muzzle.position));
        Assert.That(sandbox.CurrentAimSolution.Origin, Is.EqualTo(muzzle.position));

        instance.Data.WeaponType = WeaponType.RotatingBlade;
        Set(manager, "_reticleAimProvider", null);
        Set(sandbox, "_aimProvider", null);
        Invoke(manager, "GetAimDirection");
        Invoke(sandbox, "ResolveAimDirection");
        Assert.That(manager.CurrentAimSolution.Origin, Is.EqualTo(provider.transform.position));
        Assert.That(sandbox.CurrentAimSolution.Origin, Is.EqualTo(provider.transform.position));
    }

    [TestCase(0f, false)]
    [TestCase(0f, true)]
    [TestCase(90f, false)]
    [TestCase(-90f, true)]
    public void SwordIgnoresCameraHitsBehindAttackOrigin(float pitch, bool forwardTarget)
    {
        Quaternion rotation = Quaternion.Euler(pitch, 0f, 0f);
        Vector3 forward = rotation * Vector3.forward;
        Camera camera = CameraAt(-forward * 3f);
        camera.transform.rotation = rotation;
        ReticleAimProvider provider = Provider(camera);
        GameObject behind = Go("Enemy between camera and sword origin");
        behind.transform.position = -forward;
        behind.AddComponent<SphereCollider>().radius = 0.2f;
        behind.AddComponent<AimTestDamageable>();
        if (forwardTarget)
        {
            GameObject ahead = Go("Valid enemy beyond sword origin");
            ahead.transform.position = forward;
            ahead.AddComponent<SphereCollider>().radius = 0.2f;
            ahead.AddComponent<AimTestDamageable>();
        }
        Physics.SyncTransforms();
        AimSolution sword = provider.ResolveWeaponAim(Vector3.zero, Weapon(WeaponType.RotatingBlade));
        Assert.That(Vector3.Dot(sword.Direction, forward), Is.GreaterThan(0.999f));
        Assert.That(sword.TargetPoint.magnitude, Is.EqualTo(forwardTarget ? 0.8f : 25f).Within(0.001f));
        // Keep this protection sword-specific; do not silently change projectile targeting.
        AimSolution cannon = provider.ResolveWeaponAim(Vector3.zero, Weapon(WeaponType.AutomaticCannon));
        Assert.That(Vector3.Dot(cannon.Direction, forward), Is.LessThan(-0.999f));
    }

    [TestCase(0f, WeaponUpgradePath.None)]
    [TestCase(-35f, WeaponUpgradePath.PathA)]
    [TestCase(45f, WeaponUpgradePath.PathB)]
    public void ManualSwordRimProjectsToCrosshairAtEverySceneHitDepth(float pitch, WeaponUpgradePath path)
    {
        Quaternion rotation = Quaternion.Euler(pitch, 37f, 0f);
        Vector3 origin = new(12f, 3f, -18f);
        Camera camera = CameraAt(origin + rotation * new Vector3(0.65f, 1.4f, -3f));
        camera.transform.rotation = rotation;
        ReticleAimProvider provider = Provider(camera);
        WeaponInstance weapon = Weapon(WeaponType.RotatingBlade);
        weapon.Level = path == WeaponUpgradePath.None ? 1 : 7;
        weapon.SelectedPath = path;
        var blade = new RotatingBladeWeapon(null, null, provider.transform);
        blade.Setup(weapon, provider.transform, null, null);
        var obstacle = Go("Reticle surface");
        obstacle.transform.rotation = rotation;
        obstacle.AddComponent<BoxCollider>().size = Vector3.one * 0.3f;
        foreach (float depth in new[] { -1f, 0.3f, 1.3f, 3f, 8f })
        {
            obstacle.transform.position = origin + rotation * new Vector3(0.65f, 1.4f, depth);
            Physics.SyncTransforms();
            AimSolution aim = provider.ResolveManualWeaponAim(origin, weapon, blade);
            float range = blade.ManualSlashRange;
            Vector3 tipViewport = camera.WorldToViewportPoint(origin + aim.Direction * range);
            Assert.That(tipViewport.z, Is.GreaterThan(0f));
            Assert.That(Vector2.Distance(tipViewport, new Vector2(0.5f, 0.5f)), Is.LessThan(0.001f),
                $"The slash rim must stay centered at surface depth {depth}.");
            Assert.That(Vector3.Distance(origin, aim.TargetPoint), Is.EqualTo(range).Within(0.001f));
        }
    }

    [TestCase(0f, WeaponUpgradePath.None)]
    [TestCase(0f, WeaponUpgradePath.PathA)]
    [TestCase(-45f, WeaponUpgradePath.PathB)]
    [TestCase(35f, WeaponUpgradePath.None)]
    public void PointBlankEnemyDoesNotRedirectSwordAwayFromCameraLook(float pitch, WeaponUpgradePath path)
    {
        Quaternion rotation = Quaternion.Euler(pitch, 25f, 0f);
        Vector3 forward = rotation * Vector3.forward;
        Vector3 origin = new(12f, 3f, -18f);
        Camera camera = CameraAt(origin + rotation * new Vector3(0.65f, 1.4f, -3f));
        camera.transform.rotation = rotation;
        ReticleAimProvider provider = Provider(camera);
        GameObject enemy = Go("Point blank enemy reticle surface");
        enemy.transform.SetPositionAndRotation(origin + rotation * new Vector3(0.65f, 1.4f, 0.5f), rotation);
        enemy.AddComponent<BoxCollider>().size = new Vector3(0.6f, 0.8f, 0.8f);
        enemy.AddComponent<AimTestDamageable>();
        Physics.SyncTransforms();
        WeaponInstance sword = Weapon(WeaponType.RotatingBlade);
        sword.Level = path == WeaponUpgradePath.None ? 1 : 7;
        sword.SelectedPath = path;

        AimSolution cannon = provider.ResolveWeaponAim(origin, Weapon(WeaponType.AutomaticCannon));
        Assert.That(Vector3.Angle(cannon.Direction, forward), Is.GreaterThan(75f),
            "The fixture must produce a steep off-axis camera hit.");
        AimSolution aim = provider.ResolveWeaponAim(origin, sword);
        Assert.That(aim.IsValid, Is.True);
        Assert.That(Vector3.Angle(aim.Direction, forward), Is.LessThan(0.05f));
        Assert.That(Vector3.Dot(aim.TargetPoint - origin, forward), Is.GreaterThan(0f));
    }

    [Test]
    public void SwordGraduallyConvergesAsReticleHitMovesAway()
    {
        Camera camera = CameraAt(new Vector3(0f, 1.2f, -3f));
        ReticleAimProvider provider = Provider(camera);
        GameObject obstacle = Go("Reticle wall");
        obstacle.AddComponent<BoxCollider>().size = new Vector3(1f, 1f, 0.4f);
        WeaponInstance sword = Weapon(WeaponType.RotatingBlade);

        obstacle.transform.position = new Vector3(0f, 1.2f, 1.45f);
        Physics.SyncTransforms();
        AimSolution transitioning = provider.ResolveWeaponAim(Vector3.zero, sword);
        float angle = Vector3.Angle(Vector3.forward, transitioning.Direction);
        Assert.That(angle, Is.InRange(5f, 35f));

        obstacle.transform.position = new Vector3(0f, 1.2f, 2.7f);
        Physics.SyncTransforms();
        AimSolution far = provider.ResolveWeaponAim(Vector3.zero, sword);
        Assert.That(Vector3.Distance(far.TargetPoint, new Vector3(0f, 1.2f, 2.5f)), Is.LessThan(0.001f));
    }

    private ThirdPersonCamera Controller(Camera camera)
    {
        var controller = camera.gameObject.AddComponent<ThirdPersonCamera>();
        controller.SetFollowTarget(Go("Follow target").transform);
        Set(controller, "_avoidCameraClipping", false);
        Set(controller, "_lookBlockedByUi", true);
        Set(controller, "_presentationImpulseDecay", 0f);
        return controller;
    }
    private Camera CameraAt(Vector3 position)
    {
        var camera = Go("Aim camera").AddComponent<Camera>();
        camera.transform.position = position;
        camera.transform.rotation = Quaternion.identity;
        return camera;
    }
    private ReticleAimProvider Provider(Camera camera)
    {
        var provider = Go("Aim provider").AddComponent<ReticleAimProvider>();
        Set(provider, "_aimCamera", camera);
        return provider;
    }
    private WeaponInstance Weapon(WeaponType type)
    {
        var data = ScriptableObject.CreateInstance<WeaponData>();
        _objects.Add(data);
        data.WeaponType = type;
        data.BaseRange = 25f;
        return new WeaponInstance { Data = data };
    }
    private GameObject Go(string name, params Type[] components)
    {
        var obj = new GameObject(name, components);
        _objects.Add(obj);
        return obj;
    }
    private static object Invoke(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    private static void Set(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    private static object Get(object target, string field) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    private sealed class AimTestDamageable : MonoBehaviour, IDamageable
    {
        public bool ApplyDamage(int amount) => true;
    }
}
