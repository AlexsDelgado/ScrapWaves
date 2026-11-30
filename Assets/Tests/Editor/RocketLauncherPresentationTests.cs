using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class RocketLauncherPresentationTests
{
    private const string ProfilePath = "Assets/ScriptableObjects/WeaponPresentation/RocketLauncherPresentation.asset";

    [Test]
    public void ProductionRocketLauncher_ReferencesCompleteAuthoredProfile()
    {
        WeaponData rocket = AssetDatabase.LoadAssetAtPath<WeaponData>(
            "Assets/ScriptableObjects/WeaponSO/RocketLauncher.asset");
        WeaponData sandbox = AssetDatabase.LoadAssetAtPath<WeaponData>(
            "Assets/Scripts/Weapon/Testing/SO/Sandbox_RocketLauncher.asset");

        Assert.That(rocket, Is.Not.Null);
        Assert.That(sandbox, Is.Not.Null);
        Assert.That(rocket.PresentationProfile, Is.Not.Null);
        Assert.That(sandbox.PresentationProfile, Is.SameAs(rocket.PresentationProfile));
        Assert.That(rocket.PresentationProfile.WeaponType, Is.EqualTo(WeaponType.RocketLauncher));
        Assert.That(rocket.PresentationProfile.HasDuplicateCues, Is.False);

        WeaponPresentationCue[] required =
        {
            WeaponPresentationCue.RocketAutomaticLaunch,
            WeaponPresentationCue.RocketManualLaunch,
            WeaponPresentationCue.RocketActiveLaunch,
            WeaponPresentationCue.RocketClusterLaunch,
            WeaponPresentationCue.RocketClusterDetonation,
            WeaponPresentationCue.RocketFragmentChildImpact,
            WeaponPresentationCue.RocketTargetingLoop,
            WeaponPresentationCue.RocketLockAcquired,
            WeaponPresentationCue.RocketTargetingCancelled,
            WeaponPresentationCue.RocketImpact,
            WeaponPresentationCue.RocketKineticImpact,
            WeaponPresentationCue.RocketFragmentImpact,
            WeaponPresentationCue.RocketKineticStatus,
            WeaponPresentationCue.RocketKillImpact
        };
        for (int i = 0; i < required.Length; i++)
            Assert.That(rocket.PresentationProfile.TryGetCueData(required[i], out _), Is.True, required[i].ToString());
    }

    [Test]
    public void ProductionRocketProjectileArchetypes_AreDistinctAndDensitySafe()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile, Is.Not.Null);
        Assert.That(profile.TryGetProjectileArchetype(ProjectilePresentationArchetypeId.Rocket, out ProjectileArchetypePresentation rocket), Is.True);
        Assert.That(profile.TryGetProjectileArchetype(ProjectilePresentationArchetypeId.FragmentRocket, out ProjectileArchetypePresentation fragment), Is.True);
        Assert.That(profile.TryGetProjectileArchetype(ProjectilePresentationArchetypeId.ClusterRocket, out ProjectileArchetypePresentation cluster), Is.True);

        Assert.That(rocket.Mesh, Is.Not.Null);
        Assert.That(rocket.Material, Is.Not.Null);
        Assert.That(rocket.TrailMaterial, Is.Not.Null);
        Assert.That(rocket.FlightSmokeMaterial, Is.Not.Null);
        Assert.That(rocket.FlightSmokeRate, Is.GreaterThan(0f));
        Assert.That(fragment.LightIntensity, Is.Zero, "Twenty child rockets must not create twenty lights.");
        Assert.That(fragment.FlightSmokeRate, Is.Zero, "Child rockets stay lightweight under cluster density.");
        Assert.That(cluster.FlightSmokeRate, Is.GreaterThan(0f));
        Assert.That(cluster.LocalScale, Is.Not.EqualTo(fragment.LocalScale));
    }

    [Test]
    public void ProductionRocketImpactPrefabs_ContainLayeredMeshesAndParticles()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        WeaponPresentationCue[] impacts =
        {
            WeaponPresentationCue.RocketImpact,
            WeaponPresentationCue.RocketKineticImpact,
            WeaponPresentationCue.RocketFragmentImpact,
            WeaponPresentationCue.RocketKillImpact
        };
        for (int i = 0; i < impacts.Length; i++)
        {
            Assert.That(profile.TryGetCueData(impacts[i], out WeaponPresentationCueData cue), Is.True);
            Assert.That(cue.VfxPrefab, Is.Not.Null, impacts[i].ToString());
            RocketLauncherCueVfx vfx = cue.VfxPrefab.GetComponent<RocketLauncherCueVfx>();
            Assert.That(vfx, Is.Not.Null);
            Assert.That(vfx.RuntimeMeshLayerCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(vfx.RuntimeParticleSystemCount, Is.GreaterThanOrEqualTo(2));
        }
    }

    [TestCase(0.001f, GameFeelQualityLevel.High, false)]
    [TestCase(1f, GameFeelQualityLevel.High, false)]
    [TestCase(4f, GameFeelQualityLevel.High, false)]
    [TestCase(8f, GameFeelQualityLevel.High, false)]
    [TestCase(0.001f, GameFeelQualityLevel.Low, true)]
    [TestCase(1f, GameFeelQualityLevel.Low, true)]
    [TestCase(4f, GameFeelQualityLevel.Low, true)]
    [TestCase(8f, GameFeelQualityLevel.Low, true)]
    public void ProductionRocketMainBlast_ExpandsToCapturedDamageSphereWithoutRingOrParticles(
        float radius, GameFeelQualityLevel quality, bool reducedFlash)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        foreach (WeaponPresentationCue cueId in ExplosionCues)
        {
            Assert.That(profile.TryGetCueData(cueId, out WeaponPresentationCueData cue), Is.True);
            GameObject instance = Object.Instantiate(cue.VfxPrefab);
            try
            {
                instance.transform.SetPositionAndRotation(new Vector3(3f, 2f, -4f), Quaternion.Euler(37f, 51f, 19f));
                RocketLauncherCueVfx vfx = instance.GetComponent<RocketLauncherCueVfx>();
                WeaponPresentationContext context = new(cueId, null, instance.transform.position,
                    instance.transform.forward, explosionRadius: radius, quality: quality,
                    reducedFlash: reducedFlash, reducedFlashIntensity: 0.35f,
                    fragmentConeRange: 7.5f, fragmentConeAngle: 30f);
                vfx.ApplyContext(in context);

                Transform core = instance.transform.Find("Explosion Core");
                Transform authoredCore = cue.VfxPrefab.transform.Find("Explosion Core");
                Assert.That(core.GetComponent<MeshFilter>().sharedMesh,
                    Is.SameAs(authoredCore.GetComponent<MeshFilter>().sharedMesh), "Keep the authored blast artwork.");
                Assert.That(core.GetComponent<Renderer>().sharedMaterial,
                    Is.SameAs(authoredCore.GetComponent<Renderer>().sharedMaterial));

                float lifetime = new SerializedObject(vfx).FindProperty("_lifetime").floatValue;
                foreach (float age in new[] { 0f, 0.06f / lifetime, 0.18f / lifetime, 0.65f })
                {
                    typeof(RocketLauncherCueVfx).GetMethod("ApplyFrame", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(vfx, new object[] { age });
                    // These other layers cannot make this assertion pass: inspect only the solid core mesh.
                    instance.transform.Find("Resolved Damage Footprint").GetComponent<Renderer>().enabled = false;
                    foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
                        particles.GetComponent<Renderer>().enabled = false;
                    float seconds = age * lifetime;
                    float ratio = seconds < .001f ? .08f : seconds < .1f ? .3185185f : 1f;
                    AssertMainBlast(instance, radius * ratio);
                }

                Transform fragments = instance.transform.Find("Forward Mini Explosions");
                if (fragments != null)
                    Assert.That(fragments.localScale, Is.EqualTo(Vector3.one * 7.5f),
                        "The independent fragmentation reach must not inherit the spherical blast size.");
                Assert.That(instance.transform.localScale, Is.EqualTo(Vector3.one));
            }
            finally { Object.DestroyImmediate(instance); }
        }
    }

    [Test]
    public void ProductionRocketMainBlast_PoolReuseRestoresCoverageAfterLargeAndZeroRadius()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile.TryGetCueData(WeaponPresentationCue.RocketImpact, out WeaponPresentationCueData production), Is.True);
        GameObject root = new("Main rocket blast pool test");
        WeaponPresentationCueData cue = new()
        {
            Cue = production.Cue, VfxPrefab = production.VfxPrefab, Duration = production.Duration,
            PrewarmCount = 1, MaxSimultaneous = 1
        };
        WeaponVfxPool pool = new(cue, root.transform);
        PooledWeaponVfx previous = null;
        try
        {
            foreach (float radius in new[] { 8f, 0f, 1f, 4f })
            {
                WeaponPresentationContext context = new(cue.Cue, null, Vector3.zero,
                    new Vector3(1f, 1f, 0.5f), explosionRadius: radius);
                Assert.That(pool.TryPlay(in context, 0f, false, out PooledWeaponVfx current), Is.True);
                if (previous != null) Assert.That(current, Is.SameAs(previous));
                AssertMainBlast(current.gameObject, radius * .08f);
                typeof(RocketLauncherCueVfx).GetMethod("ApplyFrame", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(current.GetComponent<RocketLauncherCueVfx>(), new object[] { .6f });
                AssertMainBlast(current.gameObject, radius);
                pool.Release(current);
                previous = current;
            }
        }
        finally
        {
            pool.ReleaseAll();
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(0f, GameFeelQualityLevel.High)]
    [TestCase(0.001f, GameFeelQualityLevel.Low)]
    [TestCase(0.5f, GameFeelQualityLevel.High)]
    [TestCase(0.5f, GameFeelQualityLevel.Low)]
    [TestCase(1f, GameFeelQualityLevel.High)]
    [TestCase(1f, GameFeelQualityLevel.Low)]
    [TestCase(2f, GameFeelQualityLevel.High)]
    [TestCase(2f, GameFeelQualityLevel.Low)]
    [TestCase(20f, GameFeelQualityLevel.High)]
    [TestCase(20f, GameFeelQualityLevel.Low)]
    public void ProductionRocketImpacts_ShowExactCapturedBlastBoundary(float radius, GameFeelQualityLevel quality)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        foreach (WeaponPresentationCue cueId in ExplosionCues)
        {
            Assert.That(profile.TryGetCueData(cueId, out WeaponPresentationCueData cue), Is.True);
            GameObject instance = Object.Instantiate(cue.VfxPrefab);
            try
            {
                instance.transform.SetPositionAndRotation(new Vector3(3f, 2f, -4f), Quaternion.Euler(37f, 51f, 0f));
                RocketLauncherCueVfx vfx = instance.GetComponent<RocketLauncherCueVfx>();
                WeaponPresentationContext context = new(cueId, null, instance.transform.position,
                    instance.transform.forward, explosionRadius: radius, quality: quality,
                    fragmentConeRange: 7.5f, fragmentConeAngle: 30f);
                vfx.ApplyContext(in context);
                AssertFootprint(instance, radius * .08f * 1.15f);
                typeof(RocketLauncherCueVfx).GetMethod("ApplyFrame", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(vfx, new object[] { 0.6f });
                AssertFootprint(instance, radius * 1.15f);

                Transform fragmentRoot = instance.transform.Find("Forward Mini Explosions");
                if (fragmentRoot != null)
                    Assert.That(fragmentRoot.localScale, Is.EqualTo(Vector3.one * 7.5f),
                        "Resolved fragment range must not also receive the radial explosion scale.");
                Assert.That(instance.transform.localScale, Is.EqualTo(Vector3.one),
                    "Scaling the whole cue would multiply the already resolved fragment range.");
            }
            finally { Object.DestroyImmediate(instance); }
        }
    }

    [TestCase(0.5f, GameFeelQualityLevel.High)]
    [TestCase(0.5f, GameFeelQualityLevel.Low)]
    [TestCase(1f, GameFeelQualityLevel.High)]
    [TestCase(1f, GameFeelQualityLevel.Low)]
    [TestCase(2f, GameFeelQualityLevel.High)]
    [TestCase(2f, GameFeelQualityLevel.Low)]
    [TestCase(20f, GameFeelQualityLevel.High)]
    [TestCase(20f, GameFeelQualityLevel.Low)]
    public void ProductionRocketParticles_ScaleSampledMotionWithoutChangingLifetimeOrBudget(
        float radius, GameFeelQualityLevel quality)
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        foreach (WeaponPresentationCue cueId in ExplosionCues)
        {
            Assert.That(profile.TryGetCueData(cueId, out WeaponPresentationCueData cue), Is.True);
            GameObject reference = Object.Instantiate(cue.VfxPrefab);
            GameObject scaled = Object.Instantiate(cue.VfxPrefab);
            try
            {
                ConfigureParticleSample(reference, cueId, 1f, quality);
                ConfigureParticleSample(scaled, cueId, radius, quality);
                ParticleSystem[] referenceSystems = reference.GetComponentsInChildren<ParticleSystem>(true);
                ParticleSystem[] scaledSystems = scaled.GetComponentsInChildren<ParticleSystem>(true);
                Assert.That(scaledSystems.Length, Is.EqualTo(referenceSystems.Length));
                for (int i = 0; i < referenceSystems.Length; i++)
                {
                    ParticleSystem original = referenceSystems[i];
                    ParticleSystem enlarged = scaledSystems[i];
                    Assert.That(enlarged.main.maxParticles, Is.EqualTo(original.main.maxParticles),
                        "Radius must not increase the quality-controlled particle budget.");
                    ParticleSystem.Particle[] originalParticles = new ParticleSystem.Particle[original.main.maxParticles];
                    ParticleSystem.Particle[] enlargedParticles = new ParticleSystem.Particle[enlarged.main.maxParticles];
                    int count = original.GetParticles(originalParticles);
                    Assert.That(count, Is.GreaterThan(0), original.name);
                    Assert.That(enlarged.GetParticles(enlargedParticles), Is.EqualTo(count), original.name);
                    for (int p = 0; p < count; p++)
                    {
                        Assert.That(Vector3.Distance(enlargedParticles[p].position, originalParticles[p].position * radius),
                            Is.LessThan(0.002f), $"{cueId}/{original.name}: sampled world-space particle position");
                        Assert.That(enlargedParticles[p].remainingLifetime,
                            Is.EqualTo(originalParticles[p].remainingLifetime).Within(0.0001f));
                    }
                    Assert.That(enlarged.transform.localScale, Is.EqualTo(original.transform.localScale * radius),
                        "Local particle scaling also scales the rendered billboard or debris mesh size.");
                }
            }
            finally
            {
                Object.DestroyImmediate(reference);
                Object.DestroyImmediate(scaled);
            }
        }
    }

    [Test]
    public void ProductionRocketImpactPool_LargeThenSmallRestoresAuthoredBaselinesAndQuality()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        foreach (WeaponPresentationCue cueId in ExplosionCues)
        {
            Assert.That(profile.TryGetCueData(cueId, out WeaponPresentationCueData production), Is.True);
            GameObject root = new("Rocket impact pool test");
            WeaponPresentationCueData cue = new()
            {
                Cue = cueId, VfxPrefab = production.VfxPrefab, Duration = production.Duration,
                PrewarmCount = 1, MaxSimultaneous = 1
            };
            WeaponVfxPool pool = new(cue, root.transform);
            try
            {
                WeaponPresentationContext large = new(cueId, null, Vector3.zero, Vector3.forward,
                    explosionRadius: 20f, quality: GameFeelQualityLevel.Low);
                Assert.That(pool.TryPlay(in large, 0f, false, out PooledWeaponVfx first), Is.True);
                RocketLauncherCueVfx vfx = first.GetComponent<RocketLauncherCueVfx>();
                typeof(RocketLauncherCueVfx).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(vfx, null);
                pool.Release(first);
                WeaponPresentationContext small = new(cueId, null, Vector3.zero, Vector3.forward,
                    explosionRadius: 0.5f, quality: GameFeelQualityLevel.High);
                Assert.That(pool.TryPlay(in small, 1f, false, out PooledWeaponVfx second), Is.True);
                Assert.That(second, Is.SameAs(first));
                AssertFootprint(second.gameObject, 0.5f * .08f * 1.15f);
                ParticleSystem[] authored = production.VfxPrefab.GetComponentsInChildren<ParticleSystem>(true);
                ParticleSystem[] reused = second.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < authored.Length; i++)
                {
                    Assert.That(reused[i].transform.localScale, Is.EqualTo(authored[i].transform.localScale * 0.5f));
                    Assert.That(reused[i].transform.localPosition, Is.EqualTo(authored[i].transform.localPosition * 0.5f));
                    Assert.That(reused[i].main.maxParticles, Is.EqualTo(authored[i].main.maxParticles));
                }
                SerializedObject asset = new(production.VfxPrefab.GetComponent<RocketLauncherCueVfx>());
                SerializedProperty roots = asset.FindProperty("_animatedRoots");
                float expectedScale = asset.FindProperty("_size").floatValue *
                    asset.FindProperty("_explosionRadiusMultiplier").floatValue * 0.5f *
                    asset.FindProperty("_scaleOverLife").animationCurveValue.Evaluate(0f);
                for (int i = 0; i < roots.arraySize; i++)
                {
                    Transform authoredRoot = (Transform)roots.GetArrayElementAtIndex(i).objectReferenceValue;
                    if (authoredRoot.name == "Explosion Core")
                        continue; // The main volume follows the captured damage sphere, not decorative expansion.
                    Transform reusedRoot = second.transform.Find(authoredRoot.name);
                    Assert.That(Vector3.Distance(reusedRoot.localScale, authoredRoot.localScale * expectedScale),
                        Is.LessThan(0.0001f), "Validation/pool reuse must not recapture an animated scale as authored.");
                }
                AssertMainBlast(second.gameObject, 0.5f * .08f);
            }
            finally
            {
                pool.ReleaseAll();
                Object.DestroyImmediate(root);
            }
        }
    }

    private static readonly WeaponPresentationCue[] ExplosionCues =
    {
        WeaponPresentationCue.RocketImpact, WeaponPresentationCue.RocketKineticImpact,
        WeaponPresentationCue.RocketFragmentImpact, WeaponPresentationCue.RocketFragmentChildImpact,
        WeaponPresentationCue.RocketKillImpact, WeaponPresentationCue.RocketClusterDetonation
    };

    private static void ConfigureParticleSample(GameObject instance, WeaponPresentationCue cueId,
        float radius, GameFeelQualityLevel quality)
    {
        instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        WeaponPresentationContext context = new(cueId, null, Vector3.zero, Vector3.forward,
            explosionRadius: radius, quality: quality);
        instance.GetComponent<RocketLauncherCueVfx>().ApplyContext(in context);
        instance.SetActive(true);
        foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.useAutoRandomSeed = false;
            particles.randomSeed = 1421;
            particles.Simulate(0.2f, false, true, true);
        }
    }

    [Test]
    public void FallbackImpactStyles_ResetOnReuse_AndGrowFaintExteriorRings()
    {
        GameObject root = new("Fallback impact test");
        try
        {
            var effect = root.AddComponent<ExplosionRadiusVfx>();
            effect.ActivateFromPool(Vector3.zero, 6f, .42f, Color.white, null, ExplosionRadiusVfx.ImpactStyle.Rocket);
            var edge = root.transform.Find("Explosion Radius").GetComponent<LineRenderer>();
            var wave = root.transform.Find("Explosion Shockwave").GetComponent<LineRenderer>();
            Assert.That(edge.enabled, Is.True);
            Assert.That(wave.GetPosition(0).x, Is.EqualTo(6f * .08f).Within(.001f));
            typeof(ExplosionRadiusVfx).GetMethod("UpdateRings", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(effect, new object[] { .2f / .42f });
            Assert.That(edge.enabled, Is.True);
            Assert.That(wave.GetPosition(0).x, Is.EqualTo(6f).Within(.001f));

            effect.ActivateFromPool(Vector3.zero, 2f, .42f, Color.white, null, ExplosionRadiusVfx.ImpactStyle.Mortar);
            Assert.That(edge.enabled, Is.True);
            Assert.That(edge.startColor.a, Is.EqualTo(.16f).Within(.005f));
            Assert.That(edge.GetPosition(0).x, Is.EqualTo(2f * .08f * 1.18f).Within(.001f));
            effect.ActivateFromPool(Vector3.zero, 4f, .42f, Color.white, null);
            Assert.That(edge.startColor.a, Is.EqualTo(.7f).Within(.005f));
            Assert.That(edge.GetPosition(0).x, Is.EqualTo(4f).Within(.001f));
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static void AssertFootprint(GameObject instance, float radius)
    {
        Transform footprint = instance.transform.Find("Resolved Damage Footprint");
        Assert.That(footprint, Is.Not.Null);
        MeshRenderer renderer = footprint.GetComponent<MeshRenderer>();
        Assert.That(renderer.enabled, Is.EqualTo(radius > 0f), "The expanding ring is visible only for a positive radius.");
        Assert.That(footprint.position.y - instance.transform.position.y, Is.EqualTo(0.02f).Within(0.0001f),
            "The anti-flicker offset must remain a constant world distance, including pooled reuse.");
        if (radius <= 0f) return;
        Vector3[] vertices = footprint.GetComponent<MeshFilter>().sharedMesh.vertices;
        for (int i = 0; i < vertices.Length; i += 2)
        {
            Vector3 edge = footprint.TransformPoint(vertices[i]) - instance.transform.position;
            Assert.That(edge.y, Is.EqualTo(0.02f).Within(0.0001f), "Flight direction must not tilt the blast plane.");
            Assert.That(new Vector2(edge.x, edge.z).magnitude, Is.EqualTo(radius).Within(0.0001f));
        }
        MaterialPropertyBlock properties = new();
        renderer.GetPropertyBlock(properties);
        Assert.That(properties.GetFloat("_VertexJitter"), Is.Zero,
            "The shared shader must not move the resolved damage boundary.");
    }

    private static void AssertMainBlast(GameObject instance, float radius)
    {
        Transform core = instance.transform.Find("Explosion Core");
        Assert.That(core, Is.Not.Null, "The test must measure the main explosion, not the radius ring or debris.");
        Renderer renderer = core.GetComponent<Renderer>();
        Assert.That(renderer.enabled, Is.EqualTo(radius > 0f), "A zero-radius shot must not leave a visible blast volume.");
        if (radius <= 0f) return;

        Mesh mesh = core.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = mesh.vertices;
        float tolerance = Mathf.Max(0.00001f, radius * 0.001f);
        float greatestRadius = 0f;
        float[] horizontalSupport = new float[12];
        float[] axisSupport = new float[6];
        foreach (Vector3 vertex in vertices)
        {
            Vector3 relative = core.TransformPoint(vertex) - instance.transform.position;
            greatestRadius = Mathf.Max(greatestRadius, relative.magnitude);
            Assert.That(relative.magnitude, Is.LessThanOrEqualTo(radius + tolerance),
                "The bright volume must not imply damage beyond the captured sphere.");
            for (int direction = 0; direction < horizontalSupport.Length; direction++)
            {
                float angle = direction * Mathf.PI * 2f / horizontalSupport.Length;
                float support = Vector3.Dot(relative, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
                horizontalSupport[direction] = Mathf.Max(horizontalSupport[direction], support);
            }
            axisSupport[0] = Mathf.Max(axisSupport[0], relative.x);
            axisSupport[1] = Mathf.Max(axisSupport[1], -relative.x);
            axisSupport[2] = Mathf.Max(axisSupport[2], relative.y);
            axisSupport[3] = Mathf.Max(axisSupport[3], -relative.y);
            axisSupport[4] = Mathf.Max(axisSupport[4], relative.z);
            axisSupport[5] = Mathf.Max(axisSupport[5], -relative.z);
        }
        Assert.That(greatestRadius, Is.EqualTo(radius).Within(tolerance));
        foreach (float support in horizontalSupport)
            Assert.That(support, Is.GreaterThanOrEqualTo(radius * 0.97f - tolerance),
                "The main blast must fill the damage footprint in every direction, allowing mesh faceting.");
        foreach (float support in axisSupport)
            Assert.That(support, Is.GreaterThanOrEqualTo(radius * 0.97f - tolerance),
                "A flat marker or stretched sliver cannot stand in for the damage volume.");

        MaterialPropertyBlock properties = new();
        renderer.GetPropertyBlock(properties);
        Assert.That(properties.GetFloat("_VertexJitter"), Is.Zero,
            "Shader displacement must not make the measured bright envelope exceed the damage sphere.");
        Assert.That(properties.GetColor("_BaseColor").a, Is.GreaterThan(0f));
        Assert.That(properties.GetFloat("_EmissionIntensity"), Is.GreaterThan(0f),
            "Reduced flash may reduce brightness, but must retain a visible main volume.");
    }

    [Test]
    public void FragmentationImpact_PresentsTheSameForwardConeAsDamage()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        Assert.That(profile.TryGetCueData(
            WeaponPresentationCue.RocketFragmentImpact,
            out WeaponPresentationCueData fragmentImpact), Is.True);

        Transform root = fragmentImpact.VfxPrefab.transform;
        Transform explosionRadius = root.Find("Explosion Radius");
        Transform forwardMiniExplosions = root.Find("Forward Mini Explosions");
        Assert.That(explosionRadius, Is.Not.Null, "The central blast must show the real explosion radius.");
        Assert.That(explosionRadius.localScale, Is.EqualTo(Vector3.one * 2f));
        Assert.That(root.Find("Pressure Front"), Is.Not.Null, "The Fragmentation impact still needs a regular explosion.");
        Assert.That(forwardMiniExplosions, Is.Not.Null);
        Assert.That(forwardMiniExplosions.childCount, Is.EqualTo(7));
        Assert.That(root.Find("Forward Shrapnel Wedge"), Is.Null);
        Assert.That(root.Find("Forward Shrapnel Core"), Is.Null);

        float furthestVisibleDistance = 0f;
        for (int i = 0; i < forwardMiniExplosions.childCount; i++)
        {
            Transform miniExplosion = forwardMiniExplosions.GetChild(i);
            Vector3 localPosition = miniExplosion.localPosition;
            Assert.That(localPosition.z, Is.GreaterThan(0f));
            MeshFilter[] meshes = miniExplosion.GetComponentsInChildren<MeshFilter>(true);
            for (int meshIndex = 0; meshIndex < meshes.Length; meshIndex++)
            {
                MeshFilter meshFilter = meshes[meshIndex];
                Vector3[] vertices = meshFilter.sharedMesh.vertices;
                for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
                {
                    Vector3 point = forwardMiniExplosions.InverseTransformPoint(
                        meshFilter.transform.TransformPoint(vertices[vertexIndex]));
                    point.y = 0f;
                    float distance = point.magnitude;
                    furthestVisibleDistance = Mathf.Max(furthestVisibleDistance, distance);
                    bool insideMainExplosion = distance <= 0.25f + 0.001f;
                    bool insideForwardCone = distance <= 1f + 0.001f &&
                                             (distance <= 0.0001f ||
                                              Vector3.Angle(Vector3.forward, point) <= 22.5f + 0.001f);
                    Assert.That(insideMainExplosion || insideForwardCone, Is.True,
                        $"{miniExplosion.name}/{meshFilter.name} extends beyond both damage areas.");
                }
            }
        }
        Assert.That(furthestVisibleDistance, Is.GreaterThanOrEqualTo(0.98f),
            "The final mini explosion should visually reach the end of the damage cone.");

        SerializedObject fragmentVfx = new(fragmentImpact.VfxPrefab.GetComponent<RocketLauncherCueVfx>());
        Assert.That(fragmentVfx.FindProperty("_size").floatValue, Is.EqualTo(1f).Within(0.001f));
        Assert.That(fragmentVfx.FindProperty("_explosionRadiusMultiplier").floatValue,
            Is.EqualTo(1f).Within(0.001f));
        Assert.That(fragmentVfx.FindProperty("_forwardConeRangeMultiplier").floatValue,
            Is.EqualTo(4f).Within(0.001f));

        ParticleSystem debris = root.Find("Sparks and Mesh Debris").GetComponent<ParticleSystem>();
        Assert.That(debris.shape.shapeType, Is.EqualTo(ParticleSystemShapeType.Cone));
        Assert.That(debris.shape.angle, Is.EqualTo(22.5f).Within(0.01f));

        Assert.That(profile.TryGetCueData(
            WeaponPresentationCue.RocketClusterDetonation,
            out WeaponPresentationCueData clusterDetonation), Is.True);
        ParticleSystem clusterDebris = clusterDetonation.VfxPrefab.transform
            .Find("Sparks and Mesh Debris")
            .GetComponent<ParticleSystem>();
        Assert.That(clusterDebris.shape.shapeType, Is.EqualTo(ParticleSystemShapeType.Sphere),
            "The active casing still needs a radial cue because its child rockets fan out radially.");
        Assert.That(clusterDetonation.VfxPrefab.transform.Find("Forward Mini Explosions"), Is.Null);

        Assert.That(profile.TryGetCueData(
            WeaponPresentationCue.RocketFragmentChildImpact,
            out WeaponPresentationCueData childImpact), Is.True);
        Assert.That(childImpact.VfxPrefab, Is.SameAs(fragmentImpact.VfxPrefab));
        Assert.That(childImpact.MinReplayInterval, Is.Zero,
            "Simultaneous ability child impacts must not suppress one another.");
        Assert.That(childImpact.MaxSimultaneous, Is.EqualTo(20));
        Assert.That(childImpact.AudioClips, Is.Empty,
            "The dedicated child cue keeps every visual without stacking twenty impact sounds.");
        Assert.That(childImpact.CameraPositionImpulse, Is.EqualTo(Vector3.zero));
        Assert.That(childImpact.CameraRotationImpulse, Is.EqualTo(Vector3.zero));
        Assert.That(childImpact.CameraFovKick, Is.Zero);
    }

    [Test]
    public void WorldSpaceVfx_DetachesFromMovingPresentationRootAndStaysAtImpact()
    {
        GameObject movingPresentationRoot = new("Moving Player Presentation Root");
        GameObject prefab = new("World Impact VFX");
        prefab.AddComponent<PooledWeaponVfx>();
        WeaponPresentationCueData cue = new()
        {
            Cue = WeaponPresentationCue.RocketFragmentImpact,
            VfxPrefab = prefab,
            Duration = 0.5f,
            PrewarmCount = 1,
            MaxSimultaneous = 1
        };

        try
        {
            WeaponVfxPool pool = new(cue, movingPresentationRoot.transform);
            Vector3 impactPosition = new(4f, 0f, 6f);
            WeaponPresentationContext context = new(
                cue.Cue,
                null,
                impactPosition,
                Vector3.forward);

            Assert.That(pool.TryPlay(in context, 0f, false, out PooledWeaponVfx instance), Is.True);
            Assert.That(instance.transform.parent, Is.Null);
            Assert.That(instance.transform.position, Is.EqualTo(impactPosition));

            movingPresentationRoot.transform.position = new Vector3(20f, 0f, 20f);
            Assert.That(instance.transform.position, Is.EqualTo(impactPosition),
                "World impacts must remain at the collision point when the player moves.");

            pool.ReleaseAll();
            Assert.That(instance.transform.parent, Is.SameAs(movingPresentationRoot.transform));
        }
        finally
        {
            Object.DestroyImmediate(movingPresentationRoot);
            Object.DestroyImmediate(prefab);
        }
    }

    [Test]
    public void FragmentationAbility_AllTwentyChildImpactsCanPresentSimultaneously()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        GameObject runtimeRoot = new("Ability Child Impact Presentation Root");
        CombatFeedbackDirector director = null;
        try
        {
            GameFeelRuntimeOptions options = new()
            {
                AudioEnabled = false,
                CameraFeedbackEnabled = false,
                HitStopEnabled = false,
                EnemyReactionEnabled = false
            };
            director = new CombatFeedbackDirector(
                profile,
                runtimeRoot.transform,
                null,
                null,
                options,
                new CameraFeedbackController(),
                new HitStopController(),
                1,
                1f);

            for (int i = 0; i < 20; i++)
            {
                WeaponPresentationContext impact = new(
                    WeaponPresentationCue.RocketFragmentChildImpact,
                    null,
                    new Vector3(i, 0f, 4f),
                    Vector3.forward,
                    isAbility: true,
                    explosionRadius: 1f);
                Assert.That(director.EmitLegacy(in impact, 1f, 10f), Is.True,
                    $"Ability child impact {i + 1} was suppressed.");
            }

            Assert.That(director.ActiveVfxCount, Is.EqualTo(20));
        }
        finally
        {
            director?.StopAll();
            Object.DestroyImmediate(runtimeRoot);
        }
    }

    [Test]
    public void RocketFeedbackBindings_DistinguishBaseKineticAndFragmentation()
    {
        WeaponPresentationProfile profile = AssetDatabase.LoadAssetAtPath<WeaponPresentationProfile>(ProfilePath);
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ScriptableObjects/WeaponSO/RocketLauncher.asset");
        WeaponInstance instance = new() { Data = data, Level = 6, State = WeaponState.Manual };

        instance.SelectedPath = WeaponUpgradePath.None;
        AssertResolved(profile, WeaponFeedbackEvent.ProjectileImpact, instance, WeaponPresentationCue.RocketImpact);
        instance.SelectedPath = WeaponUpgradePath.PathA;
        AssertResolved(profile, WeaponFeedbackEvent.ProjectileImpact, instance, WeaponPresentationCue.RocketKineticImpact);
        instance.SelectedPath = WeaponUpgradePath.PathB;
        AssertResolved(profile, WeaponFeedbackEvent.ProjectileImpact, instance, WeaponPresentationCue.RocketFragmentImpact);
        AssertResolved(profile, WeaponFeedbackEvent.ShotFired, instance, WeaponPresentationCue.RocketManualLaunch);
    }

    [Test]
    public void RepeatLockMarker_UsesDistinctCountAndBracketGeometry()
    {
        GameObject target = new("Elite Lock Target");
        RocketTargetMarkerVfx marker = null;
        try
        {
            marker = RocketTargetMarkerVfx.Create(target.transform, 0.7f, 3);
            Assert.That(marker, Is.Not.Null);
            Assert.That(marker.LockCount, Is.EqualTo(3));
            Assert.That(marker.GetComponentsInChildren<LineRenderer>(true), Has.Length.EqualTo(5));
            marker.SetLockCount(1);
            Assert.That(marker.LockCount, Is.EqualTo(1));
        }
        finally
        {
            if (marker != null)
                Object.DestroyImmediate(marker.gameObject);
            Object.DestroyImmediate(target);
        }
    }

    [Test]
    public void AuthoredRocketExplosion_EmitsImpactDamageAndKineticStatusAtDetonation()
    {
        // EditMode does not run the challenge tracker's gameplay bootstrap.
        var trackerProperty = typeof(ChallengeProgressTracker).GetProperty(nameof(ChallengeProgressTracker.Instance));
        var previousTracker = ChallengeProgressTracker.Instance;
        GameObject trackerOwner = null;
        if (previousTracker == null)
        {
            trackerOwner = new GameObject("Rocket feedback test tracker");
            trackerProperty.SetValue(null, trackerOwner.AddComponent<ChallengeProgressTracker>());
        }
        GameObject projectileObject = new("Semantic Rocket");
        GameObject target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        try
        {
            projectileObject.AddComponent<Rigidbody>();
            projectileObject.AddComponent<SphereCollider>();
            Projectile projectile = projectileObject.AddComponent<Projectile>();
            target.transform.position = Vector3.right;
            TestDamageable damageable = target.AddComponent<TestDamageable>();
            RecordingFeedbackSink sink = new();
            Vector3 launchDirection = new Vector3(0f, 1f, 1f).normalized;
            WeaponFeedbackContext context = new(
                null,
                WeaponFeedbackMode.Manual,
                0f,
                projectileObject.transform.position,
                launchDirection,
                explosionRadius: 3f);

            projectile.ConfigurePooled(2f, 12, 0f);
            projectile.Launch(launchDirection);
            projectile.ConfigureExplosion(3f, 0.5f);
            projectile.ConfigureFragmentCone(45f, 12f, 0.5f);
            projectile.ConfigureDamageAmplifierOnExplosion(1.2f, 5f);
            projectile.ConfigureFeedback(sink, in context, replaceExplosionVfx: true);
            Physics.SyncTransforms();

            MethodInfo applyExplosion = typeof(Projectile).GetMethod(
                "ApplyExplosionDamage",
                BindingFlags.Instance | BindingFlags.NonPublic);
            applyExplosion.Invoke(projectile, null);

            Assert.That(damageable.TotalDamage, Is.GreaterThan(0));
            Assert.That(sink.ImpactCount, Is.EqualTo(1));
            Assert.That(sink.DamageCount, Is.EqualTo(1));
            Assert.That(sink.StatusCount, Is.EqualTo(1));
            Assert.That(sink.LastImpact.ImpactPosition, Is.EqualTo(projectileObject.transform.position));
            Assert.That(sink.LastImpact.Direction.y, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(Vector3.Angle(sink.LastImpact.Direction, Vector3.forward), Is.LessThan(0.01f),
                "Fragment feedback must use the same ground-plane forward direction as cone damage.");
        }
        finally
        {
            Object.DestroyImmediate(projectileObject);
            Object.DestroyImmediate(target);
            if (trackerOwner != null)
            {
                trackerProperty.SetValue(null, previousTracker);
                Object.DestroyImmediate(trackerOwner);
            }
        }
    }

    private static void AssertResolved(
        WeaponPresentationProfile profile,
        WeaponFeedbackEvent feedbackEvent,
        WeaponInstance instance,
        WeaponPresentationCue expected)
    {
        WeaponFeedbackContext context = new(
            instance,
            WeaponFeedbackMode.Manual,
            0f,
            Vector3.zero,
            Vector3.forward,
            explosionRadius: 2f);
        Assert.That(profile.TryResolveCue(feedbackEvent, in context, out WeaponPresentationCueData cue), Is.True);
        Assert.That(cue.Cue, Is.EqualTo(expected));
    }

    private sealed class TestDamageable : MonoBehaviour, IAuthoritativeDamageable
    {
        private int _health = 100000;

        public int TotalDamage { get; private set; }

        public bool ApplyDamage(int amount)
        {
            DamageRequest request = new(amount, amount, DamageChannel.Direct);
            return ApplyDamage(in request).Applied;
        }

        public DamageApplicationResult ApplyDamage(in DamageRequest request)
        {
            int before = _health;
            int after = Mathf.Max(0, before - request.ModifiedDamage);
            _health = after;
            TotalDamage += before - after;
            return DamageApplicationResult.FromHealthDelta(in request, before, after);
        }
    }

    private sealed class RecordingFeedbackSink : IWeaponFeedbackSink
    {
        public int ImpactCount { get; private set; }
        public int DamageCount { get; private set; }
        public int StatusCount { get; private set; }
        public WeaponFeedbackContext LastImpact { get; private set; }

        public void Emit(in WeaponPresentationContext context) { }
        public WeaponPresentationLoopHandle BeginLoop(in WeaponPresentationContext context) => default;
        public void UpdateLoop(WeaponPresentationLoopHandle handle, in WeaponPresentationContext context) { }
        public void EndLoop(WeaponPresentationLoopHandle handle, in WeaponPresentationContext context) { }
        public void OnChargeStarted(in WeaponFeedbackContext context) { }
        public void OnChargeUpdated(in WeaponFeedbackContext context, float normalizedProgress) { }
        public void OnChargeCancelled(in WeaponFeedbackContext context) { }
        public void OnShotFired(in WeaponFeedbackContext context) { }
        public void OnSustainedFireStarted(in WeaponFeedbackContext context) { }
        public void OnSustainedFireStopped(in WeaponFeedbackContext context) { }
        public void OnProjectileImpact(in WeaponFeedbackContext context)
        {
            ImpactCount++;
            LastImpact = context;
        }
        public void OnDamageConfirmed(in WeaponFeedbackContext context) => DamageCount++;
        public void OnStatusApplied(in WeaponFeedbackContext context) => StatusCount++;
        public void OnAmmoEmpty(in WeaponFeedbackContext context) { }
        public void OnHeatThresholdCrossed(in WeaponFeedbackContext context, float normalizedThreshold) { }
        public void ConfigureProjectile(
            Projectile projectile,
            ProjectilePresentationArchetypeId archetype,
            in WeaponFeedbackContext context) { }
    }
}
