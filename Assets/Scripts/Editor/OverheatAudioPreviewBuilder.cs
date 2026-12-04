using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class OverheatAudioPreviewBuilder : IProcessSceneWithReport
{
    private const string GameplayPath = "Assets/Scenes/GameplayScene.unity";
    private const string ClipPath = "Assets/Audio/overheat_100_manual_wazel.ogg";
    private static bool _buildingPreview;

    public int callbackOrder => 0;

    [MenuItem("ScrapWaves/Build/Overheat Audio Preview")]
    public static void Build()
    {
        _buildingPreview = true;
        try
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { GameplayPath },
                locationPathName = "Builds/OverheatAudioTest/DumpsterFire-OverheatAudioTest.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Overheat audio preview build: {report.summary.result}");
        }
        finally
        {
            _buildingPreview = false;
        }
    }

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (!_buildingPreview || report == null || scene.path != GameplayPath)
            return;

        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath);
        var roots = scene.GetRootGameObjects();
        var audio = roots.SelectMany(root => root.GetComponentsInChildren<AudioManager>()).Single();
        var heat = roots.SelectMany(root => root.GetComponentsInChildren<HeatManager>()).Single();
        var tutorial = roots.SelectMany(root => root.GetComponentsInChildren<TutorialDirector>(true)).Single();
        if (clip == null)
            throw new BuildFailedException($"Missing audio preview clip at {ClipPath}");

        var audioSettings = new SerializedObject(audio);
        audioSettings.FindProperty("_overheatStartOverride").objectReferenceValue = clip;
        audioSettings.ApplyModifiedPropertiesWithoutUndo();

        var tutorialSettings = new SerializedObject(tutorial);
        tutorialSettings.FindProperty("_skipTutorialForAudioPreview").boolValue = true;
        tutorialSettings.ApplyModifiedPropertiesWithoutUndo();

        var preview = heat.gameObject.AddComponent<OverheatAudioPreview>();
        var previewSettings = new SerializedObject(preview);
        previewSettings.FindProperty("_heat").objectReferenceValue = heat;
        previewSettings.ApplyModifiedPropertiesWithoutUndo();
    }
}
