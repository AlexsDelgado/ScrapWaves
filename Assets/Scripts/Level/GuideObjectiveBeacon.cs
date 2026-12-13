using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>One depth-tested, world-space guide landmark per arrow. No lights or colliders.</summary>
internal sealed class GuideObjectiveBeacon
{
    public const float DefaultFullDistance = 12f;
    public const float DefaultHiddenDistance = 3f;
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

    private readonly GameObject _root;
    private readonly Mesh _mesh;
    private readonly Material _material;
    private float _opacity = 1f;

    public GuideObjectiveBeacon(Scene scene, Shader shader, float height, float radius, Color color)
    {
        _root = new GameObject("Guide objective beacon")
        {
            hideFlags = HideFlags.DontSave
        };
        if (scene.IsValid() && scene.isLoaded) SceneManager.MoveGameObjectToScene(_root, scene);
        _root.SetActive(false);

        _mesh = BuildMesh(Mathf.Max(1f, height), Mathf.Max(.05f, radius));
        _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        _material.SetColor("_BeaconColor", color);
        _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
        var renderer = _root.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    public void ShowAt(Vector3 position, Transform viewer, float fullDistance, float hiddenDistance)
    {
        if (_root == null) return;
        float opacity = viewer != null
            ? EvaluateOpacity(Vector3.Distance(viewer.position, position), fullDistance, hiddenDistance)
            : 1f;
        if (opacity != _opacity)
        {
            _opacity = opacity;
            _material.SetFloat(OpacityId, opacity);
        }

        if (opacity <= 0f)
        {
            Hide();
            return;
        }
        _root.transform.position = position + Vector3.up * .13f;
        if (!_root.activeSelf) _root.SetActive(true);
    }

    public static float EvaluateOpacity(float distance, float fullDistance, float hiddenDistance)
    {
        hiddenDistance = Mathf.Max(0f, hiddenDistance);
        fullDistance = Mathf.Max(hiddenDistance + .01f, fullDistance);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hiddenDistance, fullDistance, distance));
    }

    public void Hide()
    {
        if (_root != null && _root.activeSelf) _root.SetActive(false);
    }

    public void Dispose()
    {
        Destroy(_root);
        Destroy(_material);
        Destroy(_mesh);
    }

    private static void Destroy(Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Object.Destroy(value);
        else Object.DestroyImmediate(value);
    }

    private static Mesh BuildMesh(float height, float radius)
    {
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool ring)
        {
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uvs.Add(new Vector2(0, ring ? -1 : 0)); uvs.Add(new Vector2(1, ring ? -1 : 0));
            uvs.Add(new Vector2(1, ring ? -1 : 1)); uvs.Add(new Vector2(0, ring ? -1 : 1));
            indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
        }

        // Four soft crossed panels keep the silhouette readable around the table.
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.PI / 4f;
            Vector3 axis = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
            Vector3 top = Vector3.up * height;
            Quad(-axis, axis, top + axis * .66f, top - axis * .66f, false);
        }

        const int segments = 48;
        for (int i = 0; i < segments; i++)
        {
            float a = i * 2f * Mathf.PI / segments;
            float b = (i + 1) * 2f * Mathf.PI / segments;
            Vector3 left = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Vector3 right = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
            Quad(left * radius * 1.41f, right * radius * 1.41f,
                right * radius * 1.56f, left * radius * 1.56f, true);
        }

        var mesh = new Mesh { name = "Guide beacon prototype", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
