using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;

public sealed class WindowsReleaseSceneGuardTests
{
    [Test]
    public void ProjectBuildSettingsEnableOnlyProductionScenes()
    {
        Assert.DoesNotThrow(() => WindowsReleaseSceneGuard.GetConfiguredReleaseScenes());
    }

    [Test]
    public void WindowsReleaseRejectsMissingOutOfOrderAndExtraScenes()
    {
        const string title = WindowsReleaseSceneGuard.TitleScenePath;
        const string game = WindowsReleaseSceneGuard.GameplayScenePath;
        const string qa = "Assets/Scenes/Testing/enemiesTesting.unity";
        Assert.DoesNotThrow(() => Validate(new[] { title, game }));
        Assert.Throws<BuildFailedException>(() => Validate(new[] { title }));
        Assert.Throws<BuildFailedException>(() => Validate(new[] { game, title }));
        Assert.Throws<BuildFailedException>(() => Validate(new[] { title, game, qa }));
        Assert.Throws<BuildFailedException>(() => Validate(new[] { title, game, "Assets/_Recovery/0.unity" }));
    }

    [Test]
    public void DedicatedQaBuildsRemainAvailable()
    {
        const string sfx = WindowsReleaseSceneGuard.SfxScenePath;
        Assert.DoesNotThrow(() => Validate(new[] { sfx }, "Builds/SfxTest/SfxTest.exe"));
        Assert.Throws<BuildFailedException>(() => Validate(new[] { sfx }));
        Assert.DoesNotThrow(() => Validate(new[] { "Assets/Scenes/Testing/test_balance.unity" }, flags: BuildOptions.Development));
    }

    [Test]
    public void ProductionSceneHasNoActiveLegacyPoolRoots()
    {
        var scene = EditorSceneManager.OpenPreviewScene(WindowsReleaseSceneGuard.GameplayScenePath);
        try
        {
            var legacyRoots = scene.GetRootGameObjects().Where(root => root.GetComponent<XPPool>() != null ||
                root.GetComponent<SwarmEnemyPool>() != null);
            Assert.That(legacyRoots.All(root => !root.activeSelf), Is.True);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void Validate(string[] scenes, string output = "DumpsterFire.exe", BuildOptions flags = BuildOptions.None) =>
        WindowsReleaseSceneGuard.ValidatePlayerBuild(new BuildPlayerOptions
        {
            target = BuildTarget.StandaloneWindows64,
            scenes = scenes,
            locationPathName = output,
            options = flags
        });
}
