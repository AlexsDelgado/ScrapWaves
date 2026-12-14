using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class CraftingSignLightingTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void GameplaySignsFollowTheirOwnBenchWithoutChangingTheSharedMaterial()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameplayScene.unity", OpenSceneMode.Additive);
        CraftingSignLighting[] signs = null;
        try
        {
            signs = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CraftingSignLighting>(true)).ToArray();
            Assert.That(signs, Has.Length.EqualTo(2));
            var first = Get<CraftingStation>(signs[0], "_station");
            var second = Get<CraftingStation>(signs[1], "_station");
            Assert.That(first, Is.Not.Null);
            Assert.That(second, Is.Not.Null.And.Not.SameAs(first));
            Assert.That(Mathf.Sign(first.transform.position.z), Is.EqualTo(Mathf.Sign(signs[0].transform.position.z)));
            Assert.That(Mathf.Sign(second.transform.position.z), Is.EqualTo(Mathf.Sign(signs[1].transform.position.z)));
            var lightsMaterial = Get<Material>(signs[0], "_lightsMaterial");
            Assert.That(Get<Material>(signs[1], "_lightsMaterial"), Is.SameAs(lightsMaterial));
            float authored = lightsMaterial.GetFloat("_Intensity");
            Assert.That(authored, Is.GreaterThan(0f));

            foreach (CraftingSignLighting sign in signs)
            {
                Call(sign, "Awake");
                Call(sign, "OnEnable");
            }

            Call(first, "SetAvailability", true);
            Call(second, "SetAvailability", true);
            Verify(signs[0], authored, true);
            Verify(signs[1], authored, true);

            Call(first, "SetAvailability", false);
            Verify(signs[0], 0f, false);
            Verify(signs[1], authored, true);

            Call(second, "SetAvailability", false);
            Call(first, "SetAvailability", true);
            Verify(signs[0], authored, true);
            Verify(signs[1], 0f, false);

            Assert.That(lightsMaterial.GetFloat("_Intensity"), Is.EqualTo(authored));
        }
        finally
        {
            if (signs != null)
                foreach (CraftingSignLighting sign in signs)
                    Call(sign, "OnDisable");
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void Verify(CraftingSignLighting sign, float intensity, bool lit)
    {
        var renderer = Get<MeshRenderer>(sign, "_marquee");
        var material = Get<Material>(sign, "_lightsMaterial");
        int slot = System.Array.IndexOf(renderer.sharedMaterials, material);
        Assert.That(slot, Is.GreaterThanOrEqualTo(0));
        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block, slot);
        Assert.That(block.GetFloat("_Intensity"), Is.EqualTo(intensity));
        Assert.That(Get<Light>(sign, "_warmSpill").enabled, Is.EqualTo(lit));
        Assert.That(renderer.enabled, Is.True);
    }

    private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);

    private static void Call(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Private).Invoke(target, args);
}
