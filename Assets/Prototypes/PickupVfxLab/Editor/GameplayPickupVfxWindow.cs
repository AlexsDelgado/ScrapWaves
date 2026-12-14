using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal sealed class GameplayPickupVfxWindow : EditorWindow
{
    [MenuItem("ScrapWaves/Prototypes/Pickup VFX/Gameplay Tester")]
    private static void Open() => GetWindow<GameplayPickupVfxWindow>("Pickup VFX Tester");

    private void OnGUI()
    {
        GameplayPickupVfxTool.Draw();
        if (Application.isPlaying && GameplayPickupVfxTool.PreviewObject != null &&
            GUILayout.Button("Select tester in Hierarchy"))
            Selection.activeGameObject = GameplayPickupVfxTool.PreviewObject;
    }

    private void OnInspectorUpdate() => Repaint();
}

[CustomEditor(typeof(GameplayPickupVfxPreview))]
internal sealed class GameplayPickupVfxInspector : Editor
{
    public override void OnInspectorGUI() => GameplayPickupVfxTool.Draw();
}

[InitializeOnLoad]
internal static class GameplayPickupVfxTool
{
    private const string ScenePath = "Assets/Scenes/GameplayScene.unity";
    private const string TitlePath = "Assets/Scenes/TitleScreen.unity";
    private const string Key = "ScrapWaves.GameplayPickupVfx.";
    private static readonly string[] Styles =
    {
        "Original", "Fresnel", "Cel shade", "Glow", "Aura",
        "Fresnel + Glow", "Fresnel + Aura (game default)", "Cel + Fresnel + Aura"
    };

    private static GameObject _previewObject;
    private static double _nextScan;
    private static bool _restoreDefault;
    internal static GameObject PreviewObject => _previewObject;

    static GameplayPickupVfxTool()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode) _nextScan = 0;
        };
    }

    internal static void Draw()
    {
        EditorGUILayout.HelpBox("Compare looks in Play Mode. Builds always use Fresnel + Aura.", MessageType.Info);
        int materials = ReadStyle("Materials");
        int powerups = ReadStyle("Powerups");
        int nextMaterials = EditorGUILayout.Popup("Crafting materials", materials, Styles);
        int nextPowerups = EditorGUILayout.Popup("Power-ups", powerups, Styles);
        if (GUILayout.Button("Reset to game default"))
            nextMaterials = nextPowerups = GroundPickupReadability.ProductionStyle;
        if (materials != nextMaterials || powerups != nextPowerups) SetStyles(nextMaterials, nextPowerups);
        if (!Application.isPlaying) EditorGUILayout.LabelField("Press Play in TitleScreen or GameplayScene.");
    }

    private static int ReadStyle(string kind) =>
        SessionState.GetInt(Key + "Live." + kind, GroundPickupReadability.ProductionStyle);

    internal static void SetStyles(int materials, int powerups)
    {
        SessionState.SetInt(Key + "Live.Materials", Mathf.Clamp(materials, 0, Styles.Length - 1));
        SessionState.SetInt(Key + "Live.Powerups", Mathf.Clamp(powerups, 0, Styles.Length - 1));
        _restoreDefault = true;
        _nextScan = 0;
    }

    private static void Tick()
    {
        if (!Application.isPlaying || !EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath && scene.path != TitlePath) return;
        if (_previewObject == null || _previewObject.scene != scene)
        {
            if (_previewObject != null) Object.DestroyImmediate(_previewObject);
            _previewObject = new GameObject("[Editor] Pickup VFX Tester");
            _previewObject.tag = "EditorOnly";
            SceneManager.MoveGameObjectToScene(_previewObject, scene);
            _previewObject.AddComponent<GameplayPickupVfxPreview>();
            _nextScan = 0;
        }
        if (scene.path != ScenePath || EditorApplication.timeSinceStartup < _nextScan) return;

        _nextScan = EditorApplication.timeSinceStartup + .2;
        int materials = ReadStyle("Materials"), powerups = ReadStyle("Powerups");
        if (_restoreDefault || materials != GroundPickupReadability.ProductionStyle)
            foreach (var drop in Object.FindObjectsByType<MaterialDrop>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (drop.gameObject.scene == scene) drop.PreviewReadabilityStyle(materials);
        if (_restoreDefault || powerups != GroundPickupReadability.ProductionStyle)
            foreach (var pickup in Object.FindObjectsByType<WorldPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (pickup.gameObject.scene == scene) pickup.PreviewReadabilityStyle(powerups);
        _restoreDefault = false;
    }
}
