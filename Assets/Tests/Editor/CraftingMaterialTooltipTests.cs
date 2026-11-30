using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class CraftingMaterialTooltipTests
{
    private const string MenuPath = "Assets/Prefabs/UI/RunMenus/CraftingMenu.prefab";
    private const string Gameplay = "Assets/Scenes/GameplayScene.unity";

    [Test]
    public void DropIndexReadsActualSpawnRulesAndCurrentTables()
    {
        var scene = EditorSceneManager.OpenPreviewScene(Gameplay);
        try
        {
            var warnings = new List<string>();
            var index = CraftingMaterialSources.Build(scene, warnings.Add);
            string[] slime = { "Junk Slime", "Hellfire Slime" };
            string[] chaser = { "Chaser Bot", "Shocker Bot" };
            string[] drone = { "Vigilance Drone", "Bomber Drone" };
            CollectionAssert.IsEmpty(warnings, string.Join(System.Environment.NewLine, warnings));
            CollectionAssert.AreEqual(slime, Names(index, MaterialType.SheetMetal));
            CollectionAssert.AreEqual(slime.Concat(chaser), Names(index, MaterialType.MetalPipe));
            CollectionAssert.AreEqual(slime.Concat(drone), Names(index, MaterialType.Gears));
            CollectionAssert.AreEqual(new[] { "Junk Slime (Rare)", "Hellfire Slime" }, Names(index, MaterialType.JellifiedFuel));
            CollectionAssert.AreEqual(new[] { "Vigilance Drone (Rare)", "Bomber Drone" }, Names(index, MaterialType.PlasticExplosive));
            CollectionAssert.AreEqual(new[] { "Chaser Bot (Rare)", "Shocker Bot" }, Names(index, MaterialType.Wiring));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void TutorialHoldDoesNotPermanentlyHideNormalRunSources()
    {
        var scene = EditorSceneManager.OpenPreviewScene(Gameplay);
        const BindingFlags privateFields = BindingFlags.Instance | BindingFlags.NonPublic;
        var instance = typeof(TutorialDirector).GetProperty(nameof(TutorialDirector.Instance));
        var prior = TutorialDirector.Instance;
        try
        {
            var roots = scene.GetRootGameObjects();
            var director = roots.SelectMany(go => go.GetComponentsInChildren<TutorialDirector>(true)).Single();
            var saved = (List<(Behaviour component, bool enabled)>)typeof(TutorialDirector)
                .GetField("_normalSystems", privateFields).GetValue(director);
            var spawners = roots.SelectMany(go => go.GetComponentsInChildren<OrbitalSpawner>()).Cast<Behaviour>()
                .Concat(roots.SelectMany(go => go.GetComponentsInChildren<ZoneSpawner>()));
            var before = CraftingMaterialSources.Build(scene);
            foreach (var system in spawners)
            {
                saved.Add((system, system.enabled));
                system.enabled = false;
            }

            instance.GetSetMethod(true).Invoke(null, new object[] { director });
            typeof(TutorialDirector).GetField("_active", privateFields).SetValue(director, true);
            var during = CraftingMaterialSources.Build(scene);
            Assert.That(Names(during, MaterialType.Wiring), Does.Contain("Chaser Bot (Rare)"));
            foreach (MaterialType material in System.Enum.GetValues(typeof(MaterialType)))
                CollectionAssert.AreEqual(Names(before, material), Names(during, material));
        }
        finally
        {
            instance.GetSetMethod(true).Invoke(null, new object[] { prior });
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void PartialWeightsExposeLastEntryAndWarnWithoutChangingTheTable()
    {
        var config = ScriptableObject.CreateInstance<MaterialDropConfig>();
        try
        {
            var pool = (List<MaterialDropEntry>)config.Pool;
            pool.Add(new MaterialDropEntry { Material = MaterialType.Gears, WeightPercent = 60 });
            pool.Add(new MaterialDropEntry { Material = MaterialType.SheetMetal, WeightPercent = 0 });
            pool.Add(new MaterialDropEntry { Material = MaterialType.Wiring, WeightPercent = 0 });
            var warnings = new List<string>();
            CollectionAssert.AreEquivalent(new[] { MaterialType.Gears, MaterialType.Wiring },
                CraftingMaterialSources.CollectRollableMaterials(config, warnings.Add));
            Assert.That(warnings.Single(), Does.Contain("60%"));
            Assert.That(pool[2].WeightPercent, Is.Zero);
            pool[0].WeightPercent = 100;
            CollectionAssert.AreEquivalent(new[] { MaterialType.Gears },
                CraftingMaterialSources.CollectRollableMaterials(config));
        }
        finally { Object.DestroyImmediate(config); }
    }

    [TestCase(-198, 104)]
    [TestCase(184, -115)]
    [TestCase(184, 104)]
    public void PopupPlacementStaysInsideCanvas(float rowX, float rowY)
    {
        var canvas = new Rect(-200, -120, 400, 240);
        var size = new Vector2(170, 80);
        var placement = CraftingMaterialTooltip.Place(canvas, new Vector2(rowX, rowY), size);
        Assert.That(placement.x, Is.GreaterThanOrEqualTo(canvas.xMin));
        Assert.That(placement.x + size.x, Is.LessThanOrEqualTo(canvas.xMax));
        Assert.That(placement.y, Is.LessThanOrEqualTo(canvas.yMax));
        Assert.That(placement.y - size.y, Is.GreaterThanOrEqualTo(canvas.yMin));
    }

    [Test]
    public void AuthoredMenuBindsAllFourReadoutsAndTooltipStaysPassive()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MenuPath);
            var menu = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var view = menu.GetComponentInChildren<CraftingMenuView>(true);
            view.gameObject.SetActive(true);
            // For this editor fixture call the lifecycle/timing steps explicitly, while using
            // UGUI's actual pointer event dispatch on the authored rows.
            Invoke(view, "OnEnable");
            var tip = view.GetComponent<CraftingMaterialTooltip>();
            Assert.That(tip, Is.Not.Null);
            var eventSystem = new GameObject("Tooltip test EventSystem", typeof(EventSystem));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(eventSystem, scene);
            var pointer = new PointerEventData(eventSystem.GetComponent<EventSystem>()) { position = new Vector2(240, 160) };
            var inventory = menu.AddComponent<MaterialInventory>();
            var views = new[] { view.BalanceReadout, view.UpgradeReadout, view.TinkerReadout, view.AdvancedReadout };
            for (int i = 0; i < views.Length; i++)
            {
                view.ShowPanel(i == 0 ? null : new[] { view.UpgradePanel, view.TinkerPanel, view.AdvancedPanel }[i - 1]);
                var readout = views[i];
                readout.Bind(inventory, i == 0 ? null : new[] { new MaterialCost(MaterialType.Wiring, 2) });
                var row = readout.Entries.Single(e => e.Type == MaterialType.Wiring);
                Assert.That(row.Root.activeInHierarchy, Is.True, readout.name);
                Assert.That(row.Quantity.text, Is.EqualTo(i == 0 ? "0" : "0/2"));
                Assert.That(row.Icon.raycastTarget && row.Quantity.raycastTarget, Is.True);
                Assert.That(row.Root.GetComponent<Selectable>(), Is.Null);
                Assert.That(ExecuteEvents.Execute(row.Root, pointer, ExecuteEvents.pointerEnterHandler), Is.True);
                ShowAfterDelay(tip);
                Assert.That(tip.IsShowing, Is.True, readout.name);
                var tooltip = view.Canvas.transform.Find("Material Source Tooltip");
                CollectionAssert.AreEqual(new[] { "Wiring", "No known enemy source" },
                    tooltip.GetComponentsInChildren<TMP_Text>().Select(t => t.text));
                Assert.That(tooltip.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
                Assert.That(tooltip.GetComponentsInChildren<Graphic>().Any(g => g.raycastTarget), Is.False);
                if (i == 0)
                {
                    // Switch materials, then deliver the pointer exit from the old row.
                    var next = readout.Entries.Single(e => e.Type == MaterialType.Gears);
                    ExecuteEvents.Execute(next.Root, pointer, ExecuteEvents.pointerEnterHandler);
                    ExecuteEvents.Execute(row.Root, pointer, ExecuteEvents.pointerExitHandler);
                    ShowAfterDelay(tip);
                    Assert.That(tooltip.GetComponentsInChildren<TMP_Text>().First().text, Is.EqualTo("Gears"));
                    ExecuteEvents.Execute(next.Root, pointer, ExecuteEvents.pointerExitHandler);
                }
                else
                {
                    readout.Bind(inventory, new[] { new MaterialCost(MaterialType.Wiring, 3) });
                    Assert.That(tip.IsShowing, Is.False);
                    Assert.That(row.Quantity.text, Is.EqualTo("0/3"));
                }
                Assert.That(tip.IsShowing, Is.False);
            }
            view.ShowPanel(null);
            var balance = view.BalanceReadout.Entries.First();
            ExecuteEvents.Execute(balance.Root, pointer, ExecuteEvents.pointerEnterHandler);
            ShowAfterDelay(tip);
            view.gameObject.SetActive(false);
            Assert.That(tip.IsShowing, Is.False);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void PopupPrefersTwelveUnitCursorGapAndFollowsMovement()
    {
        var canvas = new Rect(-450, -320, 900, 640);
        var size = new Vector2(300, 141);
        Assert.That(CraftingMaterialTooltip.Place(canvas, Vector2.zero, size), Is.EqualTo(new Vector2(12, -12)));
        Assert.That(CraftingMaterialTooltip.Place(canvas, new Vector2(38, 22), size), Is.EqualTo(new Vector2(50, 10)));
        Assert.That(CraftingMaterialTooltip.Place(canvas, new Vector2(410, -280), size), Is.EqualTo(new Vector2(98, -127)));
    }

    [Test]
    public void EveryConfiguredDropSourceHasASilhouetteAndAppearsInTheTooltip()
    {
        var gameplay = EditorSceneManager.OpenPreviewScene(Gameplay);
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var sources = CraftingMaterialSources.Build(gameplay);
            var enemies = System.Enum.GetValues(typeof(MaterialType)).Cast<MaterialType>()
                .SelectMany(material => sources.Get(material)).Select(source => source.PrefabName).Distinct().ToArray();
            Assert.That(enemies.Length, Is.EqualTo(6));
            foreach (var enemy in enemies)
            {
                Sprite icon = Resources.Load<Sprite>(CraftingMaterialTooltip.SilhouetteFolder + enemy);
                Assert.That(icon, Is.Not.Null, enemy);
                Assert.That(icon.rect.width, Is.GreaterThan(50), enemy);
            }

            var menu = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MenuPath), scene);
            var view = menu.GetComponentInChildren<CraftingMenuView>(true);
            view.gameObject.SetActive(true);
            Invoke(view, "OnEnable");
            var tip = view.GetComponent<CraftingMaterialTooltip>();
            typeof(CraftingMaterialTooltip).GetField("_sources", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(tip, sources);
            var eventSystem = new GameObject("Tooltip test EventSystem", typeof(EventSystem));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(eventSystem, scene);
            var pointer = new PointerEventData(eventSystem.GetComponent<EventSystem>()) { position = new Vector2(240, 160) };
            var row = view.BalanceReadout.Entries.Single(e => e.Type == MaterialType.Wiring);
            ExecuteEvents.Execute(row.Root, pointer, ExecuteEvents.pointerEnterHandler);
            pointer.position = new Vector2(286, 185);
            ExecuteEvents.Execute(row.Root, pointer, ExecuteEvents.pointerMoveHandler);
            Assert.That(typeof(CraftingMaterialTooltip).GetField("_pointerPosition", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(tip), Is.EqualTo(pointer.position));
            ShowAfterDelay(tip);
            var popup = view.Canvas.transform.Find("Material Source Tooltip");
            // Preview scenes have no Game view resolution; verify the real row layout at its designed width.
            ((RectTransform)popup).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 300f);
            CollectionAssert.AreEqual(new[] { "Wiring", "Dropped by:", "Chaser Bot (Rare)", "Shocker Bot" },
                popup.GetComponentsInChildren<TMP_Text>().Select(t => t.text));
            var icons = popup.GetComponentsInChildren<Image>().Where(image => image.sprite != null).ToArray();
            CollectionAssert.AreEqual(new[] { "Chaser", "Chaser_Elite" }, icons.Select(image => image.sprite.name));
            Assert.That(icons.All(image => !image.raycastTarget), Is.True);
            Assert.That((Color32)icons[0].color, Is.EqualTo(new Color32(165, 171, 168, 255)));
            Assert.That((Color32)icons[1].color, Is.EqualTo(new Color32(105, 172, 255, 255)));
            Assert.That(sources.Get(MaterialType.JellifiedFuel).Single(source => source.Name == "Hellfire Slime").SilhouetteTint,
                Is.EqualTo(new Color32(118, 220, 122, 255)));
            Assert.That(sources.Get(MaterialType.PlasticExplosive).Single(source => source.Name == "Bomber Drone").SilhouetteTint,
                Is.EqualTo(new Color32(245, 211, 90, 255)));
            var labels = popup.GetComponentsInChildren<TextMeshProUGUI>().Where(label => label.name == "Enemy Name").ToArray();
            Assert.That(labels.Length, Is.EqualTo(icons.Length));
            for (int i = 0; i < labels.Length; i++)
            {
                var label = labels[i];
                Assert.That(label.transform.parent, Is.EqualTo(icons[i].transform.parent));
                Assert.That(label.rectTransform.offsetMin.x, Is.GreaterThan(icons[i].rectTransform.rect.width));
                Assert.That(label.rectTransform.rect.height, Is.GreaterThan(label.fontSize), label.text);
                label.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: true);
                Assert.That(label.isTextTruncated, Is.False, label.text);
                int visibleGlyphs = label.textInfo.characterInfo.Take(label.textInfo.characterCount).Count(glyph => glyph.isVisible);
                Assert.That(visibleGlyphs, Is.EqualTo(label.text.Count(c => !char.IsWhiteSpace(c))), label.text);
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            EditorSceneManager.ClosePreviewScene(gameplay);
        }
    }

    private static IEnumerable<string> Names(CraftingMaterialSources sources, MaterialType material) =>
        sources.Get(material).Select(source => source.Name);

    private static void ShowAfterDelay(CraftingMaterialTooltip tip)
    {
        typeof(CraftingMaterialTooltip).GetField("_showAt", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(tip, float.NegativeInfinity);
        Invoke(tip, "LateUpdate");
    }

    private static void Invoke(object target, string method) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
}
