using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public sealed class GraphicsSettingsTests
{
    [Test]
    public void GraphicsPreferencesRoundTripAndLegacyDefaultsAreSafe()
    {
        var legacy = JsonUtility.FromJson<UserSettingsData>("{\"SfxVolume\":0.4}");
        Assert.That(legacy.LowGraphics, Is.False);
        Assert.That(legacy.DisplayPreset, Is.EqualTo(UserDisplayPreset.Default));

        legacy.LowGraphics = true;
        legacy.DisplayPreset = UserDisplayPreset.Window720p;
        var restored = JsonUtility.FromJson<UserSettingsData>(JsonUtility.ToJson(legacy));

        Assert.That(restored.Clone().LowGraphics, Is.True);
        Assert.That(restored.DisplayPreset, Is.EqualTo(UserDisplayPreset.Window720p));
        Assert.That(restored.SfxVolume, Is.EqualTo(0.4f));
        restored.DisplayPreset = (UserDisplayPreset)99;
        Assert.That(restored.Sanitize(), Is.True);
        Assert.That(restored.DisplayPreset, Is.EqualTo(UserDisplayPreset.Default));
    }

    [Test]
    public void LowPresetReducesGpuPressureWithoutRemovingDepthOrOpaqueTextures()
    {
        var standard = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        var low = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Low_RPAsset.asset");
        Assert.That(standard, Is.Not.Null);
        Assert.That(low, Is.Not.Null);

        var standardData = new SerializedObject(standard);
        var lowData = new SerializedObject(low);
        Assert.That(standardData.FindProperty("m_RenderScale").floatValue, Is.EqualTo(1f));
        Assert.That(lowData.FindProperty("m_RenderScale").floatValue, Is.EqualTo(0.8f));
        Assert.That(lowData.FindProperty("m_ShadowDistance").floatValue,
            Is.LessThan(standardData.FindProperty("m_ShadowDistance").floatValue));
        Assert.That(lowData.FindProperty("m_AdditionalLightShadowsSupported").boolValue, Is.False);
        Assert.That(lowData.FindProperty("m_RequireDepthTexture").boolValue, Is.True);
        Assert.That(lowData.FindProperty("m_RequireOpaqueTexture").boolValue, Is.True);

        var renderer = lowData.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue;
        Assert.That(renderer, Is.Not.Null);
        Assert.That(new SerializedObject(renderer).FindProperty("m_RendererFeatures").arraySize, Is.Zero);
    }

    [Test]
    public void TitleScreenExposesAuthoredGraphicsTab()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScreen.unity");
        try
        {
            SettingsScreenUI view = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                view = root.GetComponentInChildren<SettingsScreenUI>(true);
                if (view != null)
                    break;
            }

            Assert.That(view, Is.Not.Null);
            Assert.That(view.HasRequiredReferences, Is.True);
            view.SetCategory(UserSettingsCategory.Graphics);
            Assert.That(view.CurrentCategory, Is.EqualTo(UserSettingsCategory.Graphics));

            var data = new SerializedObject(view);
            Assert.That(((GameObject)data.FindProperty("_graphicsPanel").objectReferenceValue).activeSelf, Is.True);
            Assert.That(((GameObject)data.FindProperty("_audioPanel").objectReferenceValue).activeSelf, Is.False);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
