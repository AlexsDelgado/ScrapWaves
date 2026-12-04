#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Creates the shared material and unit-cube mesh for low industrial fog banks.
/// </summary>
public static class BelowLevelFogPrefabBuilder
{
    private const string ShaderPath = "Assets/GameFeel/Shaders/BelowLevelFog.shader";
    private const string MaterialPath = "Assets/GameFeel/Materials/BelowLevelFog.mat";
    private const string PrefabFolder = "Assets/Prefabs/Level";
    private const string PrefabPath = PrefabFolder + "/Volumetric Fog.prefab";

    [MenuItem("ScrapWaves/Level/Create Volumetric Fog Prefab")]
    public static void Create()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (shader == null)
        {
            Debug.LogError($"[BelowLevelFog] Missing shader at {ShaderPath}");
            return;
        }

        if (!Directory.Exists("Assets/GameFeel/Materials"))
            Directory.CreateDirectory("Assets/GameFeel/Materials");
        if (!Directory.Exists(PrefabFolder))
            Directory.CreateDirectory(PrefabFolder);

        Color fogColor = new Color(0.83f, 0.93f, 0.8f, 0.65f);
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "BelowLevelFog" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        material.shader = shader;
        material.SetColor("_BaseColor", fogColor);
        material.SetFloat("_Density", 0.16f);
        material.SetFloat("_EdgeFade", 0.08f);
        material.SetFloat("_NoiseScale", 0.075f);
        material.SetFloat("_NoiseStrength", 1f);
        material.SetFloat("_Scattering", 1.2f);
        material.SetFloat("_Visibility", 1f);
        material.SetVector("_Wind", new Vector4(0.23f, 0f, 0.11f, 0f));
        EditorUtility.SetDirty(material);

        GameObject root = GameObject.CreatePrimitive(PrimitiveType.Cube);
        root.name = "Volumetric Fog";
        Object.DestroyImmediate(root.GetComponent<BoxCollider>());

        Transform t = root.transform;
        t.localScale = new Vector3(38f, 1.8f, 14f);

        MeshRenderer renderer = root.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = true;
        root.AddComponent<GroundFogWake>();

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab != null)
            Selection.activeObject = prefab;

        Debug.Log($"[BelowLevelFog] Prefab listo en {PrefabPath}. Ubicar la base del volumen sobre el suelo.", prefab);
    }
}
#endif
