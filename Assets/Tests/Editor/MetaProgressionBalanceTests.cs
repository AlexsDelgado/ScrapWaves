using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class MetaProgressionBalanceTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void ProductionProfileListsEveryShopUpgradeWithUnchangedBonuses()
    {
        var catalog = Resources.Load<UnlockCatalog>("Meta/UnlockCatalog");
        var profile = AssetDatabase.LoadAssetAtPath<MetaProgressionBalanceProfile>(
            "Assets/Data/Balance/MetaProgressionBalanceProfile.asset");
        var prices = Resources.Load<MetaStatUpgradeCosts>("Meta/MetaStatUpgradeCosts");

        Assert.That(profile, Is.Not.Null);
        Assert.That(catalog.MetaProgressionBalance, Is.SameAs(profile));
        var data = new SerializedObject(profile);
        var stats = data.FindProperty("_stats");
        var items = data.FindProperty("_items");
        var shopStats = (StatType[])typeof(MetaUpgradeShopUI).GetField("StatRows", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var profileStats = Enumerable.Range(0, stats.arraySize)
            .Select(i => (StatType)stats.GetArrayElementAtIndex(i).FindPropertyRelative("Stat").intValue);
        var profileItems = Enumerable.Range(0, items.arraySize)
            .Select(i => items.GetArrayElementAtIndex(i).FindPropertyRelative("Item").objectReferenceValue);
        Assert.That(profileStats, Is.EquivalentTo(shopStats));
        Assert.That(profileItems, Is.EquivalentTo(catalog.PassiveItems.Where(item => item.CanMetaUpgrade)));
        Assert.That(shopStats.Select(profile.GetStatPercentPerRank), Is.All.EqualTo(5f));
        Assert.That(catalog.PassiveItems.Select(item => profile.GetItemPercentPerRank(item.UnlockId)), Is.All.EqualTo(10f));
        Assert.That(prices.GetStatUpgradeCost(1), Is.EqualTo(25));
        Assert.That(prices.GetItemUpgradeCost(3), Is.EqualTo(90));
    }

    [Test]
    public void EditedOverridesReachGameplayAndShopPreview()
    {
        var profile = Object.Instantiate(Resources.Load<UnlockCatalog>("Meta/UnlockCatalog").MetaProgressionBalance);
        var owner = new GameObject("Meta balance test");
        owner.SetActive(false);
        var save = owner.AddComponent<SaveManager>();
        var instance = typeof(SaveManager).GetProperty(nameof(SaveManager.Instance));
        var previous = SaveManager.Instance;

        try
        {
            var catalog = Resources.Load<UnlockCatalog>("Meta/UnlockCatalog");
            var item = catalog.PassiveItems.First(candidate => candidate.UnlockedFromStart && candidate.CanMetaUpgrade);
            var serialized = new SerializedObject(profile);
            var stats = serialized.FindProperty("_stats");
            var stat = Enumerable.Range(0, stats.arraySize).Select(stats.GetArrayElementAtIndex)
                .Single(row => row.FindPropertyRelative("Stat").intValue == (int)StatType.MaxHealth);
            stat.FindPropertyRelative("PercentPerRank").floatValue = 7.5f;
            var items = serialized.FindProperty("_items");
            var entry = Enumerable.Range(0, items.arraySize).Select(items.GetArrayElementAtIndex)
                .Single(row => row.FindPropertyRelative("Item").objectReferenceValue == item);
            entry.FindPropertyRelative("PercentPerRank").floatValue = 20f;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            typeof(SaveManager).GetField("_metaProgressionBalance", PrivateInstance).SetValue(save, profile);
            instance.SetValue(null, save);
            save.DevSetMetaStatLevel(StatType.MaxHealth, 2);
            save.DevSetMetaItemUpgradeLevel(item.UnlockId, 2);

            var playerStats = owner.AddComponent<PlayerStats>();
            var player = new SerializedObject(playerStats);
            var definitions = player.FindProperty("_statDefinitions");
            definitions.arraySize = 1;
            definitions.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<StatDefinition>(
                "Assets/ScriptableObjects/PlayerSO/Stats/MaxHealth.asset");
            player.ApplyModifiedPropertiesWithoutUndo();
            typeof(PlayerStats).GetMethod("InitializeStats", PrivateInstance).Invoke(playerStats, null);
            playerStats.AddModifier(new StatModifier(StatType.MaxHealth, 20f, StatUpgradeSource.PassiveItem));
            owner.AddComponent<MetaProgressionApplier>().Apply();

            Assert.That(playerStats.GetStat(StatType.MaxHealth), Is.EqualTo(138f).Within(0.001f));
            Assert.That(save.GetMetaItemPowerMultiplier(item.UnlockId), Is.EqualTo(1.44f).Within(0.001f));
            Assert.That(save.GetMetaItemPowerMultiplier("another-item", 2), Is.EqualTo(1.21f).Within(0.001f));
            Assert.That(save.GetMetaStatPercentPerRank(StatType.CriticalChance), Is.EqualTo(5f));

            var shop = owner.AddComponent<MetaUpgradeShopUI>();
            typeof(MetaUpgradeShopUI).GetField("_costs", PrivateInstance).SetValue(shop, Resources.Load<MetaStatUpgradeCosts>("Meta/MetaStatUpgradeCosts"));
            typeof(MetaUpgradeShopUI).GetField("_catalog", PrivateInstance).SetValue(shop, catalog);
            string statPreview = ShopPreview(shop, "stat:MaxHealth");
            Assert.That(statPreview, Does.Contain("Current: +15%"));
            Assert.That(statPreview, Does.Contain($"Next: +{22.5f:0.##}%"));

            shop.SetItemsMode(true);
            string itemPreview = ShopPreview(shop, $"item:{item.UnlockId}");
            Assert.That(itemPreview, Does.Contain($"Current: ×{1.44f:0.####}"));
            Assert.That(itemPreview, Does.Contain($"Next: ×{1.728f:0.####}"));
        }
        finally
        {
            instance.SetValue(null, previous);
            Object.DestroyImmediate(owner);
            Object.DestroyImmediate(profile);
        }
    }

    private static string ShopPreview(MetaUpgradeShopUI shop, string id)
    {
        var type = typeof(MetaUpgradeShopUI);
        var offers = (System.Collections.IList)type.GetField("_offers", PrivateInstance).GetValue(shop);
        offers.Clear();
        type.GetMethod("BuildOffers", PrivateInstance).Invoke(shop, null);
        var offer = offers.Cast<object>().Single(row => (string)row.GetType().GetField("Id").GetValue(row) == id);
        return (string)type.GetMethod("DescribeCurrentAndNext", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new[] { offer });
    }
}
