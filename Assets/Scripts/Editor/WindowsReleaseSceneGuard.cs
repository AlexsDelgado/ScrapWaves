using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;

public sealed class WindowsReleaseSceneGuard : BuildPlayerProcessor
{
    public const string TitleScenePath = "Assets/Scenes/TitleScreen.unity";
    public const string GameplayScenePath = "Assets/Scenes/GameplayScene.unity";
    public const string SfxScenePath = "Assets/Scenes/Testing/SfxTest.unity";

    public override int callbackOrder => 0;

    public override void PrepareForBuild(BuildPlayerContext context) => ValidatePlayerBuild(context.BuildPlayerOptions);

    public static string[] GetConfiguredReleaseScenes()
    {
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        ValidateReleaseScenes(scenes);
        return scenes;
    }

    public static void ValidatePlayerBuild(BuildPlayerOptions options)
    {
        if (options.target != BuildTarget.StandaloneWindows && options.target != BuildTarget.StandaloneWindows64)
            return;
        if ((options.options & BuildOptions.Development) != 0)
            return;

        if (options.scenes?.Length == 1 && options.scenes[0] == SfxScenePath &&
            string.Equals(Path.GetFileName(options.locationPathName), "SfxTest.exe", StringComparison.OrdinalIgnoreCase))
            return;

        ValidateReleaseScenes(options.scenes);
    }

    public static void ValidateReleaseScenes(string[] scenes)
    {
        if (scenes?.Length == 2 && scenes[0] == TitleScenePath && scenes[1] == GameplayScenePath)
            return;
        throw new BuildFailedException("The Windows release must contain only TitleScreen and GameplayScene, in that order. " +
            "Use a separate development build for QA scenes.");
    }
}
