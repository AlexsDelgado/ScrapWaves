#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

/// <summary>Adds the scene-owned flamethrower view without rebuilding existing reticles.</summary>
public static class FlamethrowerReticleAuthoring
{
    [MenuItem("ScrapWaves/UI/Author Flamethrower Reticle In Current Scene")]
    public static void AuthorCurrentScene() => Author(SceneManager.GetActiveScene());

    public static void AuthorPlayerScenes()
    {
        foreach (string path in new[]
        {
            "Assets/Scenes/GameplayScene.unity",
            "Assets/Scenes/SampleScene.unity",
            "Assets/Scenes/Testing/WeaponTestingSandbox.unity",
            "Assets/Scenes/Testing/WeaponTestingSandbox_GameFeel.unity",
            "Assets/Scenes/Testing/enemiesTesting.unity",
            "Assets/Scenes/Testing/test_balance.unity"
        })
        {
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty)
                    throw new InvalidOperationException("Save or close the dirty scene first: " + path);
                if (Author(scene) && !EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save reticle in " + path);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static bool Author(Scene scene)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Author reticles outside Play Mode.");
        bool changed = false;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var hud in root.GetComponentsInChildren<ReticleHud>(true))
        {
            if (!hud.HasAuthoredUi || !hud.AuthorFlamethrowerUi()) continue;
            PrefabUtility.RecordPrefabInstancePropertyModifications(hud);
            changed = true;
        }
        if (changed) EditorSceneManager.MarkSceneDirty(scene);
        return changed;
    }
}
#endif
