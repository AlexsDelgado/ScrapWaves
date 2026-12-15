using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

public sealed class ScrapEconomyTests
{
    private GameObject _fixture;
    private SaveManager _save;
    private SaveManager _previousSave;
    private GameManager _game;
    private GameManager _previousGame;
    private string _savePath;
    private string _directory;

    [SetUp]
    public void SetUp()
    {
        _previousSave = SaveManager.Instance;
        _previousGame = GameManager.Instance;
        _fixture = new GameObject(nameof(ScrapEconomyTests));
        _fixture.SetActive(false);
        _save = _fixture.AddComponent<SaveManager>();
        _game = _fixture.AddComponent<GameManager>();
        WriteProperty(typeof(SaveManager), null, "Instance", _save);
        WriteProperty(typeof(GameManager), null, "Instance", _game);
        _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _savePath = Path.Combine(_directory, "save.json");
        WriteField(_save, "_path", _savePath);
        SetTier(0);
    }

    [TearDown]
    public void TearDown()
    {
        WriteProperty(typeof(SaveManager), null, "Instance", _previousSave);
        WriteProperty(typeof(GameManager), null, "Instance", _previousGame);
        Object.DestroyImmediate(_fixture);
        if (File.Exists(_savePath)) File.Delete(_savePath);
        if (Directory.Exists(_directory)) Directory.Delete(_directory);
    }

    [TestCase(0, 0)]
    [TestCase(1, 500)]
    [TestCase(3, 1500)]
    [TestCase(9, 4500)]
    [TestCase(20, 4500)]
    public void ScrapBonusUsesTheAuthoredAdditiveTiers(int tier, int units)
    {
        Assert.That(new VictoryTier(tier, LoadAdvancement()).ScrapBonusUnits, Is.EqualTo(units));
    }

    [Test]
    public void CatalogLoadsEditableScrapTuningAndOldPayouts()
    {
        var profile = Resources.Load<UnlockCatalog>("Meta/UnlockCatalog").ScrapBalance;
        Assert.That(profile, Is.Not.Null);
        Assert.That(profile, Is.SameAs(AssetDatabase.LoadAssetAtPath<ScrapBalanceProfile>("Assets/Data/Balance/ScrapBalanceProfile.asset")));
        var settings = profile.Settings;
        Assert.That(settings.PickupValue, Is.EqualTo(1));
        Assert.That(settings.DropChance(50), Is.EqualTo(.001f).Within(.0000001f));
        Assert.That(settings.DropChance(100), Is.EqualTo(.002f).Within(.0000001f));
        Assert.That(settings.BossRewardMin, Is.EqualTo(5));
        Assert.That(settings.BossRewardMax, Is.EqualTo(10));
        var inventory = _fixture.AddComponent<MaterialInventory>();
        inventory.Add(MaterialType.SheetMetal, 120);
        inventory.Add(MaterialType.Wiring, 10);
        Assert.That(settings.RunPayout(900, 2, inventory), Is.EqualTo(310));
        Assert.That(settings.RunPayout(25, 0, null), Is.EqualTo(2));
        Assert.That(settings.RunPayout(35, 0, null), Is.EqualTo(4));
        settings.SurvivalSecondsPerScrap = 0;
        settings.ScrapPerRareMaterial = 2;
        Assert.That(settings.RunPayout(900, 2, inventory), Is.EqualTo(190));
    }

    [Test]
    public void FractionalCreditPersistsAndOldSavesStartWithNone()
    {
        File.WriteAllText(_savePath, "{\"Version\":4,\"Scrap\":10}");
        Invoke(_save, "Load");
        Assert.That(_save.Scrap, Is.EqualTo(10));
        SetTier(1);
        for (int i = 0; i < 19; i++) _save.AwardScrap(1);
        Assert.That(_save.Scrap, Is.EqualTo(29));
        _save.SaveNow();
        Invoke(_save, "Load");
        _save.AwardScrap(1);
        Assert.That(_save.Scrap, Is.EqualTo(31));
        _save.AddScrap(-10);
        _save.AddScrap(20);
        Assert.That(_save.Scrap, Is.EqualTo(41));
    }

    [Test]
    public void WinAndItsAchievementPayAtTheStartingTier()
    {
        var achievement = AchievementDefinition.CreateRuntime("scrap-test", "Test", "",
            AchievementConditionType.RunsCompletedTotal, 1, true, null, null, null, 100);
        var nextAchievement = AchievementDefinition.CreateRuntime("scrap-test-next", "Test next", "",
            AchievementConditionType.RunsCompletedTotal, 2, true, null, null, null, 20);
        try
        {
            _save.RegisterRuntimeAchievements(new[] { achievement, nextAchievement });
            _save.ReportRunEnded(true, 0, 0, 0, 100);
            Assert.That(_save.TotalEscapes, Is.EqualTo(1));
            Assert.That(_save.Scrap, Is.EqualTo(200));
            SetTier(_save.TotalEscapes);
            _save.ReportRunEnded(true, 0, 0, 0, 100);
            Assert.That(_save.Scrap, Is.EqualTo(326));
            Assert.That(_save.TotalEscapes, Is.EqualTo(2));
            SetTier(_save.TotalEscapes);
            _save.ReportRunEnded(false, 0, 0, 0, 100);
            Assert.That(_save.Scrap, Is.EqualTo(436));
        }
        finally
        {
            Object.DestroyImmediate(achievement);
            Object.DestroyImmediate(nextAchievement);
        }
    }

    [Test]
    public void PickupAndBossUseTheProfileAndCreditExactlyOnce()
    {
        var profile = ScriptableObject.CreateInstance<ScrapBalanceProfile>();
        var bossObject = new GameObject("Boss");
        bossObject.SetActive(false);
        try
        {
            var settings = profile.Settings;
            settings.ScrapPerPickup = 4;
            settings.BossRewardMin = settings.BossRewardMax = 16;
            WriteField(profile, "_settings", settings);
            WriteField(_save, "_scrapBalance", profile);
            SetTier(1);

            var pickupObject = new GameObject("Scrap pickup");
            pickupObject.transform.SetParent(_fixture.transform, false);
            var pickup = pickupObject.AddComponent<ScrapPickup>();
            var pool = _fixture.AddComponent<ScrapPickupPool>();
            WriteField(pool, "_parent", _fixture.transform);
            pickup.Activate(pool);
            pickup.OnPickedUp();
            pickup.OnPickedUp();
            Assert.That(_save.Scrap, Is.EqualTo(4));
            var bossReward = bossObject.AddComponent<EnemyScrapDrop>();
            Assert.That(WeaponEnemyClassifier.GetKind(bossObject.transform), Is.EqualTo(WeaponEnemyKind.Boss));
            Invoke(bossReward, "OnEnemyDied");
            Assert.That(_save.Scrap, Is.EqualTo(21));
        }
        finally
        {
            Object.DestroyImmediate(bossObject);
            Object.DestroyImmediate(profile);
        }
    }

    [Test]
    public void BothTooltipsShowTheBonusAndLockedNodesStayLocked()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScreen.unity");
        var modalRoot = new GameObject("Test modal", typeof(RectTransform));
        try
        {
            var track = scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<MenuAdvancementTrack>(true))
                .First(view => view != null);
            track.Bind(3, null);
            var objectiveTooltip = (TMP_Text)typeof(MenuAdvancementTrack)
                .GetField("_tooltip", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(track);
            Invoke(track, "ShowTier", 3);
            Assert.That(objectiveTooltip.text, Does.Contain("+5% Scrap gained"));
            Invoke(track, "ShowTier", 4);
            Assert.That(objectiveTooltip.text, Is.EqualTo("Win 1 more run to unlock!"));

            WriteField(_game, "_advancementProfile", LoadAdvancement());
            modalRoot.AddComponent<VictoryAdvancementUI>().Present(3, () => { });
            var modalTooltip = modalRoot.GetComponentsInChildren<TMP_Text>(true)
                .Single(label => label.name == "Advancement tooltip");
            var node = modalRoot.GetComponentsInChildren<EventTrigger>(true).Single(trigger => trigger.name == "Tier 3");
            Assert.That(modalTooltip.gameObject.activeSelf, Is.False);
            node.triggers.Single(e => e.eventID == EventTriggerType.PointerEnter).callback.Invoke(null);
            Assert.That(modalTooltip.text, Does.Contain("+5% Scrap gained"));
            Assert.That(modalTooltip.gameObject.activeSelf, Is.True);
            node.triggers.Single(e => e.eventID == EventTriggerType.PointerExit).callback.Invoke(null);
            Assert.That(modalTooltip.gameObject.activeSelf, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(modalRoot);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private void SetTier(int level) => WriteProperty(typeof(GameManager), _game, "RunTier", new VictoryTier(level, LoadAdvancement()));
    private static AdvancementBalanceProfile LoadAdvancement() =>
        AssetDatabase.LoadAssetAtPath<AdvancementBalanceProfile>("Assets/Data/Balance/AdvancementBalanceProfile.asset");
    private static void WriteField(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    private static void WriteProperty(Type type, object target, string name, object value) =>
        type.GetProperty(name).GetSetMethod(true).Invoke(target, new[] { value });
    private static void Invoke(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
}
