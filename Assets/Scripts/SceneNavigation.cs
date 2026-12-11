using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum SceneDestination
{
    Title,
    Play,
    WeaponSandbox,
    EnemiesTesting,
    Retry
}

public static class SceneNavigation
{
    public const string TitleSceneName = "TitleScreen";
    public const string PlaySceneName = "GameplayScene";
    public const string WeaponSandboxSceneName = "WeaponTestingSandbox";
    public const string EnemiesTestingSceneName = "enemiesTesting";

    private static AsyncOperation s_pendingLoad;
    private static int s_pendingBuildIndex = -1;
    private static bool s_holdsLoadingPause;
    public static bool IsLoading => s_pendingLoad != null && !s_pendingLoad.isDone;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetLoadingState()
    {
        SceneManager.sceneLoaded -= FinishLoad;
        s_pendingLoad = null;
        s_pendingBuildIndex = -1;
        s_holdsLoadingPause = false;
    }

    public static string GetSceneName(SceneDestination destination)
    {
        return destination switch
        {
            SceneDestination.Title => TitleSceneName,
            SceneDestination.Play => PlaySceneName,
            SceneDestination.WeaponSandbox => WeaponSandboxSceneName,
            SceneDestination.EnemiesTesting => EnemiesTestingSceneName,
            SceneDestination.Retry => SceneManager.GetActiveScene().name,
            _ => throw new ArgumentOutOfRangeException(nameof(destination), destination, "Unknown scene destination.")
        };
    }

    public static void PrepareForSceneChange()
    {
        Time.timeScale = 1f;
    }

    public static bool Load(SceneDestination destination) => BeginLoad(destination, fromTransition: false);

    internal static bool LoadFromTransition(SceneDestination destination) => BeginLoad(destination, fromTransition: true);

    private static bool BeginLoad(SceneDestination destination, bool fromTransition)
    {
        if (IsLoading || (!fromTransition && ScrapSceneTransition.Instance != null &&
                          ScrapSceneTransition.Instance.HoldsNavigation))
            return false;

        Scene source = SceneManager.GetActiveScene();
        bool retry = destination == SceneDestination.Retry;
        string sceneName = GetSceneName(destination);
        string scenePath = GetScenePath(destination);
        int buildIndex = retry ? source.buildIndex : SceneUtility.GetBuildIndexByScenePath(scenePath);
        if (buildIndex < 0)
        {
            DemoLeaderboardSession.CancelPendingLaunch();
            Debug.LogError($"SceneNavigation cannot load '{sceneName}' at path '{scenePath}' for destination '{destination}' because it is not enabled in Build Settings.");
            return false;
        }

        bool replayTutorial = retry && TutorialDirector.IsActive;
        if (retry)
        {
            DemoLeaderboardSession.PrepareRetry();
            EntranceCinematic.PrepareRetry();
            if (replayTutorial) TutorialDirector.RequestReplay();
        }
        else
        {
            EntranceCinematicLaunchSettings.PrepareSceneLoad(destination);
            DemoLeaderboardSession.PrepareSceneLoad(destination, source.name);
        }

        try
        {
            s_pendingLoad = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
        }
        catch
        {
            CancelLaunch(retry, replayTutorial);
            throw;
        }

        if (s_pendingLoad == null)
        {
            CancelLaunch(retry, replayTutorial);
            return false;
        }

        s_pendingBuildIndex = buildIndex;
        SceneManager.sceneLoaded += FinishLoad;
        GameplayPause.SetHeld(ref s_holdsLoadingPause, true);
        Time.timeScale = 0f;
        return true;
    }

    public static bool LoadTitle()
    {
        return Load(SceneDestination.Title);
    }

    public static bool LoadPlay() => Load(SceneDestination.Play);

    public static bool LoadWeaponSandbox()
    {
        return Load(SceneDestination.WeaponSandbox);
    }

    public static bool LoadEnemiesTesting()
    {
        return Load(SceneDestination.EnemiesTesting);
    }

    private static void FinishLoad(Scene scene, LoadSceneMode mode)
    {
        if (scene.buildIndex != s_pendingBuildIndex)
            return;

        SceneManager.sceneLoaded -= FinishLoad;
        s_pendingBuildIndex = -1;
        GameplayPause.SetHeld(ref s_holdsLoadingPause, false);
        if (!GameplayPause.IsUiPaused)
            PrepareForSceneChange();
    }

    private static void CancelLaunch(bool retry, bool replayTutorial)
    {
        DemoLeaderboardSession.CancelPendingLaunch();
        if (retry) EntranceCinematic.PrepareNewRun();
        if (replayTutorial) TutorialDirector.CancelReplayRequest();
    }

    public static void QuitApplication()
    {
        DemoLeaderboardSession.ResetForMenu();
        PrepareForSceneChange();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static string GetScenePath(SceneDestination destination)
    {
        return destination switch
        {
            SceneDestination.Title => "Assets/Scenes/TitleScreen.unity",
            SceneDestination.Play => "Assets/Scenes/GameplayScene.unity",
            SceneDestination.WeaponSandbox => "Assets/Scenes/Testing/WeaponTestingSandbox.unity",
            SceneDestination.EnemiesTesting => "Assets/Scenes/Testing/enemiesTesting.unity",
            SceneDestination.Retry => SceneManager.GetActiveScene().path,
            _ => throw new ArgumentOutOfRangeException(nameof(destination), destination, "Unknown scene destination.")
        };
    }
}
