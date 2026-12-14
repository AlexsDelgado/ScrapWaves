using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public class BossHudEndlessTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void EndlessBossRows_TrackDamageSeparatelyAndResetOnRespawn()
    {
        var owner = new GameObject("BossManager");
        var manager = owner.AddComponent<BossManager>();
        var hudRoot = new GameObject("HUD", typeof(RectTransform), typeof(Canvas));
        var hud = hudRoot.AddComponent<BossHealthBarHud>();

        EnemyHealth stalker = MakeBoss(owner.transform, "The Stalker", 100);
        EnemyHealth destroyer = MakeBoss(owner.transform, "The Destroyer", 200);
        try
        {
            hud.AuthorUi();
            typeof(BossHealthBarHud).GetField("_bossManager", Private).SetValue(hud, manager);
            Invoke(hud, "OnEnable");
            Invoke(manager, "RegisterEndlessBoss", stalker);
            Invoke(manager, "RegisterEndlessBoss", destroyer);
            Assert.That(manager.ActiveBosses, Is.Empty, "Endless bosses must not become Overheat objectives.");

            Transform first = hudRoot.transform.Find("BossHealthBar");
            Transform second = hudRoot.transform.Find("BossHealthBar_Additional_1");
            Assert.That(first.gameObject.activeSelf && second.gameObject.activeSelf, Is.True);
            Assert.That(first.Find("BossName").GetComponent<TMP_Text>().text, Is.EqualTo("The Stalker"));
            Assert.That(second.Find("BossName").GetComponent<TMP_Text>().text, Is.EqualTo("The Destroyer"));
            Assert.That(((RectTransform)second).anchoredPosition.y, Is.LessThan(((RectTransform)first).anchoredPosition.y));

            Image main = Img(first, "Fill");
            Image trail = Img(first, "DamageTrail");
            object row = ((IList)typeof(BossHealthBarHud).GetField("_rows", Private).GetValue(hud))[0];
            Color resting = main.color;
            Assert.That(stalker.ApplyDamage(40), Is.True);
            Invoke(hud, "TickRow", row, .05f);
            Assert.That(main.fillAmount, Is.InRange(.60f, .99f), "The main fill immediately animates toward HP.");
            Assert.That(main.color, Is.Not.EqualTo(resting));
            Assert.That(trail.fillAmount, Is.EqualTo(1f));
            Assert.That(HudUiWire.FindTmp(first, "BossHealthValue").text, Is.EqualTo("60 / 100"));
            Assert.That(HudUiWire.FindTmp(second, "BossHealthValue").text, Is.EqualTo("200 / 200"));
            for (int i = 0; i < 5; i++) Invoke(hud, "TickRow", row, .1f);
            Assert.That(trail.fillAmount, Is.LessThan(1f));
            Assert.That(trail.fillAmount, Is.GreaterThan(main.fillAmount));

            Assert.That(stalker.ApplyDamage(60), Is.True);
            Assert.That(first.gameObject.activeSelf, Is.False);
            Assert.That(second.gameObject.activeSelf, Is.True);
            Assert.That(manager.EndlessBosses.Count, Is.EqualTo(1));
            EnemyHealth respawn = MakeBoss(owner.transform, "The Stalker", 130);
            Invoke(manager, "RegisterEndlessBoss", respawn);
            Assert.That(first.gameObject.activeSelf, Is.True);
            Assert.That(main.fillAmount, Is.EqualTo(1f));
            Assert.That(trail.fillAmount, Is.EqualTo(1f));
            Assert.That(HudUiWire.FindTmp(first, "BossHealthValue").text, Is.EqualTo("130 / 130"));
        }
        finally
        {
            Invoke(hud, "OnDisable");
            Invoke(manager, "OnDisable");
            Object.DestroyImmediate(hudRoot);
            Object.DestroyImmediate(owner);
        }
    }

    private static Image Img(Transform row, string name) => row.Find($"Bar/HealthFill/{name}").GetComponent<Image>();

    private static EnemyHealth MakeBoss(Transform parent, string name, int maxHealth)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent);
        var health = obj.AddComponent<EnemyHealth>();
        health.ApplyConfiguredMaxHealth(maxHealth);
        return health;
    }

    private static void Invoke(object instance, string method, params object[] args)
        => instance.GetType().GetMethod(method, Private).Invoke(instance, args);
}
