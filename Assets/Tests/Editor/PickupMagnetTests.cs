using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PickupMagnetTests
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly MaterialType Material = default;

    [Test]
    public void Material_KeepsFollowingOutsideRangeAndResetsWhenReused()
    {
        var player = new GameObject("Material receiver");
        var item = new GameObject("Material drop");
        try
        {
            var inventory = player.AddComponent<MaterialInventory>();
            var receiver = player.AddComponent<MaterialPickupReceiver>();
            Invoke(receiver, "Awake");
            Invoke(receiver, "OnEnable");
            var drop = item.AddComponent<MaterialDrop>();
            ActivateMaterial(drop);

            player.transform.position = Vector3.right * 30f;
            Tick(drop);
            Assert.That(item.transform.position.x, Is.Zero);

            player.transform.position = Vector3.right * 4f;
            Tick(drop);
            float start = item.transform.position.x;
            Assert.That(start, Is.GreaterThan(0f));

            player.transform.position = new Vector3(30f, 8f, 0f);
            Tick(drop);
            Assert.That(item.transform.position.x, Is.GreaterThan(start));
            Assert.That(item.transform.position.y, Is.GreaterThan(0f));
            Assert.That(inventory.GetAmount(Material), Is.Zero);

            for (int step = 0; step < 100 && inventory.GetAmount(Material) == 0; step++)
                Tick(drop);
            Assert.That(inventory.GetAmount(Material), Is.EqualTo(2));

            item.transform.position = Vector3.zero;
            ActivateMaterial(drop);
            Tick(drop);
            Assert.That(item.transform.position, Is.EqualTo(Vector3.zero));
        }
        finally
        {
            Object.DestroyImmediate(item);
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void WorldPickup_KeepsFollowingOutsideRangeWithAuraHiddenAndCollectsOnce()
    {
        var player = new GameObject("Player");
        var item = new GameObject("World pickup");
        var aura = new GameObject("Aura");
        FieldInfo playerSingleton = typeof(PlayerMovement).GetField("s_Instance", BindingFlags.Static | BindingFlags.NonPublic);
        object previousPlayer = playerSingleton.GetValue(null);
        try
        {
            player.SetActive(false);
            playerSingleton.SetValue(null, player.AddComponent<PlayerMovement>());
            var pickup = item.AddComponent<WorldPickup>();
            var reward = new TestPickable();
            Set(pickup, "_pickable", reward);
            Set(pickup, "_fallToGround", false);
            pickup.BobAmplitude = 0f;
            Invoke(pickup, "OnEnable");

            var readability = new GroundPickupReadability(item.transform);
            var renderer = aura.AddComponent<MeshRenderer>();
            Set(readability, "_aura", renderer);
            Set(pickup, "_readability", readability);

            player.transform.position = Vector3.right * 30f;
            Tick(pickup);
            Assert.That(item.transform.position.x, Is.Zero);
            Assert.That(renderer.enabled, Is.True);

            player.transform.position = Vector3.right * 4f;
            Tick(pickup);
            float start = item.transform.position.x;
            Assert.That(start, Is.GreaterThan(0f));
            Assert.That(renderer.enabled, Is.False);

            player.transform.position = new Vector3(30f, 8f, 0f);
            Tick(pickup);
            Assert.That(item.transform.position.x, Is.GreaterThan(start));
            Assert.That(item.transform.position.y, Is.GreaterThan(0f));
            Assert.That(renderer.enabled, Is.False);

            for (int step = 0; step < 100; step++)
                Tick(pickup);
            Assert.That(reward.Collected, Is.EqualTo(1));

            item.transform.position = Vector3.zero;
            Invoke(pickup, "OnEnable");
            Tick(pickup);
            Assert.That(item.transform.position, Is.EqualTo(Vector3.zero));
        }
        finally
        {
            playerSingleton.SetValue(null, previousPlayer);
            Object.DestroyImmediate(item);
            Object.DestroyImmediate(aura);
            Object.DestroyImmediate(player);
        }
    }

    private static void ActivateMaterial(MaterialDrop drop)
    {
        LogAssert.Expect(LogType.Warning, new Regex("MaterialDrop: no hay VisualPrefab"));
        drop.ActivateFromPool(null, Material, 2);
        Set(drop, "_isFalling", false);
    }

    private static void Tick(MonoBehaviour target) => Invoke(target, "Tick", 0.1f);

    private static void Set(object target, string name, object value) =>
        target.GetType().GetField(name, InstanceFields).SetValue(target, value);

    private static void Invoke(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, InstanceFields).Invoke(target, args);

    private sealed class TestPickable : IPickable
    {
        public int Collected { get; private set; }
        public void OnPickedUp() => Collected++;
    }
}
