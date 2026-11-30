#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Explicit, repeatable editor authoring; never builds gameplay visuals at runtime.</summary>
public static class UpperLevelOverheatAuthoring
{
    public const string ScenePath = "Assets/Scenes/GameplayScene.unity";
    public const string VfxPath = "Assets/GameFeel/Prefabs/PlayerUpperLevelOverheatVfx.prefab";

    [MenuItem("ScrapWaves/Level/Author Upper Level Overheat")]
    public static void Run()
    {
        RequireCleanScenes();
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.IsValid() || !scene.isLoaded) scene = EditorSceneManager.OpenScene(ScenePath);
        PlayerMovement player = Components<PlayerMovement>(scene).Single(p => p.gameObject.activeInHierarchy);
        OverheatManager overheat = Components<OverheatManager>(scene).Single();
        UpperLevelVolume[] existing = Components<UpperLevelVolume>(scene);
        if (existing.Length > 1) throw new InvalidOperationException("GameplayScene must have exactly one upper volume.");
        UpperLevelVolume volume;
        if (existing.Length == 0)
        {
            GameObject root = new("UpperLevelVolume");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.layer = LayerMask.NameToLayer("Ignore Raycast");
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.isTrigger = true;
            // Terrain peaks at 154.54; the first upper slab is at 155.12. All upper tiers share this region.
            // The XZ margin covers slab edges; the ceiling includes the upper launch arcs and ordinary jumps.
            Vector3 min = new(-240f, 154.9f, -240f), max = new(250f, 360f, 245f);
            box.center = (min + max) * .5f;
            box.size = max - min;
            volume = root.AddComponent<UpperLevelVolume>();
            ConfigureBaseSurfaces(scene, volume, min.y);
        }
        else volume = existing[0]; // Keep designer-adjusted bounds and base references on subsequent runs.

        PlayerPlatformState state = player.GetComponent<PlayerPlatformState>();
        if (state == null) state = player.gameObject.AddComponent<PlayerPlatformState>();
        SetReference(state, "_upperLevelVolume", volume);
        PlayerUpperLevelOverheat hazard = player.GetComponent<PlayerUpperLevelOverheat>();
        bool newHazard = hazard == null;
        if (newHazard) hazard = player.gameObject.AddComponent<PlayerUpperLevelOverheat>();
        SetReference(hazard, "_platformState", state);
        SetReference(hazard, "_upperLevelVolume", volume);
        SetReference(hazard, "_overheatManager", overheat);
        SetReference(hazard, "_health", player.GetComponent<PlayerHealth>());
        Transform effects = player.transform.Find("UpperLevelOverheatVfx");
        if (effects == null)
        {
            effects = ((GameObject)PrefabUtility.InstantiatePrefab(CreateMissingVfx(), player.transform)).transform;
            effects.name = "UpperLevelOverheatVfx";
            CapsuleCollider capsule = player.GetComponent<CapsuleCollider>();
            effects.localPosition = capsule != null
                ? capsule.center - Vector3.up * capsule.height * .5f : Vector3.zero;
            PrefabUtility.RecordPrefabInstancePropertyModifications(effects);
        }
        var serialized = new SerializedObject(hazard);
        serialized.FindProperty("_fireBurst").objectReferenceValue = effects.Find("Fire")?.GetComponent<ParticleSystem>();
        if (newHazard)
        {
            serialized.FindProperty("_graceSeconds").floatValue = 2f;
            serialized.FindProperty("_tickInterval").floatValue = 2f;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.RecordPrefabInstancePropertyModifications(hazard);
        Physics.SyncTransforms();
        ValidateScene(scene);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save GameplayScene.");
        AssetDatabase.SaveAssets();
        Debug.Log("UPPER_OVERHEAT_AUTHORED: one editable box, positive base support, player hazard and one-shot fire prefab.");
    }

    private static void ConfigureBaseSurfaces(Scene scene, UpperLevelVolume volume, float upperBottom)
    {
        var roots = new HashSet<Transform>();
        Physics.SyncTransforms();
        foreach (Terrain terrain in Components<Terrain>(scene).Where(t => t.gameObject.activeInHierarchy))
        {
            roots.Add(terrain.transform);
            Transform map = terrain.transform.parent;
            if (map == null) continue;
            foreach (Collider support in map.GetComponentsInChildren<Collider>(true))
                if (support.enabled && support.gameObject.activeInHierarchy && !support.isTrigger &&
                    EntireCollisionSubtreeBelow(support.transform, upperBottom)) roots.Add(support.transform);
        }
        foreach (MapLaunchPad vent in Components<MapLaunchPad>(scene).Where(v => v.gameObject.activeInHierarchy))
            foreach (Transform child in vent.GetComponentsInChildren<Transform>(true))
                if (child.name == "WalkableMound" && EntireCollisionSubtreeBelow(child, upperBottom)) roots.Add(child);
        var serialized = new SerializedObject(volume);
        SerializedProperty array = serialized.FindProperty("_baseSurfaceRoots");
        array.arraySize = roots.Count;
        int index = 0;
        foreach (Transform root in roots.OrderBy(t => t.GetInstanceID())) array.GetArrayElementAtIndex(index++).objectReferenceValue = root;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log("UPPER_BASE_SUPPORTS: " + string.Join(", ", roots.Select(t => t.name)));
    }

    private static bool EntireCollisionSubtreeBelow(Transform root, float height)
    {
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        return colliders.Length > 0 && colliders.All(c => c.enabled && c.gameObject.activeInHierarchy && c.bounds.max.y < height);
    }

    [MenuItem("ScrapWaves/Level/Validate Upper Level Overheat")]
    public static void Validate()
    {
        RequireCleanScenes();
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.IsValid() || !scene.isLoaded) scene = EditorSceneManager.OpenScene(ScenePath);
        Physics.SyncTransforms();
        ValidateScene(scene);
    }

    public static void ValidateScene(Scene scene)
    {
        UpperLevelVolume volume = Components<UpperLevelVolume>(scene).Single();
        BoxCollider box = volume.GetComponent<BoxCollider>();
        if (!volume.isActiveAndEnabled || !box.enabled || !box.isTrigger) throw new InvalidOperationException("Upper volume must be an enabled trigger.");
        float highestTerrain = float.NegativeInfinity;
        foreach (Terrain terrain in Components<Terrain>(scene).Where(t => t.gameObject.activeInHierarchy))
        {
            TerrainData data = terrain.terrainData;
            int n = data.heightmapResolution;
            float[,] heights = data.GetHeights(0, 0, n, n);
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    Vector3 surface = terrain.transform.TransformPoint(new Vector3(x * data.size.x / (n - 1), heights[z, x] * data.size.y, z * data.size.z / (n - 1)));
                    highestTerrain = Mathf.Max(highestTerrain, surface.y);
                    if (volume.Contains(surface))
                        throw new InvalidOperationException("Upper volume includes base Terrain. Adjust its bounds before saving.");
                }
            if (!volume.IsBaseSupport(terrain.GetComponent<TerrainCollider>())) throw new InvalidOperationException("Terrain is missing from explicit base supports.");
        }
        SerializedProperty baseRoots = new SerializedObject(volume).FindProperty("_baseSurfaceRoots");
        for (int i = 0; i < baseRoots.arraySize; i++)
        {
            Transform root = baseRoots.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
            if (root == null || (root.GetComponent<Terrain>() == null && !EntireCollisionSubtreeBelow(root, box.bounds.min.y)))
                throw new InvalidOperationException("Base support root is missing or includes elevated geometry: " + root);
        }
        PlayerMovement player = Components<PlayerMovement>(scene).Single(p => p.gameObject.activeInHierarchy);
        float halfHeight = player.GetComponent<Collider>().bounds.extents.y;
        foreach (MapLaunchPad vent in Components<MapLaunchPad>(scene).Where(v => v.gameObject.activeInHierarchy))
        {
            var settings = new SerializedObject(vent);
            Transform landing = (Transform)settings.FindProperty("_landing").objectReferenceValue;
            Collider support = landing != null ? landing.GetComponent<Collider>() : null;
            if (support == null || !volume.Contains(new Vector3(support.bounds.center.x, support.bounds.max.y + .05f, support.bounds.center.z)))
                throw new InvalidOperationException("Upper volume misses the landing of " + vent.name);
            if (volume.Contains(vent.transform.position))
            {
                Vector3 start = vent.transform.position + Vector3.up * halfHeight;
                Vector3 target = new(support.bounds.center.x, support.bounds.max.y + halfHeight + .05f, support.bounds.center.z);
                if (!MapLaunchPad.TryComputeLaunchVelocity(start, target, settings.FindProperty("_apexClearance").floatValue, out Vector3 velocity, out float duration))
                    throw new InvalidOperationException("Invalid upper launch arc: " + vent.name);
                for (int sample = 0; sample <= 32; sample++)
                {
                    float t = duration * sample / 32f;
                    if (!volume.Contains(start + velocity * t + .5f * Physics.gravity * t * t - Vector3.up * halfHeight))
                        throw new InvalidOperationException("Upper volume misses the launch arc of " + vent.name);
                }
            }
        }
        PlayerUpperLevelOverheat hazard = player.GetComponent<PlayerUpperLevelOverheat>();
        if (hazard == null || player.GetComponent<PlayerPlatformState>() == null) throw new InvalidOperationException("Missing player upper-level components.");
        var fields = new SerializedObject(hazard);
        foreach (string field in new[] { "_platformState", "_overheatManager", "_health", "_upperLevelVolume" })
            if (fields.FindProperty(field).objectReferenceValue == null) throw new InvalidOperationException("Missing hazard reference: " + field);
        var fire = fields.FindProperty("_fireBurst").objectReferenceValue as ParticleSystem;
        if (fire == null || fire.main.playOnAwake || fire.main.loop || fire.emission.burstCount != 1 ||
            fire.emission.rateOverTime.constant > 0f)
            throw new InvalidOperationException("Hazard fire must be authored as a single one-shot burst.");
        float lowestUpperTop = Components<Terrain>(scene).Where(t => t.transform.parent != null)
            .SelectMany(t => t.transform.parent.GetComponentsInChildren<Collider>())
            .Where(c => c.enabled && !c.isTrigger && c.bounds.max.y > highestTerrain && c.bounds.size.y < 30f &&
                volume.Contains(new Vector3(c.bounds.center.x, c.bounds.max.y, c.bounds.center.z)))
            .Select(c => c.bounds.max.y).DefaultIfEmpty(float.NaN).Min();
        Debug.Log($"UPPER_OVERHEAT_VALID: box {box.bounds.min.ToString("F3")} to {box.bounds.max.ToString("F3")}; highest Terrain={highestTerrain:F5}; lowest elevated map collider top={lowestUpperTop:F5}; Terrain clearance={box.bounds.min.y - highestTerrain:F5}. All Terrain samples outside; active vent landings and upper arcs inside.");
    }

    private static GameObject CreateMissingVfx()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VfxPath);
        if (prefab != null) return prefab;
        Material flame = LoadOrCreateFireMaterial();
        GameObject root = new("PlayerUpperLevelOverheatVfx");
        try
        {
            CreateFire(root.transform, flame);
            return PrefabUtility.SaveAsPrefabAsset(root, VfxPath);
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static void CreateFire(Transform parent, Material material)
    {
        GameObject child = new("Fire", typeof(ParticleSystem));
        child.transform.SetParent(parent, false);
        child.transform.localRotation = Quaternion.LookRotation(Vector3.up);
        ParticleSystem particles = child.GetComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.loop = true; main.playOnAwake = false; main.useUnscaledTime = false;
        main.startColor = Color.white;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Cone;
        ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
        // These existing materials use the mesh VFX shader; spherical particles avoid opaque billboard squares.
        renderer.sharedMaterial = material; renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        renderer.alignment = ParticleSystemRenderSpace.Local;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        ApplyBurstTuning(particles);
    }

    [MenuItem("ScrapWaves/Level/Retune Upper Overheat Fire Burst")]
    public static void RetuneCompactVfx()
    {
        RequireCleanScenes();
        GameObject root = PrefabUtility.LoadPrefabContents(VfxPath);
        try
        {
            Transform smoke = root.transform.Find("Smoke");
            if (smoke != null) Object.DestroyImmediate(smoke.gameObject);
            var fire = root.transform.Find("Fire")?.GetComponent<ParticleSystem>();
            if (fire == null) throw new InvalidOperationException("Missing authored hazard fire.");
            ApplyBurstTuning(fire);
            fire.GetComponent<ParticleSystemRenderer>().sharedMaterial = LoadOrCreateFireMaterial();
            if (PrefabUtility.SaveAsPrefabAsset(root, VfxPath) == null)
                throw new InvalidOperationException("Could not save upper Overheat VFX.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static void RetuneAndCaptureVfx()
    {
        RetuneCompactVfx();
        CaptureVfx();
    }

    private static Material LoadOrCreateFireMaterial()
    {
        const string path = "Assets/GameFeel/Materials/GF_UpperOverheatFlame.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/GameFeel/Shaders/OverheatFlameTongue.shader");
        if (shader == null) throw new InvalidOperationException("Missing upper Overheat flame shader.");
        material = new Material(shader) { name = "GF_UpperOverheatFlame" };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static void ApplyBurstTuning(ParticleSystem fire)
    {
        fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        fire.transform.localPosition = Vector3.up * .36f;
        fire.useAutoRandomSeed = false;
        fire.randomSeed = 1981u;
        var main = fire.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = .72f;
        main.maxParticles = 24;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.49f, .69f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.20f, 2.15f);
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(.64f, .92f);
        main.startSizeY = new ParticleSystem.MinMaxCurve(.98f, 1.50f);
        main.startSizeZ = 1f;
        main.startRotation = new ParticleSystem.MinMaxCurve(-.24f, .24f);
        var renderer = fire.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
        });
        var emission = fire.emission;
        emission.enabled = true;
        emission.rateOverTime = emission.rateOverDistance = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)13) });
        var shape = fire.shape;
        shape.radius = .57f;
        shape.angle = 20f;
        var fade = fire.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(.88f, 0f), new GradientAlphaKey(1f, .11f),
                new GradientAlphaKey(.78f, .57f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var size = fire.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, .70f), new Keyframe(.25f, 1.1f), new Keyframe(.65f, .83f), new Keyframe(1f, .24f)));
    }

    /// <summary>Renders the saved player's actual authored effects without changing or saving the scene.</summary>
    public static void CaptureVfx()
    {
        RequireCleanScenes();
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("VFX capture requires Unity graphics; omit -nographics.");
        string output = Environment.GetEnvironmentVariable("SCRAPWAVES_UPPER_VFX_CAPTURE");
        if (string.IsNullOrWhiteSpace(output)) output = Path.Combine("Temp", "UpperLevelOverheat", "upper-overheat-vfx.png");
        Scene previous = SceneManager.GetActiveScene();
        Scene source = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !source.IsValid() || !source.isLoaded;
        if (opened) source = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        Scene preview = EditorSceneManager.NewPreviewScene();
        RenderTexture target = null;
        Texture2D pixels = null;
        RenderTexture previousTarget = RenderTexture.active;
        try
        {
            PlayerMovement player = Components<PlayerMovement>(source).Single(p => p.gameObject.activeInHierarchy);
            GameObject actor = Object.Instantiate(player.gameObject);
            SceneManager.MoveGameObjectToScene(actor, preview);
            actor.name = "Authored player VFX capture";
            foreach (MonoBehaviour behaviour in actor.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            foreach (Canvas canvas in actor.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
            if (actor.TryGetComponent(out Rigidbody body)) body.isKinematic = true;
            actor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Animator animator = actor.GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                AnimationClip idle = animator.runtimeAnimatorController != null
                    ? animator.runtimeAnimatorController.animationClips.FirstOrDefault(c => c.name.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0) : null;
                animator.enabled = false;
                if (idle != null) idle.SampleAnimation(animator.gameObject, 0f);
            }
            Transform effect = actor.transform.Find("UpperLevelOverheatVfx");
            if (effect == null) throw new InvalidOperationException("Saved scene player has no authored overheat effect.");
            foreach (ParticleSystem particles in actor.GetComponentsInChildren<ParticleSystem>(true)) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var fire = effect.Find("Fire")?.GetComponent<ParticleSystem>();
            if (fire == null || effect.GetComponentsInChildren<ParticleSystem>(true).Length != 1)
                throw new InvalidOperationException("Preview requires the authored fire-only effect.");
            GameObject lamp = new("Capture key light", typeof(Light));
            SceneManager.MoveGameObjectToScene(lamp, preview);
            lamp.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
            Light light = lamp.GetComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.5f;
            GameObject cameraObject = new("Capture camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, preview);
            Camera camera = cameraObject.GetComponent<Camera>(); camera.enabled = false; camera.scene = preview;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.045f, .055f, .07f);
            camera.fieldOfView = 40f; camera.nearClipPlane = .05f; camera.farClipPlane = 40f;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            Physics.SyncTransforms();
            Bounds bounds = actor.GetComponent<Collider>().bounds;
            Vector3 focus = bounds.center + Vector3.up * .1f;
            camera.transform.position = focus + new Vector3(.45f, .22f, 1f).normalized * Mathf.Max(4.5f, bounds.size.y * 2.5f);
            camera.transform.LookAt(focus);
            target = new RenderTexture(960, 640, 24, RenderTextureFormat.ARGB32); target.Create();
            camera.targetTexture = target;
            pixels = new Texture2D(960, 640, TextureFormat.RGB24, false);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            RenderFrame(.085f, output);
            string frames = Environment.GetEnvironmentVariable("SCRAPWAVES_UPPER_VFX_FRAMES");
            if (!string.IsNullOrEmpty(frames))
            {
                Directory.CreateDirectory(frames);
                const int fps = 24;
                for (int frame = 0; frame < 114; frame++)
                {
                    float t = (float)frame / fps;
                    // Second view uses the saved gameplay lens and the authored shoulder pose.
                    if (frame == 76)
                    {
                        Camera gameplayCamera = Components<ThirdPersonCamera>(source).Single().GetComponent<Camera>();
                        var cameraSettings = new SerializedObject(gameplayCamera.GetComponent<ThirdPersonCamera>());
                        camera.fieldOfView = gameplayCamera.fieldOfView;
                        Quaternion orbit = Quaternion.Euler(12f, 0f, 0f);
                        Vector3 anchor = actor.transform.position + Vector3.up * cameraSettings.FindProperty("_pivotHeight").floatValue
                            + orbit * new Vector3(cameraSettings.FindProperty("_shoulderOffset").floatValue,
                                cameraSettings.FindProperty("_cameraHeightOffset").floatValue, 0f);
                        camera.transform.SetPositionAndRotation(
                            anchor + orbit * Vector3.back * cameraSettings.FindProperty("_cameraDistance").floatValue, orbit);
                    }
                    RenderFrame(t < 1.2f ? -1f : t < 4f ? t - 1.2f : t - 4f,
                        Path.Combine(frames, $"frame-{frame:D3}.png"));
                }
            }
            Debug.Log("UPPER_OVERHEAT_VFX_CAPTURE: " + output);

            void RenderFrame(float burstAge, string path)
            {
                fire.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (burstAge >= 0f && burstAge < .72f)
                    fire.Simulate(Mathf.Max(.001f, burstAge), false, true, false);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 960, 640), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                RenderTexture.active = previousTarget;
            }
        }
        finally
        {
            RenderTexture.active = previousTarget;
            if (pixels != null) Object.DestroyImmediate(pixels);
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            EditorSceneManager.ClosePreviewScene(preview);
            if (opened) EditorSceneManager.CloseScene(source, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    private static T[] Components<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
    private static void SetReference(Object target, string field, Object value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }
    private static void RequireCleanScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Author outside Play Mode.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene edits detected; no scene or asset was changed.");
    }
}
#endif
