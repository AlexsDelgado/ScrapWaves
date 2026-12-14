using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class DifficultyManagerTests
{
    [Test]
    public void CurrentIntensity_TraversesCurveAtConfiguredRampSpeed()
    {
        GameObject go = new("DifficultyManagerTest");
        DifficultyManager manager = go.AddComponent<DifficultyManager>();
        AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 20f, 1f);

        SetPrivateField(manager, "_intensityOverMinutesAfterStart", curve);
        SetPrivateField(manager, "_difficultyRampSpeedMultiplier", 3.5f);
        SetPrivateField(manager, "_scalingStartDelaySeconds", Time.timeSinceLevelLoad - 120f);

        Assert.That(manager.CurrentIntensity, Is.EqualTo(0.35f).Within(0.001f));

        Object.DestroyImmediate(go);
    }

    [Test]
    public void GetEnemyHealthMultiplier_ReachesConfiguredTenTimesHealthAtFullIntensity()
    {
        GameObject go = new("DifficultyManagerHealthTest");
        DifficultyManager manager = go.AddComponent<DifficultyManager>();

        SetPrivateField(manager, "_intensityOverMinutesAfterStart", AnimationCurve.Linear(0f, 0f, 1f, 1f));
        SetPrivateField(manager, "_difficultyRampSpeedMultiplier", 1f);
        SetPrivateField(manager, "_scalingStartDelaySeconds", Time.timeSinceLevelLoad - 120f);
        SetPrivateField(manager, "_maxEnemyHealthMultiplier", 10f);

        Assert.That(manager.GetEnemyHealthMultiplier(), Is.EqualTo(10f).Within(0.001f));

        Object.DestroyImmediate(go);
    }

    [TestCase(0f, 0f)]
    [TestCase(29f, 0f)]
    [TestCase(30f, 0f)]
    [TestCase(1200f, 1f)]
    [TestCase(1500f, 1.2f)]
    [TestCase(1800f, 1.5f)]
    [TestCase(2400f, 2f)]
    [TestCase(2700f, 2.2f)]
    [TestCase(3600f, 3f)]
    public void GameplayProfile_RepeatsAtRunClockMilestones(float elapsed, float expected)
    {
        var go = new GameObject("Timed difficulty");
        float originalStart = (float)RunStart.GetValue(null);
        try
        {
            var manager = go.AddComponent<DifficultyManager>();
            manager.SetProfile(LoadGameplayProfile());
            SetRunClock(elapsed);
            Assert.That(manager.CurrentIntensity, Is.EqualTo(expected).Within(0.0001f));
        }
        finally
        {
            RunStart.SetValue(null, originalStart);
            Object.DestroyImmediate(go);
        }
    }

    [TestCase(1200f, 1f)]
    [TestCase(2400f, 2f)]
    public void GameplayProfile_HasNoJumpOrResetAcrossCycleBoundary(float boundary, float expected)
    {
        var go = new GameObject("Timed difficulty boundary");
        float originalStart = (float)RunStart.GetValue(null);
        try
        {
            var manager = go.AddComponent<DifficultyManager>();
            manager.SetProfile(LoadGameplayProfile());
            SetRunClock(boundary - 5f);
            Assert.That(manager.CurrentIntensity, Is.InRange(expected - 0.001f, expected));
            SetRunClock(boundary + 5f);
            Assert.That(manager.CurrentIntensity, Is.InRange(expected, expected + 0.001f));
        }
        finally
        {
            RunStart.SetValue(null, originalStart);
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void GameplayProfile_LateSpawnsScaleWithoutChangingAnExistingBoss()
    {
        var go = new GameObject("Timed difficulty spawn");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Stalker.prefab");
        Assert.That(prefab, Is.Not.Null);
        var firstBoss = Object.Instantiate(prefab, go.transform);
        var lateBoss = Object.Instantiate(prefab, go.transform);
        float originalStart = (float)RunStart.GetValue(null);
        try
        {
            var manager = go.AddComponent<DifficultyManager>();
            manager.SetProfile(LoadGameplayProfile());
            var firstHealth = firstBoss.GetComponent<EnemyHealth>();
            var lateHealth = lateBoss.GetComponent<EnemyHealth>();
            Assert.That(firstHealth, Is.Not.Null);
            Assert.That(lateHealth, Is.Not.Null);
            const int baseHp = 100;
            firstHealth.ApplyConfiguredMaxHealth(baseHp);
            lateHealth.ApplyConfiguredMaxHealth(baseHp);

            SetRunClock(1200f);
            manager.ApplySpawnModifiers(firstBoss);
            Assert.That(firstHealth.MaxHealth, Is.EqualTo(1000));

            SetRunClock(2400f);
            manager.ApplySpawnModifiers(lateBoss);
            Assert.That(lateHealth.MaxHealth, Is.EqualTo(1900));
            Assert.That(lateHealth.CurrentHealth, Is.EqualTo(1900));
            Assert.That(firstHealth.MaxHealth, Is.EqualTo(1000));
            Assert.That(lateBoss.GetComponent<EnemyOutgoingDamageScale>().Multiplier, Is.EqualTo(1.7f).Within(0.001f));
            Assert.That(manager.GetEnemyMoveSpeedMultiplier(), Is.EqualTo(4f).Within(0.001f));
            Assert.That(manager.GetSpawnCountMultiplier(), Is.EqualTo(5f).Within(0.001f));
        }
        finally
        {
            RunStart.SetValue(null, originalStart);
            Object.DestroyImmediate(go);
        }
    }

    private static readonly FieldInfo RunStart = typeof(RunSessionStats)
        .GetField("_runStartTime", BindingFlags.Static | BindingFlags.NonPublic);

    private static void SetRunClock(float elapsed) => RunStart.SetValue(null, Time.time - elapsed);

    private static SpawnBalanceProfile LoadGameplayProfile()
    {
        var profile = AssetDatabase.LoadAssetAtPath<SpawnBalanceProfile>("Assets/Data/Balance/SpawnBalanceProfile.asset");
        Assert.That(profile, Is.Not.Null);
        return profile;
    }


    private static void SetPrivateField<T>(object instance, string fieldName, T value)
    {
        FieldInfo field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        field.SetValue(instance, value);
    }
}
