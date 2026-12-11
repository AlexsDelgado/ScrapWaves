using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Crea y mantiene <c>GameplayScene</c> como nivel 1 de producción (copia de SampleScene + pools).
/// </summary>
public static class GameplaySceneBuilder
{
    public const string ScenePath = WindowsReleaseSceneGuard.GameplayScenePath;
    private const string SourceScenePath = "Assets/Scenes/SampleScene.unity";
    private const string EnemyBulletPrefabPath = "Assets/Prefabs/EnemyBullet.prefab";

    [MenuItem("Tools/Scenes/Create Gameplay Scene (Level 1)")]
    public static void CreateGameplayScene()
    {
        EnsureSceneAssetExists();
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        WarnAboutLegacyExitDoors(scene);
        EnsureGameplayPools();
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.TryGetComponent<XPPool>(out _) || root.TryGetComponent<SwarmEnemyPool>(out _))
                root.SetActive(false);
        ApplyBuildSettings();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"GameplayScene lista en {ScenePath}. Escena de juego (nivel 1) configurada en Build Settings y SceneNavigation.");
    }

    public static void EnsureSceneAssetExists()
    {
        if (System.IO.File.Exists(ScenePath))
            return;

        if (!AssetDatabase.CopyAsset(SourceScenePath, ScenePath))
            Debug.LogError($"No se pudo copiar {SourceScenePath} → {ScenePath}.");
    }

    private static void WarnAboutLegacyExitDoors(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (ExitDoor door in root.GetComponentsInChildren<ExitDoor>(true))
                if (door.GetComponent<ExitDoorTraversal>() == null)
                    Debug.LogWarning("GameplaySceneBuilder: this scene contains a legacy exit without ExitDoorTraversal; "
                        + "it cannot complete an escape. Migrate that door to the current compactor while preserving its scene bindings "
                        + "and approach direction. SampleScene still contains the old placeholder; this builder does not migrate doors automatically.", door);
    }

    private static void EnsureGameplayPools()
    {
        GameObject root = GameObject.Find("GameplayPools");
        if (root == null)
            root = new GameObject("GameplayPools");

        EnemyPoolRegistry registry = GetOrAdd<EnemyPoolRegistry>(root);
        WireRegistryRoulette(registry);

        EnemyProjectilePool projectilePool = GetOrAdd<EnemyProjectilePool>(root);
        GameObject bulletPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBulletPrefabPath);
        if (bulletPrefab != null)
        {
            SerializedObject projectileSo = new SerializedObject(projectilePool);
            projectileSo.FindProperty("_projectilePrefab").objectReferenceValue = bulletPrefab;
            projectileSo.ApplyModifiedPropertiesWithoutUndo();
        }

        GetOrAdd<EnemyTimedAreaPool>(root);
        GetOrAdd<ExplosionRadiusVfxPool>(root);
    }

    private static void WireRegistryRoulette(EnemyPoolRegistry registry)
    {
        OrbitalSpawner spawner = Object.FindAnyObjectByType<OrbitalSpawner>();
        if (spawner == null)
            return;

        SerializedObject spawnerSo = new SerializedObject(spawner);
        Object config = spawnerSo.FindProperty("_config").objectReferenceValue;

        SerializedObject registrySo = new SerializedObject(registry);
        registrySo.FindProperty("_rouletteConfig").objectReferenceValue = config;
        registrySo.FindProperty("_useEnemyPool").boolValue = true;
        registrySo.ApplyModifiedPropertiesWithoutUndo();
    }

    private static T GetOrAdd<T>(GameObject root) where T : Component
    {
        T existing = root.GetComponent<T>();
        if (existing != null)
            return existing;

        return root.AddComponent<T>();
    }

    public static void ApplyBuildSettings()
    {
        var previous = EditorBuildSettings.scenes;
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>
        {
            new(WindowsReleaseSceneGuard.TitleScenePath, true),
            new(ScenePath, true)
        };
        foreach (EditorBuildSettingsScene entry in previous)
            if (entry.path != WindowsReleaseSceneGuard.TitleScenePath && entry.path != ScenePath)
                scenes.Add(new EditorBuildSettingsScene(entry.path, false));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
