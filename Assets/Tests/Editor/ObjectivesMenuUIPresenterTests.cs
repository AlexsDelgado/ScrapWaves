using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class ObjectivesMenuUIPresenterTests
{
    private readonly List<UnityEngine.Object> _owned = new();
    private SaveManager _previousSaveManager;
    private SaveManager _saveManager;
    private SaveData _saveData;
    private string _savePath;

    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        _previousSaveManager = SaveManager.Instance;
        SetSaveManagerInstance(null);

        GameObject saveRoot = Own(new GameObject("TestSaveManager"));
        saveRoot.SetActive(false);
        _saveManager = saveRoot.AddComponent<SaveManager>();
        _saveData = new SaveData();
        _savePath = Path.Combine(Path.GetTempPath(), $"scrapwaves_objectives_{Guid.NewGuid():N}.json");
        SetPrivate(_saveManager, "_data", _saveData);
        SetPrivate(_saveManager, "_path", _savePath);
        SetPrivate(_saveManager, "_achievementCatalog", new List<AchievementDefinition>());
        SetSaveManagerInstance(_saveManager);
    }

    [TearDown]
    public void TearDown()
    {
        SetSaveManagerInstance(_previousSaveManager != null ? _previousSaveManager : null);

        for (int i = _owned.Count - 1; i >= 0; i--)
        {
            if (_owned[i] != null)
                UnityEngine.Object.DestroyImmediate(_owned[i]);
        }
        _owned.Clear();

        if (!string.IsNullOrEmpty(_savePath) && File.Exists(_savePath))
            File.Delete(_savePath);
    }

    [Test]
    public void AchievementOnlyItemsCannotBePurchasedEarlyAndEarnedItemsCanBeUpgraded()
    {
        UnlockCatalog catalog = Resources.Load<UnlockCatalog>("Meta/UnlockCatalog");
        Assert.That(catalog, Is.Not.Null);
        var costs = Resources.Load<MetaStatUpgradeCosts>("Meta/MetaStatUpgradeCosts");
        _saveData.Scrap = 200;
        var flag = typeof(SpecMetaBootstrap).GetField("s_Registered", BindingFlags.Static | BindingFlags.NonPublic);
        bool registered = (bool)flag.GetValue(null);
        var paths = new List<WeaponPathUnlockData>(catalog.WeaponPathUnlocks);
        flag.SetValue(null, false);
        try { SpecMetaBootstrap.EnsureRegistered(); }
        finally
        {
            flag.SetValue(null, registered);
            foreach (WeaponPathUnlockData path in catalog.WeaponPathUnlocks)
                if (!paths.Contains(path)) Own(path);
            SetPrivate(catalog, "_weaponPathUnlocks", paths);
        }
        foreach (var achievement in _saveManager.AchievementCatalog) Own(achievement);
        var targets = new Dictionary<string, string>
        {
            ["Shop_Head_BountyHunterModule"] = "high_value_targets",
            ["Shop_Head_ScavengerModule"] = "resourcefulness",
            ["Shop_Core_ScrapReassembly"] = "not_how_you_heal",
            ["Shop_Core_ElectromagneticShield"] = "survival_adept",
            ["Shop_Arm_AdvancedTargetingModule"] = "one_shot_one_kill"
        };

        foreach (PassiveItemData item in catalog.PassiveItems)
        {
            if (!targets.TryGetValue(item.UnlockId, out string achievement)) continue;
            Assert.That(_saveManager.GetItemUnlockAchievement(item.UnlockId)?.AchievementId, Is.EqualTo(achievement));
            Assert.That(_saveManager.TryPurchase(item), Is.False, item.DisplayName);
            Assert.That(_saveManager.TryPurchaseMetaItemUpgrade(item.UnlockId, costs), Is.False, item.DisplayName);
            targets.Remove(item.UnlockId);
        }
        Assert.That(targets, Is.Empty);
        Assert.That(_saveManager.Scrap, Is.EqualTo(200));

        _saveManager.ReportRunChallengeProgress("not_how_you_heal", 1f, false);
        Assert.That(_saveData.UnlockedIds, Does.Contain("Shop_Core_ScrapReassembly"));
        Assert.That(_saveManager.TryPurchaseMetaItemUpgrade("Shop_Core_ScrapReassembly", costs), Is.True);
        Assert.That(_saveManager.GetMetaItemUpgradeLevel("Shop_Core_ScrapReassembly"), Is.EqualTo(1));

        _saveManager.ReportRunChallengeProgress("survival_adept", 120f, false);
        Assert.That(_saveData.UnlockedIds, Does.Contain("Shop_Core_ElectromagneticShield"));
        Assert.That(_saveManager.TryPurchaseMetaItemUpgrade("Shop_Core_ElectromagneticShield", costs), Is.False);
    }

    [Test]
    public void ItemsTabGroupsByCurrentLockAndUpgradeTrack()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScreen.unity");
        try
        {
            var shop = scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<MetaUpgradeShopUI>(true))
                .First(component => component != null);
            var catalog = Resources.Load<UnlockCatalog>("Meta/UnlockCatalog");
            var starterTracks = catalog.PassiveItems.Where(item => item.UnlockedFromStart && item.CanMetaUpgrade)
                .Select(item => $"item:{item.UnlockId}").ToArray();
            var starterNoTracks = catalog.PassiveItems.Where(item => item.UnlockedFromStart && !item.CanMetaUpgrade)
                .Select(item => $"item:{item.UnlockId}").ToArray();
            var locked = catalog.PassiveItems.Where(item => !item.UnlockedFromStart)
                .Select(item => $"item:{item.UnlockId}").ToArray();
            const string earnedTrack = "Shop_Arm_AdvancedTargetingModule";
            const string earnedNoTrack = "Shop_Core_ElectromagneticShield";
            const string earnedTrackRow = "item:" + earnedTrack;
            const string earnedNoTrackRow = "item:" + earnedNoTrack;
            Assert.That(starterTracks, Is.Not.Empty);
            Assert.That(starterNoTracks, Is.Not.Empty);
            Assert.That(locked, Does.Contain(earnedTrackRow).And.Contain(earnedNoTrackRow));
            var cards = (UnlockCardView[])typeof(MetaUpgradeShopUI)
                .GetField("_authoredCards", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shop);
            Transform content = cards[0].transform.parent;

            string[] VisibleCardIds() => content.Cast<Transform>()
                .Select(child => child.GetComponent<UnlockCardView>())
                .Where(card => card != null && card.gameObject.activeSelf && card.CustomPayload != null)
                .Select(card => (string)card.CustomPayload.GetType().GetField("Id").GetValue(card.CustomPayload))
                .ToArray();

            cards[0].transform.SetAsLastSibling();
            shop.SetItemsMode(true);
            shop.Rebuild();
            var initialOrder = starterTracks.Concat(starterNoTracks).Concat(locked).ToArray();
            Assert.That(VisibleCardIds(), Is.EqualTo(initialOrder));

            _saveData.UnlockedIds.Add(earnedTrack);
            _saveData.UnlockedIds.Add(earnedNoTrack);
            shop.Rebuild();
            var remainingLocked = locked.Where(id => id != earnedTrackRow && id != earnedNoTrackRow);
            var mixed = VisibleCardIds();
            Assert.That(mixed.Take(starterTracks.Length + 1), Is.EquivalentTo(starterTracks.Append(earnedTrackRow)));
            Assert.That(mixed.Skip(starterTracks.Length + 1).Take(starterNoTracks.Length + 1),
                Is.EquivalentTo(starterNoTracks.Append(earnedNoTrackRow)));
            Assert.That(mixed.Skip(starterTracks.Length + starterNoTracks.Length + 2), Is.EqualTo(remainingLocked));

            _saveData.UnlockedIds.Clear();
            shop.Rebuild();
            Assert.That(VisibleCardIds(), Is.EqualTo(initialOrder));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void OwnedItemsWithoutUpgradeTracksShowAnExplanationInTheTrack()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScreen.unity");
        try
        {
            const string shield = "Shop_Core_ElectromagneticShield";
            var shop = scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<MetaUpgradeShopUI>(true))
                .First(component => component != null);
            var cards = (UnlockCardView[])typeof(MetaUpgradeShopUI)
                .GetField("_authoredCards", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shop);
            UpgradeTrackView Track(string id) => cards.Single(card => card.gameObject.activeSelf &&
                card.CustomPayload != null &&
                (string)card.CustomPayload.GetType().GetField("Id").GetValue(card.CustomPayload) == $"item:{id}")
                .GetComponentInChildren<UpgradeTrackView>(true);
            bool HasLabel(UpgradeTrackView track) => track.transform.Find("No Upgrades") is Transform label &&
                label.gameObject.activeSelf;

            shop.SetItemsMode(true);
            shop.Rebuild();
            Assert.That(HasLabel(Track(shield)), Is.False);

            _saveData.UnlockedIds.Add(shield);
            shop.Rebuild();
            foreach (string id in new[] { "Shop_Leg_HeelCharges", "Shop_Leg_ExplosiveBoosters", shield })
            {
                var track = Track(id);
                Assert.That(HasLabel(track), Is.True, id);
                Assert.That(track.transform.Find("No Upgrades").GetComponent<TMP_Text>().text,
                    Is.EqualTo("Nothing to upgrade"), id);
                Assert.That(track.transform.Find("LevelLine").gameObject.activeSelf, Is.False, id);
            }

            var upgradable = Resources.Load<UnlockCatalog>("Meta/UnlockCatalog").PassiveItems
                .First(item => item.UnlockedFromStart && item.CanMetaUpgrade);
            Assert.That(HasLabel(Track(upgradable.UnlockId)), Is.False);
            Assert.That(Track(upgradable.UnlockId).transform.Find("LevelLine").gameObject.activeSelf, Is.True);

            shop.SetItemsMode(false);
            shop.Rebuild();
            Assert.That(cards.Where(card => card.gameObject.activeSelf).Select(card =>
                HasLabel(card.GetComponentInChildren<UpgradeTrackView>(true))), Is.All.EqualTo(false));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void WeaponsOverviewBrowsesFifteenEntriesAndLinksToTheExactChallenge()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScreen.unity");
        try
        {
            var menu = scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<ObjectivesMenuUI>(true))
                .First(component => component != null);
            var catalog = Own(UnityEngine.Object.Instantiate(Resources.Load<UnlockCatalog>("Meta/UnlockCatalog")));
            var challenges = new List<AchievementDefinition>();
            foreach (WeaponData weapon in catalog.Weapons)
            {
                var achievement = CreateAchievement($"test_{weapon.WeaponId}", $"{weapon.DisplayName} challenge",
                    "Complete the specific weapon challenge.", 50f, 0);
                challenges.Add(achievement);
                catalog.RegisterRuntimePathUnlock(Own(WeaponPathUnlockData.CreateRuntime(weapon,
                    WeaponUpgradePath.PathB, achievement, 50)));
            }
            SetPrivate(_saveManager, "_achievementCatalog", challenges);
            SetPrivate(menu, "_catalog", catalog);
            _saveData.Scrap = 100;
            menu.Show();
            menu.ShowWeaponsTab();

            const BindingFlags privateFields = BindingFlags.Instance | BindingFlags.NonPublic;
            T Field<T>(string name) => (T)typeof(ObjectivesMenuUI).GetField(name, privateFields).GetValue(menu);
            var count = Field<TMP_Text>("_arsenalCount");
            var overview = Field<TMP_Text>("_unlockDescriptionText");
            Canvas canvas = overview.canvas.rootCanvas;
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            var canvasRect = (RectTransform)canvas.transform;
            canvasRect.localScale = Vector3.one;
            canvasRect.sizeDelta = new Vector2(1920, 1080);
            Canvas.ForceUpdateCanvases();

            var purchase = Field<Button>("_purchaseButton");
            var cards = Field<List<UnlockCardView>>("_unlockCards");
            var panel = Field<WeaponPathsPanel>("_weaponPathsPanel");
            Assert.That(count.text, Is.EqualTo("10 / 15 unlocked"));
            Assert.That(cards.Count, Is.EqualTo(15));
            Assert.That(menu.SelectedUnlockId, Is.Null);
            Assert.That(overview.text, Is.Empty);
            var cardClick = new UnityEngine.EventSystems.PointerEventData(null)
            {
                button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
            };
            void Click(UnlockCardView card) => UnityEngine.EventSystems.ExecuteEvents.Execute(
                card.gameObject, cardClick, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            TMP_Text Badge(UnlockCardView card) =>
                (TMP_Text)typeof(UnlockCardView).GetField("_statusText", privateFields).GetValue(card);
            foreach (var path in cards)
            {
                TMP_Text badge = Badge(path);
                Assert.That(badge.gameObject.activeInHierarchy, Is.True, path.DisplayName);
                Assert.That(badge.transform.GetSiblingIndex(), Is.EqualTo(badge.transform.parent.childCount - 1));
                Assert.That(badge.text, Is.EqualTo(path.State == UnlockCardState.Owned ? "OWNED" : "LOCKED"));
                Assert.That(badge.alignment, Is.EqualTo(TextAlignmentOptions.Center));
                Assert.That(badge.rectTransform.offsetMin.y, Is.EqualTo(5f));
                Assert.That(badge.rectTransform.offsetMax.y, Is.EqualTo(29f));
                var name = (TMP_Text)typeof(UnlockCardView).GetField("_nameText", privateFields).GetValue(path);
                Assert.That(name.alignment, Is.EqualTo(TextAlignmentOptions.Center));
                Assert.That(name.rectTransform.offsetMin.y - badge.rectTransform.offsetMax.y, Is.EqualTo(3f));
                name.ForceMeshUpdate(true);
                Assert.That(name.isTextOverflowing, Is.False, path.DisplayName);
                badge.ForceMeshUpdate(true);
                Assert.That(badge.isTextOverflowing, Is.False, path.DisplayName);
            }
            Assert.That((typeof(WeaponPathsPanel).GetField("_tabs", privateFields).GetValue(panel) as GameObject).activeSelf, Is.False);
            Assert.That((typeof(WeaponPathsPanel).GetField("_paths", privateFields).GetValue(panel) as GameObject).activeSelf, Is.False);

            foreach (var card in cards.Where(card => card.State == UnlockCardState.Owned))
            {
                Click(card);
                Assert.That(overview.text, Does.Contain("Active ability:"), card.DisplayName);
                Assert.That(overview.raycastTarget, Is.False);
                overview.ForceMeshUpdate(true);
                Assert.That(overview.isTextOverflowing, Is.False, card.DisplayName);
            }

            string headHunterId = "WeaponPath_AutomaticCannon_PathB";
            UnlockCardView HeadHunter() => cards.Single(card => card.Item.UnlockId == headHunterId);
            var cannon = cards.Single(card => card.Item is WeaponData weapon && weapon.WeaponType == WeaponType.AutomaticCannon);
            Click(cannon);
            string cannonOverview = overview.text;
            UnityEngine.EventSystems.ExecuteEvents.Execute(HeadHunter().gameObject, cardClick,
                UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler);
            UnityEngine.EventSystems.ExecuteEvents.Execute(HeadHunter().gameObject,
                new UnityEngine.EventSystems.BaseEventData(null), UnityEngine.EventSystems.ExecuteEvents.selectHandler);
            Assert.That(overview.text, Is.EqualTo(cannonOverview));
            Click(HeadHunter());
            Assert.That(overview.text, Is.EqualTo("Complete \"<link=weapon-challenge><b><u>Automatic Cannon challenge</u></b></link>\" to unlock."));
            Assert.That(purchase.gameObject.activeSelf, Is.False);
            var lockedColor = HeadHunter().Button.image.color;
            var ownedColor = cannon.Button.image.color;
            Assert.That(new Vector3(lockedColor.r, lockedColor.g, lockedColor.b),
                Is.EqualTo(new Vector3(ownedColor.r, ownedColor.g, ownedColor.b)));
            Assert.That(lockedColor.a, Is.LessThan(ownedColor.a));

            Canvas.ForceUpdateCanvases();
            overview.ForceMeshUpdate(true);
            Assert.That(overview.textInfo.linkCount, Is.EqualTo(1));
            var link = overview.textInfo.linkInfo[0];
            Assert.That(link.GetLinkID(), Is.EqualTo("weapon-challenge"));
            Assert.That(Field<string>("_weaponAchievementId"), Is.EqualTo("test_AutomaticCannon"));
            var character = overview.textInfo.characterInfo[link.linkTextfirstCharacterIndex + 1];
            var screenPoint = RectTransformUtility.WorldToScreenPoint(null,
                overview.transform.TransformPoint((character.bottomLeft + character.topRight) * .5f));
            Assert.That(TMP_TextUtilities.FindIntersectingLink(overview, screenPoint, null), Is.EqualTo(0),
                $"Hit box: {overview.rectTransform.rect}; scale {overview.transform.lossyScale}; character {character.character} at {character.bottomLeft} to {character.topRight}; screen {screenPoint}");
            var click = new UnityEngine.EventSystems.PointerEventData(null)
            {
                position = screenPoint,
                button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
            };
            var trigger = overview.GetComponent<UnityEngine.EventSystems.EventTrigger>();
            click.position = screenPoint + Vector2.one * 10000f;
            trigger.OnPointerClick(click);
            Assert.That(menu.ActiveTab, Is.EqualTo(ObjectivesMenuTab.Weapons));
            click.position = screenPoint;
            trigger.OnPointerClick(click);

            Assert.That(menu.ActiveTab, Is.EqualTo(ObjectivesMenuTab.Objectives));
            Assert.That(menu.SelectedAchievementId, Is.EqualTo("test_AutomaticCannon"));

            _saveData.UnlockedAchievementIds.Add("test_AutomaticCannon");
            menu.ShowWeaponsTab();
            Click(HeadHunter());
            Assert.That(overview.text, Does.Contain("infinitely piercing bullet"));
            overview.ForceMeshUpdate(true);
            Assert.That(overview.isTextOverflowing, Is.False);
            Assert.That(overview.raycastTarget, Is.False);
            Assert.That(purchase.interactable, Is.True);
            Assert.That(Badge(HeadHunter()).text, Is.EqualTo("LOCKED"));
            Assert.That(count.text, Is.EqualTo("10 / 15 unlocked"));
            purchase.onClick.Invoke();
            Assert.That(_saveManager.Scrap, Is.EqualTo(50));
            Assert.That(count.text, Is.EqualTo("11 / 15 unlocked"));
            Assert.That(HeadHunter().State, Is.EqualTo(UnlockCardState.Owned));
            Assert.That(Badge(HeadHunter()).text, Is.EqualTo("OWNED"));
            Assert.That(HeadHunter().Button.image.color, Is.EqualTo(cannon.Button.image.color));
            menu.Hide();
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }


    [Test]
    public void AuthoredUnlockListsHaveDraggableOverflowScrollbars()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/TitleScreen.unity", OpenSceneMode.Additive);
        try
        {
            var lists = new List<ScrollRect>();
            foreach (GameObject root in scene.GetRootGameObjects())
                lists.AddRange(root.GetComponentsInChildren<ScrollRect>(true));
            Assert.That(lists, Has.Count.EqualTo(3));
            foreach (ScrollRect list in lists)
            {
                Scrollbar bar = list.verticalScrollbar;
                Assert.That(list.vertical, Is.True);
                Assert.That(list.horizontal, Is.False);
                Assert.That(bar, Is.Not.Null);
                Assert.That(bar.handleRect, Is.Not.Null);
                Assert.That(bar.targetGraphic, Is.Not.Null);
                Assert.That(bar.direction, Is.EqualTo(Scrollbar.Direction.BottomToTop));
                Assert.That(bar.transform.parent, Is.SameAs(list.transform));
                Assert.That(list.viewport.parent, Is.SameAs(list.transform));
                Assert.That(list.verticalScrollbarVisibility, Is.EqualTo(ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport));
                Assert.That(list.verticalScrollbarSpacing, Is.GreaterThan(0f));
            }
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    [Test]
    public void AuthoredShopPromptsShareTheTitleInsetAndFitInsideTheCard()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/TitleScreen.unity", OpenSceneMode.Additive);
        try
        {
            MetaUpgradeShopUI shop = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                shop = root.GetComponentInChildren<MetaUpgradeShopUI>(true);
                if (shop != null) break;
            }
            Assert.That(shop, Is.Not.Null);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var rows = (UnlockCardView[])typeof(MetaUpgradeShopUI).GetField("_authoredCards", flags).GetValue(shop);
            Assert.That(rows, Is.Not.Empty);
            var nameField = typeof(UnlockCardView).GetField("_nameText", flags);
            var promptField = typeof(UnlockCardView).GetField("_requirementText", flags);
            foreach (UnlockCardView row in rows)
            {
                var title = (TMP_Text)nameField.GetValue(row);
                var prompt = (TMP_Text)promptField.GetValue(row);
                Assert.That(prompt.fontSize, Is.EqualTo(21f));
                Assert.That(prompt.rectTransform.anchorMin.x, Is.EqualTo(title.rectTransform.anchorMin.x));
                Assert.That(prompt.rectTransform.anchorMax.x, Is.EqualTo(title.rectTransform.anchorMax.x));
                Assert.That(prompt.rectTransform.anchorMin.y, Is.GreaterThan(0f));
                Assert.That(prompt.rectTransform.anchorMax.y, Is.LessThan(title.rectTransform.anchorMin.y));
                Assert.That(prompt.rectTransform.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(prompt.rectTransform.offsetMax, Is.EqualTo(Vector2.zero));
            }
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    [Test]
    public void ShopItemsKeepCatalogGroupsAndUnlockInPlace()
    {
        PassiveItemData rewardA = CreatePassive("shield", "Shield", 0);
        PassiveItemData starter = CreatePassive("starter", "Starter", 0);
        PassiveItemData rewardB = CreatePassive("module", "Module", 0);
        SetPrivate(starter, "_unlockedFromStart", true);
        AchievementDefinition achievement = Own(AchievementDefinition.CreateRuntime("shield_achievement",
            "Survival adept", "Survive.", AchievementConditionType.Custom, 1f, true, null, "shield_achievement", "shield", 0));
        SetPrivate(_saveManager, "_achievementCatalog", new List<AchievementDefinition> { achievement });

        var root = Own(new GameObject("Shop", typeof(RectTransform)));
        root.SetActive(false);
        var shop = root.AddComponent<MetaUpgradeShopUI>();
        var slots = new[] { CreateUnlockTemplate(), CreateUnlockTemplate(), CreateUnlockTemplate() };
        var purchase = CreateChild("Purchase", root.transform).AddComponent<Button>();
        SetPrivate(shop, "_authoredCards", slots);
        SetPrivate(shop, "_costs", Own(ScriptableObject.CreateInstance<MetaStatUpgradeCosts>()));
        SetPrivate(shop, "_catalog", CreateCatalog(rewardA, starter, rewardB));
        SetPrivate(shop, "_content", CreateRect("Content", root.transform));
        SetPrivate(shop, "_cardPrefab", slots[0]);
        SetPrivate(shop, "_purchaseButton", purchase);
        SetPrivate(shop, "_layoutBuilt", true);
        string opened = null;
        shop.SetAchievementNavigation(id => opened = id);
        Canvas canvas = Own(new GameObject("TestCanvas", typeof(Canvas))).GetComponent<Canvas>();
        foreach (UnlockCardView slot in slots)
            slot.transform.SetParent(canvas.transform, false);
        shop.SetItemsMode(true);
        shop.Rebuild();

        Assert.That(slots[0].DisplayName, Is.EqualTo("Starter"));
        Assert.That(slots[1].DisplayName, Is.EqualTo("Shield"));
        Assert.That(slots[2].DisplayName, Is.EqualTo("Module"));
        TMP_Text requirement = slots[1].transform.Find("Requirement").GetComponent<TMP_Text>();
        Assert.That(requirement.gameObject.activeSelf, Is.True);
        Assert.That(requirement.text, Does.Contain("<b><u>Survival adept</u></b>"));
        Assert.That(requirement.raycastTarget, Is.True);
        Assert.That(slots[1].Button.interactable, Is.False);
        slots[1].Button.onClick.Invoke();
        Assert.That(shop.SelectedItemId, Is.EqualTo("starter"));

        requirement.rectTransform.sizeDelta = new Vector2(700f, 80f);
        requirement.ForceMeshUpdate();
        Assert.That(requirement.textInfo.linkCount, Is.EqualTo(1));
        var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
        Vector2 CharacterPosition(int index)
        {
            TMP_CharacterInfo c = requirement.textInfo.characterInfo[index];
            return RectTransformUtility.WorldToScreenPoint(null,
                requirement.rectTransform.TransformPoint((c.bottomLeft + c.topRight) * 0.5f));
        }
        pointer.position = CharacterPosition(0);
        slots[1].OnPointerClick(pointer);
        Assert.That(opened, Is.Null);
        pointer.position = CharacterPosition(requirement.textInfo.linkInfo[0].linkTextfirstCharacterIndex);
        slots[1].OnPointerClick(pointer);
        Assert.That(opened, Is.EqualTo("shield_achievement"));

        _saveData.UnlockedIds.Add("shield");
        shop.Rebuild();

        Assert.That(slots[1].DisplayName, Is.EqualTo("Shield"));
        Assert.That(slots[1].State, Is.EqualTo(UnlockCardState.InsufficientScrap));
        Assert.That(slots[1].Button.interactable, Is.True);
        Assert.That(requirement.gameObject.activeSelf, Is.False);
        Assert.That(slots[2].Button.interactable, Is.False);
        slots[1].Button.onClick.Invoke();
        Assert.That(shop.SelectedItemId, Is.EqualTo("shield"));
        Assert.That(purchase.interactable, Is.False);
    }

    [Test]
    public void ShowAchievementSwitchesToObjectivesAndOpensTheExactDetails()
    {
        AchievementDefinition first = CreateAchievement("first", "First", "Earlier objective.", 5f, 0);
        AchievementDefinition target = CreateAchievement("target", "Target", "Specific unlock instructions.", 12f, 0);
        SetPrivate(_saveManager, "_achievementCatalog", new List<AchievementDefinition> { first, target });
        var fixture = CreatePresenter(CreateCatalog());
        fixture.Presenter.Show();
        fixture.Presenter.ShowItemsTab();

        fixture.Presenter.ShowAchievement("target");

        Assert.That(fixture.Presenter.ActiveTab, Is.EqualTo(ObjectivesMenuTab.Objectives));
        Assert.That(fixture.Presenter.SelectedAchievementId, Is.EqualTo("target"));
        Assert.That(fixture.ObjectiveDescriptionText.text, Is.EqualTo("Specific unlock instructions."));
    }

    [Test]
    public void ObjectiveRewardUsesPlayerFacingItemNameAndKeepsScrap()
    {
        AchievementDefinition achievement = Own(AchievementDefinition.CreateRuntime("coil_test", "A test",
            "Test description.", AchievementConditionType.Custom, 1f, true, null, "coil_test", "test_coil", 25));
        SetPrivate(_saveManager, "_achievementCatalog", new List<AchievementDefinition> { achievement });
        var fixture = CreatePresenter(CreateCatalog(CreatePassive("test_coil", "Shock Coil", 0)));
        fixture.Presenter.Show();
        fixture.Presenter.ShowObjectivesTab();

        Assert.That(fixture.ObjectiveRewardText.text, Is.EqualTo("REWARD: 25 SCRAP\nUNLOCKS: Shock Coil"));
    }

    [TestCase(4, "+40% enemy health", "+20% enemy damage", "+10% enemy speed")]
    [TestCase(9, "+90% enemy health", "+30% enemy damage", "+30% enemy speed")]
    public void AdvancementDetailsUseActualRunModifiers(int level, string hp, string damage, string speed)
    {
        string summary = MenuAdvancementTrack.DescribeTotal(new VictoryTier(level));
        Assert.That(summary, Does.Contain(hp).And.Contain(damage).And.Contain(speed));
        Assert.That(summary.Contains("The Destroyer is harder"), Is.EqualTo(level >= 6));
        Assert.That(summary.Contains("Endless Mode unlocked"), Is.EqualTo(level == 9));
    }


    [Test]
    public void Show_BindsExactProgressDetailsScrapTabsAndUnlockStateFromAuthoredTemplates()
    {
        AchievementDefinition achievement = CreateAchievement("crusher", "CRUSHER", "Crush five enemies.", 5f, 25);
        _saveData.TotalEnemiesKilled = 3;
        SetPrivate(_saveManager, "_achievementCatalog", new List<AchievementDefinition> { achievement });

        PassiveItemData item = CreatePassive("shock-coil", "Shock Coil", 50);
        UnlockCatalog catalog = CreateCatalog(item);
        PresenterFixture fixture = CreatePresenter(catalog);

        fixture.Presenter.Show();
        fixture.Presenter.ShowObjectivesTab();

        Assert.That(fixture.Presenter.HasRequiredReferences, Is.True);
        Assert.That(fixture.Presenter.IsVisible, Is.True);
        Assert.That(fixture.Presenter.ActiveTab, Is.EqualTo(ObjectivesMenuTab.Objectives));
        Assert.That(fixture.ObjectivesTabRoot.activeSelf, Is.True);
        Assert.That(fixture.UnlocksTabRoot.activeSelf, Is.False);
        Assert.That(fixture.ScrapText.text, Is.EqualTo("0 SCRAP"));
        Assert.That(fixture.ObjectivesContent.childCount, Is.EqualTo(1));

        ObjectiveRowView row = fixture.ObjectivesContent.GetChild(0).GetComponent<ObjectiveRowView>();
        Assert.That(row, Is.Not.Null);
        Assert.That(row.CurrentProgress, Is.EqualTo(3f));
        Assert.That(row.TargetProgress, Is.EqualTo(5f));
        Assert.That(fixture.ObjectiveProgressText.text, Is.EqualTo("3 / 5"));
        Assert.That(fixture.ObjectiveNameText.text, Is.EqualTo("CRUSHER"));
        Assert.That(fixture.ObjectiveDescriptionText.text, Is.EqualTo("Crush five enemies."));
        Assert.That(fixture.ObjectiveRewardText.text, Does.Contain("25 SCRAP"));
        Assert.That(fixture.ObjectivesEmpty.activeSelf, Is.False);
        Assert.That(fixture.ObjectivesUnavailable.activeSelf, Is.False);

        fixture.Presenter.ShowItemsTab();

        Assert.That(fixture.Presenter.ActiveTab, Is.EqualTo(ObjectivesMenuTab.Items));
        Assert.That(fixture.ObjectivesTabRoot.activeSelf, Is.False);
        Assert.That(fixture.UnlocksTabRoot.activeSelf, Is.True);
        Assert.That(fixture.UnlocksContent.childCount, Is.EqualTo(1));
        UnlockCardView card = fixture.UnlocksContent.GetChild(0).GetComponent<UnlockCardView>();
        Assert.That(card.DisplayName, Is.EqualTo("Shock Coil"));
        Assert.That(card.ItemType, Is.EqualTo("PASSIVE"));
        Assert.That(card.State, Is.EqualTo(UnlockCardState.InsufficientScrap));
        Assert.That(fixture.UnlockNameText.text, Is.EqualTo("Shock Coil"));
        Assert.That(fixture.UnlockTypeText.text, Is.EqualTo("PASSIVE"));
        Assert.That(fixture.UnlockStatusText.text, Is.EqualTo("INSUFFICIENT SCRAP"));
        Assert.That(fixture.PurchaseButton.interactable, Is.False);
        Assert.That(fixture.PurchaseButtonLabel.text, Is.EqualTo("NEED 50 SCRAP"));
    }

    [Test]
    public void FirstShow_SelectsUpgradesPanelAndHighlight()
    {
        PresenterFixture fixture = CreatePresenter(CreateCatalog());

        fixture.Presenter.Show();

        Assert.That(fixture.Presenter.ActiveTab, Is.EqualTo(ObjectivesMenuTab.Upgrades));
        Assert.That(fixture.UpgradesTabRoot.activeSelf, Is.True);
        Assert.That(fixture.UpgradesTabSelected.activeSelf, Is.True);
        Assert.That(fixture.ObjectivesTabRoot.activeSelf, Is.False);
        Assert.That(fixture.ObjectivesTabSelected.activeSelf, Is.False);
        Assert.That(fixture.UnlocksTabRoot.activeSelf, Is.False);
        Assert.That(fixture.UnlocksTabSelected.activeSelf, Is.False);
    }

    [TestCase(true, ObjectivesMenuTab.Objectives)]
    [TestCase(false, ObjectivesMenuTab.Upgrades)]
    public void Reopening_RespectsSessionTabPreference(bool rememberLastTab, ObjectivesMenuTab expectedTab)
    {
        PresenterFixture fixture = CreatePresenter(CreateCatalog());
        SetPrivate(fixture.Presenter, "_rememberLastTabForSession", rememberLastTab);
        fixture.Presenter.Show();
        fixture.Presenter.ShowObjectivesTab();
        fixture.Presenter.Hide();

        fixture.Presenter.Show();

        Assert.That(fixture.Presenter.ActiveTab, Is.EqualTo(expectedTab));
        Assert.That(fixture.ObjectivesTabRoot.activeSelf, Is.EqualTo(rememberLastTab));
        Assert.That(fixture.ObjectivesTabSelected.activeSelf, Is.EqualTo(rememberLastTab));
        Assert.That(fixture.UpgradesTabRoot.activeSelf, Is.EqualTo(!rememberLastTab));
        Assert.That(fixture.UpgradesTabSelected.activeSelf, Is.EqualTo(!rememberLastTab));
    }

    [Test]
    public void ScrapPurchase_OneClickPurchasesExactlyOnce()
    {
        _saveData.Scrap = 75;
        PassiveItemData item = CreatePassive("shock-coil", "Shock Coil", 50);
        PresenterFixture fixture = CreatePresenter(CreateCatalog(item));
        fixture.Presenter.Show();
        fixture.Presenter.ShowItemsTab();

        Assert.That(fixture.PurchaseButtonLabel.text, Does.StartWith("PURCHASE").And.EndWith("50 SCRAP"));
        fixture.PurchaseButton.onClick.Invoke();

        Assert.That(_saveManager.Scrap, Is.EqualTo(25));
        Assert.That(_saveManager.IsUnlocked(item), Is.True);
        Assert.That(fixture.PurchaseButton.interactable, Is.False);
        Assert.That(fixture.UnlockStatusText.text, Is.EqualTo("OWNED"));
        Assert.That(fixture.PurchaseButton.gameObject.activeSelf, Is.False);
        Assert.That(fixture.PurchaseFeedbackText.text, Is.Empty);

        fixture.PurchaseButton.onClick.Invoke();
        Assert.That(_saveManager.Scrap, Is.EqualTo(25));
    }

    [Test]
    public void BuyingWithHideOwned_DoesNotRetargetRepeatedSubmit()
    {
        _saveData.Scrap = 100;
        PassiveItemData first = CreatePassive("first", "First", 40);
        PassiveItemData second = CreatePassive("second", "Second", 30);
        PresenterFixture fixture = CreatePresenter(CreateCatalog(first, second));
        SetPrivate(fixture.Presenter, "_hideUnlockOwned", true);
        fixture.Presenter.Show();
        fixture.Presenter.ShowItemsTab();

        fixture.PurchaseButton.onClick.Invoke();
        fixture.PurchaseButton.onClick.Invoke();

        Assert.That(_saveManager.Scrap, Is.EqualTo(60));
        Assert.That(_saveManager.IsUnlocked(first), Is.True);
        Assert.That(_saveManager.IsUnlocked(second), Is.False);
        Assert.That(fixture.PurchaseButton.interactable, Is.False);
    }

    [Test]
    public void WeaponsAndItems_AreSeparateAndBaseItemsAreOptIn()
    {
        PassiveItemData starter = CreatePassive("starter", "Starter", 0);
        SetPrivate(starter, "_unlockedFromStart", true);
        PassiveItemData purchasable = CreatePassive("other", "Other", 25);
        PresenterFixture fixture = CreatePresenter(CreateCatalog(starter, purchasable));
        fixture.Presenter.Show();
        fixture.Presenter.ShowWeaponsTab();
        Assert.That(fixture.Presenter.ActiveTab, Is.EqualTo(ObjectivesMenuTab.Weapons));
        Assert.That(fixture.Presenter.SelectedUnlockId, Is.Null);

        fixture.Presenter.ShowItemsTab();
        Assert.That(fixture.Presenter.SelectedUnlockId, Is.EqualTo("other"));
        Assert.That(fixture.UnlocksContent.GetChild(0).gameObject.activeSelf, Is.True);
        Assert.That(fixture.UnlocksContent.GetChild(1).gameObject.activeSelf, Is.False);

        SetPrivate(fixture.Presenter, "_showStarterItems", true);
        fixture.Presenter.RefreshContent();
        Assert.That(fixture.UnlocksContent.GetChild(1).gameObject.activeSelf, Is.True);
    }
    [Test]
    public void MissingObjectivePrefab_ShowsAuthoredUnavailableStateAndCreatesNoFallbackRows()
    {
        AchievementDefinition achievement = CreateAchievement("crusher", "CRUSHER", "Crush five enemies.", 5f, 0);
        SetPrivate(_saveManager, "_achievementCatalog", new List<AchievementDefinition> { achievement });
        PresenterFixture fixture = CreatePresenter(CreateCatalog(), includeObjectiveTemplate: false);
        LogAssert.Expect(LogType.Error, new Regex("missing authored references: .*_objectiveRowPrefab"));

        fixture.Presenter.Show();
        fixture.Presenter.ShowObjectivesTab();

        Assert.That(fixture.Presenter.HasRequiredReferences, Is.False);
        Assert.That(fixture.ObjectivesContent.childCount, Is.Zero);
        Assert.That(fixture.ObjectivesUnavailable.activeSelf, Is.True);
        Assert.That(fixture.ObjectivesEmpty.activeSelf, Is.False);
    }

    [Test]
    public void FocusingOffscreenObjectiveRow_ScrollsItInsideAuthoredViewport()
    {
        List<AchievementDefinition> achievements = new();
        for (int i = 0; i < 8; i++)
            achievements.Add(CreateAchievement($"objective-{i}", $"OBJECTIVE {i}", "Test objective.", 1f, 0));
        SetPrivate(_saveManager, "_achievementCatalog", achievements);

        PresenterFixture fixture = CreatePresenter(CreateCatalog());
        fixture.Presenter.Show();
        fixture.Presenter.ShowObjectivesTab();

        ObjectiveRowView lastRow = fixture.ObjectivesContent
            .GetChild(fixture.ObjectivesContent.childCount - 1)
            .GetComponent<ObjectiveRowView>();
        lastRow.Button.onClick.Invoke();

        AssertFullyVisible(fixture.ObjectivesScrollRect, lastRow.transform as RectTransform);
    }

    [Test]
    public void FocusingLastCardInSeventeenCardGrid_ScrollsItInsideAuthoredViewport()
    {
        PassiveItemData[] items = new PassiveItemData[17];
        for (int i = 0; i < items.Length; i++)
            items[i] = CreatePassive($"item-{i}", $"Item {i}", 10);

        PresenterFixture fixture = CreatePresenter(CreateCatalog(items));
        fixture.Presenter.Show();
        fixture.Presenter.ShowItemsTab();

        UnlockCardView lastCard = fixture.UnlocksContent
            .GetChild(fixture.UnlocksContent.childCount - 1)
            .GetComponent<UnlockCardView>();
        lastCard.Button.onClick.Invoke();

        Assert.That(fixture.UnlocksContent.childCount, Is.EqualTo(17));
        AssertFullyVisible(fixture.UnlocksScrollRect, lastCard.transform as RectTransform);
    }

    [Test]
    public void DevButtons_DefaultOff_InspectorSwitchRestoresAuthoredControls()
    {
        PresenterFixture fixture = CreatePresenter(CreateCatalog());
        Button reset = CreateButton("DevResetProgressButton", fixture.ScreenRoot.transform);
        Button max = CreateButton("DevMaxUpgradesButton", fixture.ScreenRoot.transform);
        SetPrivate(fixture.Presenter, "_devResetProgressButton", reset);
        SetPrivate(fixture.Presenter, "_devMaxUpgradesButton", max);

        fixture.Presenter.Show();
        AssertDevButtons(false);

        fixture.Presenter.Hide();
        SetPrivate(fixture.Presenter, "_enableDevButtons", true);
        fixture.Presenter.Show();
        AssertDevButtons(true);

        fixture.Presenter.Hide();
        SetPrivate(fixture.Presenter, "_enableDevButtons", false);
        fixture.Presenter.Show();
        AssertDevButtons(false);

        void AssertDevButtons(bool enabled)
        {
            Assert.That(reset.gameObject.activeSelf, Is.EqualTo(enabled));
            Assert.That(max.gameObject.activeSelf, Is.EqualTo(enabled));
            Assert.That(reset.interactable, Is.EqualTo(enabled));
            Assert.That(max.interactable, Is.EqualTo(enabled));
            Assert.That(fixture.ScreenRoot.transform.Find("DevResetProgressButton"), Is.EqualTo(reset.transform));
            Assert.That(fixture.ScreenRoot.transform.Find("DevMaxUpgradesButton"), Is.EqualTo(max.transform));
        }
    }

    [Test]
    public void DevButtons_DisabledHandlersCannotModifyProgressEvenWithStaleListeners()
    {
        PresenterFixture fixture = CreatePresenter(CreateCatalog());
        Button reset = CreateButton("DevResetProgressButton", fixture.ScreenRoot.transform);
        Button max = CreateButton("DevMaxUpgradesButton", fixture.ScreenRoot.transform);
        SetPrivate(fixture.Presenter, "_devResetProgressButton", reset);
        SetPrivate(fixture.Presenter, "_devMaxUpgradesButton", max);
        SetPrivate(fixture.Presenter, "_enableDevButtons", true);
        fixture.Presenter.Show();

        _saveData.Scrap = 77;
        _saveData.TotalEnemiesKilled = 42;
        SetPrivate(fixture.Presenter, "_enableDevButtons", false);
        // Invoke bypasses Button.interactable, including listeners wired before the toggle changed.
        reset.onClick.Invoke();
        max.onClick.Invoke();
        typeof(ObjectivesMenuUI).GetMethod("HandleDevResetProgressRequested", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(fixture.Presenter, null);
        typeof(ObjectivesMenuUI).GetMethod("HandleDevMaxUpgradesRequested", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(fixture.Presenter, null);

        Assert.That(_saveManager.Scrap, Is.EqualTo(77));
        Assert.That(_saveData.TotalEnemiesKilled, Is.EqualTo(42));
        Assert.That(File.Exists(_savePath), Is.False, "Disabled dev handlers must not write the save file.");
    }

    private PresenterFixture CreatePresenter(UnlockCatalog catalog, bool includeObjectiveTemplate = true)
    {
        GameObject host = Own(new GameObject("ObjectivesPresenterHost"));
        host.SetActive(false);
        ObjectivesMenuUI presenter = host.AddComponent<ObjectivesMenuUI>();

        GameObject screenRoot = Own(new GameObject("ObjectivesScreen"));
        GameObject objectivesTabRoot = CreateChild("ObjectivesTab", screenRoot.transform);
        GameObject unlocksTabRoot = CreateChild("UnlocksTab", screenRoot.transform);
        GameObject upgradesTabRoot = CreateChild("UpgradesTab", screenRoot.transform);
        ScrollRect objectivesScrollRect = CreateScrollRect(
            "ObjectivesScroll",
            objectivesTabRoot.transform,
            false,
            out RectTransform objectivesContent);
        ScrollRect unlocksScrollRect = CreateScrollRect(
            "UnlocksScroll",
            unlocksTabRoot.transform,
            true,
            out RectTransform unlocksContent);

        Button backButton = CreateButton("Back", screenRoot.transform);
        Button objectivesTabButton = CreateButton("ObjectivesTabButton", screenRoot.transform);
        Button unlocksTabButton = CreateButton("UnlocksTabButton", screenRoot.transform);
        Button upgradesTabButton = CreateButton("UpgradesTabButton", screenRoot.transform);
        TextMeshProUGUI scrapText = CreateText("Scrap", screenRoot.transform);
        GameObject objectivesTabSelected = CreateChild("ObjectivesTabSelected", screenRoot.transform);
        GameObject unlocksTabSelected = CreateChild("UnlocksTabSelected", screenRoot.transform);
        GameObject upgradesTabSelected = CreateChild("UpgradesTabSelected", screenRoot.transform);

        GameObject objectivesEmpty = CreateChild("ObjectivesEmpty", objectivesTabRoot.transform);
        GameObject objectivesUnavailable = CreateChild("ObjectivesUnavailable", objectivesTabRoot.transform);
        GameObject objectiveDetailRoot = CreateChild("ObjectiveDetail", objectivesTabRoot.transform);
        GameObject objectiveDetailEmpty = CreateChild("ObjectiveDetailEmpty", objectivesTabRoot.transform);
        TextMeshProUGUI objectiveName = CreateText("ObjectiveName", objectiveDetailRoot.transform);
        TextMeshProUGUI objectiveDescription = CreateText("ObjectiveDescription", objectiveDetailRoot.transform);
        TextMeshProUGUI objectiveProgress = CreateText("ObjectiveProgress", objectiveDetailRoot.transform);
        Slider objectiveProgressBar = CreateSlider("ObjectiveProgressBar", objectiveDetailRoot.transform);
        TextMeshProUGUI objectiveCompletion = CreateText("ObjectiveCompletion", objectiveDetailRoot.transform);
        TextMeshProUGUI objectiveReward = CreateText("ObjectiveReward", objectiveDetailRoot.transform);

        GameObject unlocksEmpty = CreateChild("UnlocksEmpty", unlocksTabRoot.transform);
        GameObject unlocksUnavailable = CreateChild("UnlocksUnavailable", unlocksTabRoot.transform);
        GameObject unlockDetailRoot = CreateChild("UnlockDetail", unlocksTabRoot.transform);
        GameObject unlockDetailEmpty = CreateChild("UnlockDetailEmpty", unlocksTabRoot.transform);
        TextMeshProUGUI unlockName = CreateText("UnlockName", unlockDetailRoot.transform);
        TextMeshProUGUI unlockType = CreateText("UnlockType", unlockDetailRoot.transform);
        TextMeshProUGUI unlockStatus = CreateText("UnlockStatus", unlockDetailRoot.transform);
        TextMeshProUGUI unlockRequirement = CreateText("UnlockRequirement", unlockDetailRoot.transform);
        Button purchaseButton = CreateButton("Purchase", unlockDetailRoot.transform);
        TextMeshProUGUI purchaseButtonLabel = CreateText("PurchaseLabel", purchaseButton.transform);
        TextMeshProUGUI purchaseFeedback = CreateText("PurchaseFeedback", unlockDetailRoot.transform);

        ObjectiveRowView objectiveTemplate = includeObjectiveTemplate ? CreateObjectiveTemplate() : null;
        UnlockCardView unlockTemplate = CreateUnlockTemplate();

        SetPrivate(presenter, "_screenRoot", screenRoot);
        SetPrivate(presenter, "_backButton", backButton);
        SetPrivate(presenter, "_scrapText", scrapText);
        SetPrivate(presenter, "_objectivesTabButton", objectivesTabButton);
        SetPrivate(presenter, "_unlocksTabButton", unlocksTabButton);
        SetPrivate(presenter, "_upgradesTabButton", upgradesTabButton);
        SetPrivate(presenter, "_objectivesTabSelectedState", objectivesTabSelected);
        SetPrivate(presenter, "_unlocksTabSelectedState", unlocksTabSelected);
        SetPrivate(presenter, "_upgradesTabSelectedState", upgradesTabSelected);
        SetPrivate(presenter, "_objectivesTabRoot", objectivesTabRoot);
        SetPrivate(presenter, "_unlocksTabRoot", unlocksTabRoot);
        SetPrivate(presenter, "_upgradesTabRoot", upgradesTabRoot);
        SetPrivate(presenter, "_objectivesScrollRect", objectivesScrollRect);
        SetPrivate(presenter, "_objectivesContent", objectivesContent);
        SetPrivate(presenter, "_objectiveRowPrefab", objectiveTemplate);
        SetPrivate(presenter, "_objectivesEmptyState", objectivesEmpty);
        SetPrivate(presenter, "_objectivesDataUnavailableState", objectivesUnavailable);
        SetPrivate(presenter, "_objectiveDetailRoot", objectiveDetailRoot);
        SetPrivate(presenter, "_objectiveDetailEmptyState", objectiveDetailEmpty);
        SetPrivate(presenter, "_objectiveNameText", objectiveName);
        SetPrivate(presenter, "_objectiveDescriptionText", objectiveDescription);
        SetPrivate(presenter, "_objectiveProgressText", objectiveProgress);
        SetPrivate(presenter, "_objectiveProgressBar", objectiveProgressBar);
        SetPrivate(presenter, "_objectiveCompletionText", objectiveCompletion);
        SetPrivate(presenter, "_objectiveRewardText", objectiveReward);
        SetPrivate(presenter, "_catalog", catalog);
        SetPrivate(presenter, "_unlocksScrollRect", unlocksScrollRect);
        SetPrivate(presenter, "_unlocksContent", unlocksContent);
        SetPrivate(presenter, "_unlockCardPrefab", unlockTemplate);
        SetPrivate(presenter, "_unlocksEmptyState", unlocksEmpty);
        SetPrivate(presenter, "_unlocksDataUnavailableState", unlocksUnavailable);
        SetPrivate(presenter, "_unlockDetailRoot", unlockDetailRoot);
        SetPrivate(presenter, "_unlockDetailEmptyState", unlockDetailEmpty);
        SetPrivate(presenter, "_unlockNameText", unlockName);
        SetPrivate(presenter, "_unlockTypeText", unlockType);
        SetPrivate(presenter, "_unlockStatusText", unlockStatus);
        SetPrivate(presenter, "_unlockRequirementText", unlockRequirement);
        SetPrivate(presenter, "_purchaseButton", purchaseButton);
        SetPrivate(presenter, "_purchaseButtonLabel", purchaseButtonLabel);
        SetPrivate(presenter, "_purchaseFeedbackText", purchaseFeedback);

        var authoredRows = new List<ObjectiveRowView>();
        if (objectiveTemplate != null) foreach (var achievement in _saveManager.AchievementCatalog) { var row = UnityEngine.Object.Instantiate(objectiveTemplate, objectivesContent); row.gameObject.SetActive(false); authoredRows.Add(row); }
        var authoredCards = new List<UnlockCardView>();
        int cardCount = catalog.Weapons.Count + catalog.PassiveItems.Count + catalog.WeaponPathUnlocks.Count;
        for (int i = 0; i < cardCount; i++) { var card = UnityEngine.Object.Instantiate(unlockTemplate, unlocksContent); card.gameObject.SetActive(false); authoredCards.Add(card); }
        SetPrivate(presenter, "_authoredRows", authoredRows.ToArray());
        SetPrivate(presenter, "_authoredUnlocks", authoredCards.ToArray());
        screenRoot.SetActive(false);
        return new PresenterFixture
        {
            Presenter = presenter,
            ScreenRoot = screenRoot,
            ObjectivesTabRoot = objectivesTabRoot,
            UnlocksTabRoot = unlocksTabRoot,
            UpgradesTabRoot = upgradesTabRoot,
            ObjectivesTabSelected = objectivesTabSelected,
            UnlocksTabSelected = unlocksTabSelected,
            UpgradesTabSelected = upgradesTabSelected,
            ObjectivesScrollRect = objectivesScrollRect,
            UnlocksScrollRect = unlocksScrollRect,
            ObjectivesContent = objectivesContent,
            UnlocksContent = unlocksContent,
            ScrapText = scrapText,
            ObjectivesEmpty = objectivesEmpty,
            ObjectivesUnavailable = objectivesUnavailable,
            ObjectiveNameText = objectiveName,
            ObjectiveDescriptionText = objectiveDescription,
            ObjectiveProgressText = objectiveProgress,
            ObjectiveRewardText = objectiveReward,
            UnlockNameText = unlockName,
            UnlockTypeText = unlockType,
            UnlockStatusText = unlockStatus,
            PurchaseButton = purchaseButton,
            PurchaseButtonLabel = purchaseButtonLabel,
            PurchaseFeedbackText = purchaseFeedback
        };
    }

    private ObjectiveRowView CreateObjectiveTemplate()
    {
        GameObject root = Own(new GameObject("ObjectiveRowTemplate", typeof(RectTransform)));
        root.SetActive(false);
        Button button = root.AddComponent<Button>();
        ObjectiveRowView view = root.AddComponent<ObjectiveRowView>();
        SetPrivate(view, "_button", button);
        SetPrivate(view, "_nameText", CreateText("Name", root.transform));
        SetPrivate(view, "_progressText", CreateText("Progress", root.transform));
        SetPrivate(view, "_progressBar", CreateSlider("ProgressBar", root.transform));
        SetPrivate(view, "_completeStamp", CreateChild("Complete", root.transform));
        SetPrivate(view, "_selectedState", CreateChild("Selected", root.transform));
        return view;
    }

    private UnlockCardView CreateUnlockTemplate()
    {
        GameObject root = Own(new GameObject("UnlockCardTemplate", typeof(RectTransform)));
        root.SetActive(false);
        Button button = root.AddComponent<Button>();
        UnlockCardView view = root.AddComponent<UnlockCardView>();
        SetPrivate(view, "_button", button);
        SetPrivate(view, "_nameText", CreateText("Name", root.transform));
        SetPrivate(view, "_typeText", CreateText("Type", root.transform));
        SetPrivate(view, "_priceText", CreateText("Price", root.transform));
        SetPrivate(view, "_requirementText", CreateText("Requirement", root.transform));
        SetPrivate(view, "_statusText", CreateText("Status", root.transform));
        SetPrivate(view, "_ownedState", CreateChild("Owned", root.transform));
        SetPrivate(view, "_lockedState", CreateChild("Locked", root.transform));
        SetPrivate(view, "_purchasableState", CreateChild("Purchasable", root.transform));
        SetPrivate(view, "_selectedState", CreateChild("Selected", root.transform));
        return view;
    }

    private AchievementDefinition CreateAchievement(string id, string displayName, string description, float target, int reward)
    {
        AchievementDefinition achievement = Own(ScriptableObject.CreateInstance<AchievementDefinition>());
        achievement.name = id;
        SetPrivate(achievement, "_achievementId", id);
        SetPrivate(achievement, "_displayName", displayName);
        SetPrivate(achievement, "_description", description);
        SetPrivate(achievement, "_conditionType", AchievementConditionType.EnemiesKilledTotal);
        SetPrivate(achievement, "_targetValue", target);
        SetPrivate(achievement, "_scrapReward", reward);
        return achievement;
    }

    private PassiveItemData CreatePassive(string id, string displayName, int price)
    {
        PassiveItemData passive = Own(ScriptableObject.CreateInstance<PassiveItemData>());
        passive.name = id;
        SetPrivate(passive, "_displayName", displayName);
        SetPrivate(passive, "_unlockId", id);
        SetPrivate(passive, "_unlockedFromStart", false);
        SetPrivate(passive, "_requirement", new UnlockRequirement { ScrapPrice = price });
        return passive;
    }

    private UnlockCatalog CreateCatalog(params PassiveItemData[] items)
    {
        UnlockCatalog catalog = Own(ScriptableObject.CreateInstance<UnlockCatalog>());
        SetPrivate(catalog, "_weapons", new List<WeaponData>());
        SetPrivate(catalog, "_passiveItems", new List<PassiveItemData>(items));
        return catalog;
    }

    private static GameObject CreateChild(string name, Transform parent)
    {
        GameObject child = new(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject child = new(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child.GetComponent<RectTransform>();
    }

    private static ScrollRect CreateScrollRect(
        string name,
        Transform parent,
        bool useGrid,
        out RectTransform content)
    {
        GameObject scrollObject = new(name, typeof(RectTransform), typeof(ScrollRect));
        scrollObject.transform.SetParent(parent, false);
        RectTransform scrollTransform = scrollObject.GetComponent<RectTransform>();
        scrollTransform.sizeDelta = new Vector2(520f, 220f);

        RectTransform viewport = CreateRect("Viewport", scrollTransform);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = Vector2.zero;
        viewport.offsetMax = Vector2.zero;

        content = CreateRect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, 0f);

        if (useGrid)
        {
            GridLayoutGroup grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(160f, 90f);
            grid.spacing = new Vector2(10f, 10f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
        }
        else
        {
            VerticalLayoutGroup list = content.gameObject.AddComponent<VerticalLayoutGroup>();
            list.spacing = 8f;
            list.childControlHeight = false;
            list.childForceExpandHeight = false;
        }

        ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scrollRect = scrollObject.GetComponent<ScrollRect>();
        scrollRect.content = content;
        scrollRect.viewport = viewport;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        return scrollRect;
    }

    private static void AssertFullyVisible(ScrollRect scrollRect, RectTransform target)
    {
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);
        Canvas.ForceUpdateCanvases();

        Bounds targetBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scrollRect.viewport, target);
        Rect viewportRect = scrollRect.viewport.rect;
        Assert.That(targetBounds.max.y, Is.LessThanOrEqualTo(viewportRect.yMax + 0.5f));
        Assert.That(targetBounds.min.y, Is.GreaterThanOrEqualTo(viewportRect.yMin - 0.5f));
    }

    private static Button CreateButton(string name, Transform parent)
    {
        GameObject child = new(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child.AddComponent<Button>();
    }

    private static Slider CreateSlider(string name, Transform parent)
    {
        GameObject child = new(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child.AddComponent<Slider>();
    }

    private static TextMeshProUGUI CreateText(string name, Transform parent)
    {
        GameObject child = new(name, typeof(RectTransform), typeof(CanvasRenderer));
        child.transform.SetParent(parent, false);
        return child.AddComponent<TextMeshProUGUI>();
    }

    private T Own<T>(T value) where T : UnityEngine.Object
    {
        _owned.Add(value);
        return value;
    }

    private static void SetPrivate(object instance, string fieldName, object value)
    {
        FieldInfo field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing field '{fieldName}' on {instance.GetType().Name}.");
        field.SetValue(instance, value);
    }

    private static void SetSaveManagerInstance(SaveManager instance)
    {
        PropertyInfo property = typeof(SaveManager).GetProperty(nameof(SaveManager.Instance), BindingFlags.Static | BindingFlags.Public);
        MethodInfo setter = property?.GetSetMethod(true);
        Assert.That(setter, Is.Not.Null, "SaveManager.Instance private setter was not found.");
        setter.Invoke(null, new object[] { instance });
    }

    private sealed class PresenterFixture
    {
        public ObjectivesMenuUI Presenter;
        public GameObject ScreenRoot;
        public GameObject ObjectivesTabRoot;
        public GameObject UnlocksTabRoot;
        public GameObject UpgradesTabRoot;
        public GameObject ObjectivesTabSelected;
        public GameObject UnlocksTabSelected;
        public GameObject UpgradesTabSelected;
        public ScrollRect ObjectivesScrollRect;
        public ScrollRect UnlocksScrollRect;
        public RectTransform ObjectivesContent;
        public RectTransform UnlocksContent;
        public TextMeshProUGUI ScrapText;
        public GameObject ObjectivesEmpty;
        public GameObject ObjectivesUnavailable;
        public TextMeshProUGUI ObjectiveNameText;
        public TextMeshProUGUI ObjectiveDescriptionText;
        public TextMeshProUGUI ObjectiveProgressText;
        public TextMeshProUGUI ObjectiveRewardText;
        public TextMeshProUGUI UnlockNameText;
        public TextMeshProUGUI UnlockTypeText;
        public TextMeshProUGUI UnlockStatusText;
        public Button PurchaseButton;
        public TextMeshProUGUI PurchaseButtonLabel;
        public TextMeshProUGUI PurchaseFeedbackText;
    }
}
