using System.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class VictoryProgressionTests
{
    [Test]
    public void TitleScreenHasNoAdvancementOrUnlockCheats()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScreen.unity");
        try
        {
            var roots = scene.GetRootGameObjects();
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<DebugAdvancementTool>(true)), Is.Empty);
            var objectives = roots.SelectMany(root => root.GetComponentsInChildren<ObjectivesMenuUI>(true)).Single();
            using var data = new UnityEditor.SerializedObject(objectives);
            Assert.That(data.FindProperty("_enableDevButtons").boolValue, Is.False);
            Assert.That(data.FindProperty("_devResetProgressButton").objectReferenceValue, Is.Null);
            Assert.That(data.FindProperty("_devMaxUpgradesButton").objectReferenceValue, Is.Null);
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void ReleaseScenesExcludeGameplayCheatsButKeepBalanceTuning()
    {
        string[] releaseScenes = UnityEditor.EditorBuildSettings.scenes.Where(scene => scene.enabled)
            .Select(scene => scene.path).ToArray();
        Assert.That(releaseScenes, Is.EqualTo(new[] { "Assets/Scenes/TitleScreen.unity", "Assets/Scenes/GameplayScene.unity" }));
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(releaseScenes[1]);
        try
        {
            var roots = scene.GetRootGameObjects();
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<DebugSpeedTool>(true)), Is.Empty);
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<DebugInfiniteHealth>(true)), Is.Empty);
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<DebugCrafting>(true)), Is.Empty);
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<DebugUI>(true)), Is.Empty);
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<DebugMonitor>(true))
                .Any(monitor => monitor.enabled), Is.False);
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<BalanceTuningHub>(false)).Any(), Is.True);
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void AdvancementToolTestsVictoriesWithoutReplacingSavedEscapesOrGrantingRewards()
    {
        var go = new GameObject("Advancement test");
        go.SetActive(false);
        try
        {
            var save = go.AddComponent<SaveManager>();
            var tool = go.AddComponent<DebugAdvancementTool>();
            var serialized = new UnityEditor.SerializedObject(tool);
            serialized.FindProperty("_advancement").intValue = 8;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            tool.Apply(save);
            Assert.That(save.TotalEscapes, Is.EqualTo(8));
            save.ReportRunEnded(false, 0, 0, 0f, 100);
            Assert.That(save.TotalEscapes, Is.EqualTo(8));
            save.ReportRunEnded(true, 0, 0, 0f, 100);
            Assert.That(new VictoryTier(save.TotalEscapes).Endless, Is.True);
            Assert.That(save.Scrap, Is.Zero);
            tool.Clear(save);
            Assert.That(save.TotalEscapes, Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [TestCase("Assets/Scenes/TitleScreen.unity", typeof(MenuAdvancementTrack))]
    [TestCase("Assets/Scenes/GameplayScene.unity", typeof(GameManager))]
    public void ProductionSceneReferencesTheSharedAdvancementBalance(string path, System.Type componentType)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(path);
        try
        {
            Component component = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                component = root.GetComponentInChildren(componentType, true);
                if (component != null) break;
            }
            Assert.That(component, Is.Not.Null);
            var field = new UnityEditor.SerializedObject(component).FindProperty("_advancementProfile");
            Assert.That(field.objectReferenceValue, Is.EqualTo(LoadBalance()));
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void EditedProfileControlsBonusesAndBothTextViewsWithoutChangingUnlocks()
    {
        var profile = Object.Instantiate(LoadBalance());
        try
        {
            var profileData = new UnityEditor.SerializedObject(profile);
            var row = profileData.FindProperty("_victory3");
            row.FindPropertyRelative("HealthPercent").floatValue = 12.5f;
            row.FindPropertyRelative("DamagePercent").floatValue = 5f;
            row.FindPropertyRelative("SpeedPercent").floatValue = 0f;
            row.FindPropertyRelative("ScrapGainPercent").floatValue = 12.5f;
            profileData.ApplyModifiedPropertiesWithoutUndo();

            var tier = new VictoryTier(3, profile);
            Assert.That(tier.Hp, Is.EqualTo(1.325f).Within(.0001f));
            Assert.That(tier.Damage, Is.EqualTo(1.15f).Within(.0001f));
            Assert.That(tier.Speed, Is.EqualTo(1.1f).Within(.0001f));
            Assert.That(VictoryTier.ApplyFinal(30f, tier.Hp), Is.EqualTo(39.75f).Within(.0001f));
            Assert.That(tier.CanRotateBenches && tier.BossEnrages(true) && !tier.Endless, Is.True);
            Assert.That(VictoryTier.Describe(3, profile), Is.EqualTo(
                "12.5% extra health on all enemies\n5% extra damage on all enemies\nTinkering Benches now have a growing chance to break after each use\nThe Stalker just got harder!\n+12.5% Scrap gained"));
            Assert.That(MenuAdvancementTrack.DescribeTotal(tier), Does.Contain("+32.5% enemy health"));
            Assert.That(MenuAdvancementTrack.DescribeTotal(tier), Does.Contain("+22.5% Scrap gained"));

            row.FindPropertyRelative("HealthPercent").floatValue = 0f;
            profileData.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(tier.Hp, Is.EqualTo(1.325f).Within(.0001f));
            Assert.That(new VictoryTier(3, profile).Hp, Is.EqualTo(1.2f).Within(.0001f));
            Assert.That(VictoryTier.Describe(3, profile), Does.Not.Contain("extra health"));
        }
        finally
        {
            Object.DestroyImmediate(profile);
        }
    }

    private static AdvancementBalanceProfile LoadBalance()
    {
        var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<AdvancementBalanceProfile>(
            "Assets/Data/Balance/AdvancementBalanceProfile.asset");
        Assert.That(profile, Is.Not.Null);
        return profile;
    }


    [TestCase(0, 1f, 1f, 1f)]
    [TestCase(1, 1.1f, 1.1f, 1f)]
    [TestCase(3, 1.3f, 1.1f, 1.1f)]
    [TestCase(6, 1.6f, 1.2f, 1.2f)]
    [TestCase(9, 1.9f, 1.3f, 1.3f)]
    [TestCase(14, 1.9f, 1.3f, 1.3f)]
    public void EscapeBonusesStackAdditively(int wins, float hp, float damage, float speed)
    {
        var tier = new VictoryTier(wins, LoadBalance());
        Assert.That(tier.Hp, Is.EqualTo(hp).Within(.0001f));
        Assert.That(tier.Damage, Is.EqualTo(damage).Within(.0001f));
        Assert.That(tier.Speed, Is.EqualTo(speed).Within(.0001f));
    }

    [Test]
    public void MetaModifiersOperateOnFinalRunValues()
    {
        Assert.That(VictoryTier.ApplyFinal(10 * 3, new VictoryTier(3).Hp), Is.EqualTo(39f).Within(.0001f));
        Assert.That(VictoryTier.ApplyFinal(15f, 1.15f), Is.EqualTo(17.25f).Within(.0001f));
    }

    [TestCase(1, "10% extra health on all enemies.\n10% extra damage on all enemies")]
    [TestCase(2, "10% extra health on all enemies\n10% extra speed on all enemies")]
    [TestCase(3, "10% extra health on all enemies\nTinkering Benches now have a growing chance to break after each use\nThe Stalker just got harder!")]
    [TestCase(4, "10% extra health on all enemies\n10% extra damage on all enemies")]
    [TestCase(5, "10% extra health on all enemies\n10% extra speed on all enemies")]
    [TestCase(6, "10% extra health on all enemies\nThe Destroyer just got harder!")]
    [TestCase(7, "10% extra health on all enemies\n10% extra damage on all enemies")]
    [TestCase(8, "10% extra health on all enemies\n10% extra speed on all enemies")]
    [TestCase(9, "10% extra health on all enemies\nEndless Mode unlocked!\nSomething rumbles underneath the Scrapyard…")]
    public void AdvancementTooltipsMatchTheDesignTable(int tier, string expected)
    {
        Assert.That(VictoryTier.Describe(tier, LoadBalance()), Is.EqualTo(expected + "\n+5% Scrap gained"));
    }


    [Test]
    public void BenchBossAndEndlessGatesUnlockAtTheirOwnTiers()
    {
        Assert.That(new VictoryTier(2).CanRotateBenches, Is.False);
        Assert.That(new VictoryTier(3).CanRotateBenches, Is.True);
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(2), true, .1f), Is.EqualTo(1f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(3), true, .51f), Is.EqualTo(1f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(3), true, .5f), Is.EqualTo(1.1f).Within(.0001f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(3), true, .25f), Is.EqualTo(1.3f).Within(.0001f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(5), false, .25f), Is.EqualTo(1f));
        Assert.That(VictoryBossTempo.Resolve(new VictoryTier(6), false, .25f), Is.EqualTo(1.3f).Within(.0001f));
        Assert.That(new VictoryTier(8).Endless, Is.False);
        Assert.That(new VictoryTier(9).Endless, Is.True);
    }
}
