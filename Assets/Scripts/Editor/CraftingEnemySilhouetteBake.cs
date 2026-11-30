using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Bakes flat alpha masks from the actual enemy art, without running enemy scripts.</summary>
public static class CraftingEnemySilhouetteBake
{
    private const string Folder = "Assets/Resources/CraftingEnemySilhouettes";
    private static readonly string[] Prefabs = { "EnemyPro", "Chaser", "Drone", "Slime_Elite", "Chaser_Elite", "Drone_Elite" };

    [MenuItem("ScrapWaves/UI/Bake Crafting Enemy Silhouettes")]
    public static void Bake()
    {
        Directory.CreateDirectory(Folder);
        foreach (string name in Prefabs)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{name}.prefab");
            if (prefab == null) throw new InvalidOperationException("Missing silhouette source " + name);
            File.WriteAllBytes($"{Folder}/{prefab.name}.png", Capture(prefab));
        }
        AssetDatabase.Refresh();
        foreach (string name in Prefabs)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath($"{Folder}/{name}.png");
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
    }

    private static byte[] Capture(GameObject prefab)
    {
        const int size = 192;
        var scene = EditorSceneManager.NewPreviewScene();
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var white = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        var pixels = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var previous = RenderTexture.active;
        try
        {
            white.SetColor("_BaseColor", Color.white);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var visual = instance.transform.Find("EmergenceVisual") ?? instance.transform;
            var all = instance.GetComponentsInChildren<Renderer>(true);
            var meshes = visual.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();
            if (meshes.Length == 0) throw new InvalidOperationException("No visible enemy model: " + prefab.name);
            foreach (var renderer in all) renderer.enabled = Array.IndexOf(meshes, renderer) >= 0;
            Bounds bounds = meshes[0].bounds;
            foreach (var renderer in meshes)
            {
                bounds.Encapsulate(renderer.bounds);
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => white).ToArray();
                if (renderer is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
            }
            var go = new GameObject("Silhouette Camera");
            SceneManager.MoveGameObjectToScene(go, scene);
            var cam = go.AddComponent<Camera>();
            cam.scene = scene;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.orthographic = true;
            cam.orthographicSize = bounds.extents.magnitude * 1.03f;
            cam.nearClipPlane = .01f;
            cam.farClipPlane = Mathf.Max(10, bounds.extents.magnitude * 10);
            cam.transform.position = bounds.center + new Vector3(.95f, .42f, 1.25f).normalized * bounds.extents.magnitude * 4;
            cam.transform.LookAt(bounds.center);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            return EncodeMask(pixels.GetPixels32(), size, prefab.name);
        }
        finally
        {
            RenderTexture.active = previous;
            Object.DestroyImmediate(pixels);
            Object.DestroyImmediate(white);
            rt.Release();
            Object.DestroyImmediate(rt);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static byte[] EncodeMask(Color32[] source, int stride, string name)
    {
        int minX = stride, minY = stride, maxX = -1, maxY = -1, filled = 0;
        for (int y = 0; y < stride; y++)
            for (int x = 0; x < stride; x++)
            {
                if (source[y * stride + x].r < 12) continue;
                minX = Mathf.Min(minX, x); minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, x); maxY = Mathf.Max(maxY, y);
                filled++;
            }
        if (filled < 150 || filled > stride * stride * .8f)
            throw new InvalidOperationException($"Invalid silhouette for {name}: {filled} filled pixels.");
        int width = maxX - minX + 1, height = maxY - minY + 1;
        int side = Mathf.Max(width, height) + 8;
        var output = new Color32[side * side];
        int offsetX = (side - width) / 2, offsetY = (side - height) / 2;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                output[(y + offsetY) * side + x + offsetX] =
                    new Color32(255, 255, 255, source[(minY + y) * stride + minX + x].r);
        var texture = new Texture2D(side, side, TextureFormat.RGBA32, false);
        try
        {
            texture.SetPixels32(output);
            texture.Apply();
            return texture.EncodeToPNG();
        }
        finally { Object.DestroyImmediate(texture); }
    }
}

