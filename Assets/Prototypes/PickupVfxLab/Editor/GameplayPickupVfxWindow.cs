using System.Collections.Generic;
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
    private const string Lab = "Assets/Prototypes/PickupVfxLab/Shaders/";
    private const string ScenePath = "Assets/Scenes/GameplayScene.unity";
    private const string TitlePath = "Assets/Scenes/TitleScreen.unity";
    private const string Key = "ScrapWaves.GameplayPickupVfx.";
    private const float ScanInterval = 0.2f;
    private static readonly string[] Styles =
    {
        "Baseline (original)", "Fresnel", "Cel shade", "Glow", "Aura",
        "Fresnel + Glow", "Fresnel + Aura", "Cel + Fresnel + Aura"
    };

    private sealed class Preview
    {
        public int Style;
        public Color Accent;
        public GameObject Aura;
        public readonly Dictionary<Renderer, Material[]> Originals = new();
    }

    private static readonly Dictionary<Component, Preview> Active = new();
    private static readonly HashSet<Component> Seen = new();
    private static readonly List<Component> Stale = new();
    private static readonly Dictionary<(Material, int, Color), Material> Surfaces = new();
    private static readonly Dictionary<(bool, Color), Material> Auras = new();
    private static Shader _surfaceShader, _auraShader;
    private static Mesh _quad;
    private static GameObject _previewObject;
    private static double _nextScan;
    internal static GameObject PreviewObject => _previewObject;

    static GameplayPickupVfxTool()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingPlayMode) Clear();
            if (state == PlayModeStateChange.EnteredPlayMode) _nextScan = 0;
        };
        AssemblyReloadEvents.beforeAssemblyReload += Clear;
    }

    internal static void Draw()
    {
        EditorGUILayout.HelpBox("Editor Play Mode only. Choose separate styles for crafting drops and temporary power-ups. Baseline leaves the original look untouched.", MessageType.Info);
        int materials = SessionState.GetInt(Key + "Materials", 0);
        int powerups = SessionState.GetInt(Key + "Powerups", 0);
        int nextMaterials = EditorGUILayout.Popup("Crafting materials", materials, Styles);
        int nextPowerups = EditorGUILayout.Popup("Power-ups", powerups, Styles);
        if (GUILayout.Button("Reset both to Baseline")) nextMaterials = nextPowerups = 0;
        if (materials != nextMaterials || powerups != nextPowerups)
        {
            SetStyles(nextMaterials, nextPowerups);
        }
        if (!Application.isPlaying)
            EditorGUILayout.LabelField("Press Play in TitleScreen or GameplayScene.");
        else if (SceneManager.GetActiveScene().path == ScenePath)
            EditorGUILayout.LabelField("Styled live drops: " + Active.Count);
        else
            EditorGUILayout.LabelField("Styles apply when GameplayScene loads.");
    }

    internal static void SetStyles(int materials, int powerups)
    {
        SessionState.SetInt(Key + "Materials", Mathf.Clamp(materials, 0, Styles.Length - 1));
        SessionState.SetInt(Key + "Powerups", Mathf.Clamp(powerups, 0, Styles.Length - 1));
        _nextScan = 0;
    }

    private static void Tick()
    {
        if (!Application.isPlaying || !EditorApplication.isPlayingOrWillChangePlaymode) return;
        // Do not modify editing data, even with domain reload disabled.
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath && scene.path != TitlePath)
        {
            if (_previewObject != null || Active.Count > 0) Clear();
            return;
        }

        if (_previewObject == null)
        {
            _previewObject = new GameObject("[Editor] Pickup VFX Tester");
            _previewObject.tag = "EditorOnly";
            SceneManager.MoveGameObjectToScene(_previewObject, scene);
            _previewObject.AddComponent<GameplayPickupVfxPreview>();
            _nextScan = 0;
        }
        if (scene.path != ScenePath || EditorApplication.timeSinceStartup < _nextScan) return;

        _nextScan = EditorApplication.timeSinceStartup + ScanInterval;
        int materials = SessionState.GetInt(Key + "Materials", 0);
        int powerups = SessionState.GetInt(Key + "Powerups", 0);
        if (materials == 0 && powerups == 0 && Active.Count == 0) return;
        Seen.Clear();

        if (materials != 0)
            foreach (var drop in Object.FindObjectsByType<MaterialDrop>(FindObjectsSortMode.None))
                if (drop.gameObject.scene == scene && drop.isActiveAndEnabled && drop.transform.Find("Visuals") is Transform visual)
                    UpdatePickup(drop, visual, materials, new Color(.24f, .7f, 1f), false);

        if (powerups != 0)
            foreach (var pickup in Object.FindObjectsByType<TemporaryPowerupPickup>(FindObjectsSortMode.None))
                if (pickup.gameObject.scene == scene && pickup.isActiveAndEnabled)
                    UpdatePickup(pickup, pickup.transform, powerups, PowerupAccent(pickup.Type), true);

        Stale.Clear();
        foreach (var pair in Active)
            if (!Seen.Contains(pair.Key)) Stale.Add(pair.Key);
        foreach (var key in Stale)
        {
            Restore(Active[key]);
            Active.Remove(key);
        }
        Stale.Clear();
        Seen.Clear();
    }

    private static void UpdatePickup(Component pickup, Transform visual, int style, Color accent, bool powerup)
    {
        if (Active.TryGetValue(pickup, out var preview))
        {
            if (preview.Style != style || preview.Accent != accent)
            {
                Restore(preview);
                Active.Remove(pickup);
                preview = null;
            }
        }

        // MaterialDrop pools can switch between cached visual children on the same root.
        // Keep active mesh renderers only; don't recolor particles, trails or the hidden orb.
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(false);
        Bounds bounds = default;
        bool any = false;
        foreach (var renderer in renderers)
        {
            if (!renderer.enabled || (renderer is not MeshRenderer && renderer is not SkinnedMeshRenderer)) continue;
            if (any) bounds.Encapsulate(renderer.bounds);
            else { bounds = renderer.bounds; any = true; }
        }
        if (!any) return;
        Seen.Add(pickup);
        if (preview == null)
        {
            preview = new Preview { Style = style, Accent = accent };
            Active.Add(pickup, preview);
        }

        if (style != 4)
        {
            foreach (var renderer in renderers)
            {
                if (!renderer.enabled || (renderer is not MeshRenderer && renderer is not SkinnedMeshRenderer) ||
                    preview.Originals.ContainsKey(renderer)) continue;
                var original = renderer.sharedMaterials;
                var replacement = new Material[original.Length];
                for (int i = 0; i < original.Length; i++)
                    replacement[i] = original[i] == null ? null : Surface(original[i], style, accent);
                preview.Originals.Add(renderer, original);
                renderer.sharedMaterials = replacement;
            }
        }
        if (style == 4 || style == 6 || style == 7)
        {
            if (preview.Aura == null) preview.Aura = CreateAura(powerup, accent);
            if (preview.Aura != null)
            {
                Vector3 origin = new(pickup.transform.position.x, pickup.transform.position.y + .3f, pickup.transform.position.z);
                int mask = LayerMask.GetMask("Terrain", "Default");
                bool hitFloor = Physics.Raycast(origin, Vector3.down, out var hit,
                    1.8f, mask, QueryTriggerInteraction.Ignore);
                preview.Aura.SetActive(hitFloor);
                if (hitFloor)
                {
                    float size = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.z) * 2f, .75f, 2.5f);
                    preview.Aura.transform.SetPositionAndRotation(hit.point + hit.normal * .018f,
                        Quaternion.FromToRotation(Vector3.back, hit.normal));
                    preview.Aura.transform.localScale = Vector3.one * size;
                }
            }
        }
    }

    private static Color PowerupAccent(TemporaryPowerupType type) => type switch
    {
        TemporaryPowerupType.ExtraDamage => new Color(1f, .32f, .12f),
        TemporaryPowerupType.ExtraSpeed => new Color(.3f, .7f, 1f),
        TemporaryPowerupType.ExtraScavenging => new Color(.45f, 1f, .2f),
        TemporaryPowerupType.Invulnerability => new Color(.8f, .6f, 1f),
        TemporaryPowerupType.FullHeal => new Color(.18f, 1f, .52f),
        TemporaryPowerupType.Nuke => new Color(1f, .42f, .12f),
        _ => Color.white
    };

    private static Material Surface(Material source, int style, Color accent)
    {
        var key = (source, style, accent);
        if (Surfaces.TryGetValue(key, out var mat)) return mat;
        _surfaceShader ??= AssetDatabase.LoadAssetAtPath<Shader>(Lab + "PickupReadability.shader");
        if (_surfaceShader == null) return source;

        mat = new Material(_surfaceShader) { hideFlags = HideFlags.HideAndDontSave, name = source.name + " (Pickup VFX Preview)" };
        string texture = source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null;
        if (texture != null)
        {
            mat.SetTexture("_BaseMap", source.GetTexture(texture));
            mat.SetTextureScale("_BaseMap", source.GetTextureScale(texture));
            mat.SetTextureOffset("_BaseMap", source.GetTextureOffset(texture));
        }
        if (source.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", source.GetColor("_BaseColor"));
        else if (source.HasProperty("_Color")) mat.SetColor("_BaseColor", source.GetColor("_Color"));

        mat.SetColor("_Accent", accent);
        mat.SetFloat("_Rim", style == 1 || style >= 5 ? 1.5f : 0);
        mat.SetFloat("_Cel", style == 2 || style == 7 ? 1 : 0);
        mat.SetFloat("_Glow", style == 3 || style == 5 ? .9f : 0);
        Surfaces.Add(key, mat);
        return mat;
    }

    private static GameObject CreateAura(bool powerup, Color accent)
    {
        _auraShader ??= AssetDatabase.LoadAssetAtPath<Shader>(Lab + "PickupAura.shader");
        if (_auraShader == null) return null;
        var key = (powerup, accent);
        if (!Auras.TryGetValue(key, out var material))
        {
            material = new Material(_auraShader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetColor("_Color", accent);
            material.SetFloat("_Intensity", powerup ? 1.2f : .55f);
            Auras.Add(key, material);
        }
        if (_quad == null)
        {
            // Build the visual-only quad directly; no collider even on its creation frame.
            _quad = new Mesh { name = "Pickup VFX Preview Quad", hideFlags = HideFlags.HideAndDontSave };
            _quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f), new Vector3(.5f, -.5f) };
            _quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            _quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _quad.RecalculateBounds();
        }
        var aura = new GameObject("Pickup aura (preview)", typeof(MeshFilter), typeof(MeshRenderer));
        aura.transform.SetParent(_previewObject.transform, false);
        aura.GetComponent<MeshFilter>().sharedMesh = _quad;
        var renderer = aura.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = material;
        return aura;
    }

    private static void Restore(Preview preview)
    {
        foreach (var pair in preview.Originals)
            if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
        if (preview.Aura != null) Object.DestroyImmediate(preview.Aura);
    }

    private static void Clear()
    {
        foreach (var preview in Active.Values) Restore(preview);
        Active.Clear();
        foreach (var material in Surfaces.Values) if (material != null) Object.DestroyImmediate(material);
        foreach (var material in Auras.Values) if (material != null) Object.DestroyImmediate(material);
        Surfaces.Clear();
        Auras.Clear();
        Seen.Clear();
        Stale.Clear();
        if (_quad != null) Object.DestroyImmediate(_quad);
        if (_previewObject != null) Object.DestroyImmediate(_previewObject);
        _quad = null;
        _previewObject = null;
    }
}
