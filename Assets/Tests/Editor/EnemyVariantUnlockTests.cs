using System.Reflection;
using NUnit.Framework;
using UnityEditor;

public sealed class EnemyVariantUnlockTests
{
    private const string ConfigPath = "Assets/ScriptableObjects/Spawning/DefaultEnemySpawnRoulette.asset";
    private static readonly EnemySpawnKind[] Variants = {
        EnemySpawnKind.HellfireSlime, EnemySpawnKind.BomberDrone, EnemySpawnKind.ShockerBot
    };

    [SetUp]
    [TearDown]
    public void ResetRun() => RunSessionStats.Reset();

    [Test]
    public void FirstBossOpensRegularVariantPoolAndNewRunRelocksIt()
    {
        var roulette = new EnemySpawnRoulette(AssetDatabase.LoadAssetAtPath<EnemySpawnRouletteConfig>(ConfigPath));
        foreach (var variant in Variants)
            Assert.That(roulette.GetEffectiveWeights(RunSessionStats.SecondsSinceFirstBossDefeat).ContainsKey(variant), Is.False);

        RunSessionStats.RegisterBossKill();
        Assert.That(RunSessionStats.SecondsSinceFirstBossDefeat, Is.EqualTo(0f).Within(0.01f));
        var weights = roulette.GetEffectiveWeights(RunSessionStats.SecondsSinceFirstBossDefeat);
        foreach (var variant in Variants)
            Assert.That(weights[variant], Is.EqualTo(4));

        RunSessionStats.Reset();
        Assert.That(RunSessionStats.SecondsSinceFirstBossDefeat, Is.Null);
    }

    [Test]
    public void SubsequentBossDoesNotRestartVariantTimer()
    {
        RunSessionStats.RegisterBossKill();
        var firstBoss = typeof(RunSessionStats).GetField("_firstBossDefeatedAt", BindingFlags.NonPublic | BindingFlags.Static);
        firstBoss.SetValue(null, RunSessionStats.ElapsedSeconds - 120f);
        RunSessionStats.RegisterBossKill();
        Assert.That(RunSessionStats.BossKills, Is.EqualTo(2));
        Assert.That(RunSessionStats.SecondsSinceFirstBossDefeat, Is.EqualTo(120f).Within(.01f));
    }

    [TestCase(119.99f, 4)]
    [TestCase(120f, 8)]
    [TestCase(240f, 12)]
    public void VariantWeightsGrowAtConfiguredIntervalsWithoutChangingNormals(float elapsed, int expected)
    {
        var roulette = new EnemySpawnRoulette(AssetDatabase.LoadAssetAtPath<EnemySpawnRouletteConfig>(ConfigPath));
        var weights = roulette.GetEffectiveWeights(elapsed);
        foreach (var variant in Variants)
            Assert.That(weights[variant], Is.EqualTo(expected));
        Assert.That(weights[EnemySpawnKind.JunkSlime], Is.EqualTo(60));
        Assert.That(weights[EnemySpawnKind.VigilanceDrone], Is.EqualTo(25));
        Assert.That(weights[EnemySpawnKind.ChaserBot], Is.EqualTo(25));
    }
}
