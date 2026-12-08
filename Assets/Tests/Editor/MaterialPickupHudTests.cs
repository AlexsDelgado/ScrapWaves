using System;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public class MaterialPickupHudTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private GameObject _player;
    private GameObject _hud;
    private MaterialInventory _inventory;
    private MaterialInventoryHUD _controller;
    private MaterialInventoryDisplayView _view;

    [SetUp]
    public void SetUp()
    {
        _player = new GameObject("Test player");
        _inventory = _player.AddComponent<MaterialInventory>();
        _hud = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/GameplayHud V2.prefab"));
        _controller = _hud.transform.Find("GameplayHudCanvas/MaterialStrip")?.GetComponent<MaterialInventoryHUD>()
            ?? Array.Find(_hud.GetComponentsInChildren<MaterialInventoryHUD>(true), h => h.name == "MaterialStrip");
        Assert.That(_controller, Is.Not.Null);
        _view = _controller.GetComponentInChildren<MaterialInventoryDisplayView>(true);
        typeof(MaterialInventoryHUD).GetField("_inventory", Private).SetValue(_controller, _inventory);
        typeof(MaterialInventoryHUD).GetMethod("BindInventory", Private).Invoke(_controller, null);
    }

    [TearDown]
    public void TearDown()
    {
        if (_controller != null)
            typeof(MaterialInventoryHUD).GetMethod("OnDisable", Private).Invoke(_controller, null);
        Object.DestroyImmediate(_hud);
        Object.DestroyImmediate(_player);
    }

    [Test]
    public void GameplaySceneUsesTheCenteredMaterialStrip()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameplayScene.unity", OpenSceneMode.Additive);
        try
        {
            MaterialInventoryHUD strip = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                strip = Array.Find(root.GetComponentsInChildren<MaterialInventoryHUD>(true), h => h.name == "MaterialStrip");
                if (strip != null) break;
            }

            Assert.That(strip, Is.Not.Null);
            var content = (RectTransform)strip.GetComponentInChildren<MaterialInventoryDisplayView>(true).transform;
            Assert.That(content.anchorMin, Is.EqualTo(new Vector2(.5f, 0f)));
            Assert.That(content.anchorMax, Is.EqualTo(content.anchorMin));
            AssertStartupLayout((RectTransform)strip.transform, content);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void MaterialStripIsCenteredAndSizedOnItsFirstLayoutBeforeAnyPickup()
    {
        var strip = (RectTransform)_controller.transform;
        var display = (RectTransform)_view.transform;
        var layoutRoot = AssertStartupLayout(strip, display);

        Vector3 before = Row(MaterialType.Gears).localPosition;
        Assert.That(Amount(MaterialType.Gears).text, Is.EqualTo("0"));
        _inventory.AddPickup(MaterialType.Gears, 1);
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(layoutRoot);
        Assert.That(Row(MaterialType.Gears).localPosition, Is.EqualTo(before));
        Assert.That(Amount(MaterialType.Gears).text, Is.EqualTo("1"));
    }

    [Test]
    public void WorldReceiverUpdatesCountAndShowsActualGainOverOnlyThatMaterial()
    {
        var receiver = _player.AddComponent<MaterialPickupReceiver>();
        typeof(MaterialPickupReceiver).GetField("_inventory", Private).SetValue(receiver, _inventory);
        _inventory.Add(MaterialType.Gears, 5);
        receiver.GrantMaterial(MaterialType.Gears, 2);
        Assert.That(Amount(MaterialType.Gears).text, Is.EqualTo("7"));
        Transform popup = Popup(MaterialType.Gears);
        Assert.That(popup.parent, Is.EqualTo(Amount(MaterialType.Gears).transform));
        Assert.That(popup.GetComponent<TMP_Text>().text, Is.EqualTo("+2"));
        Assert.That(popup.GetComponent<TMP_Text>().raycastTarget, Is.False);
        Assert.That(Popup(MaterialType.Wiring), Is.Null);
    }

    [Test]
    public void BurstMergesWithinWindowAndMaterialsRemainIndependent()
    {
        _inventory.AddPickup(MaterialType.Gears, 1);
        Advance(.10f);
        _inventory.AddPickup(MaterialType.Gears, 2);
        _inventory.AddPickup(MaterialType.Wiring, 1);
        Assert.That(Popup(MaterialType.Gears).GetComponent<TMP_Text>().text, Is.EqualTo("+3"));
        Assert.That(Popup(MaterialType.Wiring).GetComponent<TMP_Text>().text, Is.EqualTo("+1"));
        Advance(.16f);
        _inventory.AddPickup(MaterialType.Gears, 1);
        Assert.That(Popup(MaterialType.Gears).GetComponent<TMP_Text>().text, Is.EqualTo("+1"));
        Assert.That(Amount(MaterialType.Gears).text, Is.EqualTo("4"));
    }

    [Test]
    public void OrdinaryGrantsSpendingAndInvalidPickupsStaySilent()
    {
        _inventory.Add(MaterialType.Gears, 7);
        Assert.That(_inventory.TrySpend(new[] { new MaterialCost(MaterialType.Gears, 2) }), Is.True);
        _inventory.AddPickup(MaterialType.Gears, 0);
        Assert.That(Amount(MaterialType.Gears).text, Is.EqualTo("5"));
        Assert.That(Popup(MaterialType.Gears), Is.Null);
    }

    [Test]
    public void NumberRisesThenFallsAndIconResets()
    {
        RectTransform icon = Row(MaterialType.Gears).Find("Icon") as RectTransform;
        Vector3 rest = icon.localScale;
        _inventory.AddPickup(MaterialType.Gears, 1);
        var popup = (RectTransform)Popup(MaterialType.Gears);
        float start = popup.anchoredPosition.y;
        Advance(.10f);
        Assert.That(popup.anchoredPosition.y, Is.GreaterThan(start));
        Assert.That(icon.localScale.x / rest.x, Is.EqualTo(1.12f).Within(.001f));
        Advance(.10f);
        float peak = popup.anchoredPosition.y;
        Advance(.25f);
        Assert.That(popup.anchoredPosition.y, Is.LessThan(peak));
        Assert.That(popup.GetComponent<TMP_Text>().color.a, Is.LessThan(1f));
        Advance(.11f);
        Assert.That(popup.gameObject.activeSelf, Is.False);
        Assert.That(icon.localScale, Is.EqualTo(rest));
    }

    [Test]
    public void ReducedMotionUsesStaticReadableTextWithoutPulse()
    {
        var prior = PresentationAccessibilityRuntime.Current;
        try
        {
            PresentationAccessibilityRuntime.Apply(prior.WithReducedMotion(true));
            var icon = (RectTransform)Row(MaterialType.Gears).Find("Icon");
            Vector3 rest = icon.localScale;
            _inventory.AddPickup(MaterialType.Gears, 1);
            var popup = (RectTransform)Popup(MaterialType.Gears);
            Vector2 start = popup.anchoredPosition;
            Advance(.10f);
            Assert.That(popup.anchoredPosition, Is.EqualTo(start));
            Assert.That(icon.localScale, Is.EqualTo(rest));
            Advance(.36f);
            Assert.That(popup.GetComponent<TMP_Text>().color.a, Is.EqualTo(1f));
            Advance(.15f);
            Assert.That(popup.gameObject.activeSelf, Is.False);
        }
        finally { PresentationAccessibilityRuntime.Apply(prior); }
    }

    [Test]
    public void TutorialPickupReportsGainOnlyOnce()
    {
        var singleton = typeof(TutorialDirector).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = singleton.GetValue(null);
        var director = _player.AddComponent<TutorialDirector>();
        var dropObject = new GameObject("Tutorial loot");
        try
        {
            singleton.SetValue(null, director);
            typeof(TutorialDirector).GetField("_active", Private).SetValue(director, true);
            typeof(TutorialDirector).GetField("_inventory", Private).SetValue(director, _inventory);
            var drop = dropObject.AddComponent<TutorialPickup>();
            typeof(TutorialPickup).GetField("_material", Private).SetValue(drop, MaterialType.Gears);
            drop.Arm(director, 2, Vector3.zero);
            drop.Collect();
            drop.Collect();
            Assert.That(Amount(MaterialType.Gears).text, Is.EqualTo("2"));
            Assert.That(Popup(MaterialType.Gears).GetComponent<TMP_Text>().text, Is.EqualTo("+2"));
        }
        finally
        {
            singleton.SetValue(null, previous);
            Object.DestroyImmediate(dropObject);
        }
    }

    [Test]
    public void DisablingHudClearsFeedbackAndUnsubscribes()
    {
        _inventory.AddPickup(MaterialType.Gears, 1);
        typeof(MaterialInventoryHUD).GetMethod("OnDisable", Private).Invoke(_controller, null);
        Assert.That(Popup(MaterialType.Gears).gameObject.activeSelf, Is.False);
        _inventory.AddPickup(MaterialType.Wiring, 2);
        Assert.That(Popup(MaterialType.Wiring), Is.Null);
    }

    private static RectTransform AssertStartupLayout(RectTransform strip, RectTransform display)
    {
        var layoutRoot = strip.GetComponent<UnityEngine.UI.LayoutGroup>() != null ? strip : display;
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(layoutRoot);

        Assert.That(display.rect.height, Is.GreaterThanOrEqualTo(39f));
        Assert.That(display.rect.width, Is.GreaterThan(500f));
        var corners = new Vector3[4];
        display.GetLocalCorners(corners);
        Vector3 center = display.localPosition + (corners[0] + corners[2]) * .5f;
        Vector3 bottom = display.localPosition + corners[0];
        Assert.That(center.x, Is.EqualTo(0f).Within(.1f));
        Assert.That(bottom.y, Is.EqualTo(0f).Within(.1f));

        return layoutRoot;
    }

    private void Advance(float delta) => typeof(MaterialInventoryDisplayView)
        .GetMethod("AdvancePickupFeedback", Private).Invoke(_view, new object[] { delta });

    private Transform Row(MaterialType type) => _view.transform.Find(MaterialCatalog.GetDisplayName(type));
    private TMP_Text Amount(MaterialType type) => Row(type).Find("Amount").GetComponent<TMP_Text>();
    private Transform Popup(MaterialType type) => Amount(type).transform.Find("PickupGain");
}
