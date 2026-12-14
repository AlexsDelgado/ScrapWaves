using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Ground-projected rift. Rendering and damage use the same sampled edges.</summary>
[DisallowMultipleComponent]
public sealed class EndlessRiftVisual : MonoBehaviour
{
    public const string MaterialResource = "EndlessRiftSurface";
    private const int Across = 24;
    private const int Along = 120;
    private const float SurfaceLift = 0.16f;
    private const float Tip = .91f;
    private const float FeetTolerance = 1.25f;

    private static readonly int RiftBasisId = Shader.PropertyToID("_RiftBasis");

    private Mesh _mesh;
    private Vector2 _size;
    private Quaternion _inverseYaw;
    private Vector2[] _edges;
    private float[] _groundHeights;

    public static EndlessRiftVisual Create(
        Transform origin, int terrainMask, Vector2 size, float yaw)
    {
        var surface = new GameObject("Endless rift surface");
        surface.transform.SetParent(origin, false);
        var visual = surface.AddComponent<EndlessRiftVisual>();
        visual.Build(terrainMask, size, yaw);
        return visual;
    }

    private void Build(int terrainMask, Vector2 size, float yaw)
    {
        _size = Vector2.Max(size, Vector2.one);
        _edges = new Vector2[Along + 1];
        var vertices = new Vector3[(Across + 1) * (Along + 1)];
        _groundHeights = new float[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var openingEdges = new Vector2[vertices.Length];
        var triangles = new int[Across * Along * 6];
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        _inverseYaw = Quaternion.Inverse(rotation);
        for (int z = 0; z <= Along; z++)
        {
            float v = (float)z / Along;
            _edges[z] = SampleEdges(v * 2f - 1f);
            for (int x = 0; x <= Across; x++)
            {
                float u = (float)x / Across;
                int index = z * (Across + 1) + x;
                Vector3 offset = rotation * new Vector3((u - .5f) * _size.x, 0f, (v - .5f) * _size.y);
                Vector3 world = transform.position + offset;
                if (terrainMask != 0 && Physics.Raycast(world + Vector3.up * 24f, Vector3.down,
                    out RaycastHit hit, 48f, terrainMask, QueryTriggerInteraction.Ignore))
                    world.y = hit.point.y;
                _groundHeights[index] = world.y - transform.position.y;
                world.y += SurfaceLift;
                vertices[index] = transform.InverseTransformPoint(world);
                uv[index] = new Vector2(u, v);
                openingEdges[index] = _edges[z];

                if (x == Across || z == Along) continue;
                int tri = (z * Across + x) * 6;
                int next = index + Across + 1;
                triangles[tri] = index;
                triangles[tri + 1] = next;
                triangles[tri + 2] = index + 1;
                triangles[tri + 3] = index + 1;
                triangles[tri + 4] = next;
                triangles[tri + 5] = next + 1;
            }
        }

        _mesh = new Mesh { name = "Endless rift ground projection" };
        _mesh.vertices = vertices;
        _mesh.uv = uv;
        _mesh.uv2 = openingEdges;
        _mesh.triangles = triangles;
        _mesh.RecalculateBounds();
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        var material = Resources.Load<Material>(MaterialResource);
        if (material == null)
        {
            Debug.LogWarning("Endless rift surface material is missing.", this);
            return;
        }
        var renderer = gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var properties = new MaterialPropertyBlock();
        Vector3 across = rotation * Vector3.right;
        Vector3 along = rotation * Vector3.forward;
        properties.SetVector(RiftBasisId, new Vector4(across.x, across.z, along.x, along.z));
        renderer.SetPropertyBlock(properties);
    }

    public bool ContainsFeet(Vector3 feet)
    {
        Vector3 p = _inverseYaw * (feet - transform.position);
        float x = 2f * p.x / _size.x;
        float z = 2f * p.z / _size.y;
        if (Mathf.Abs(z) >= Tip || Mathf.Abs(x) >= 1f) return false;

        float row = (z * .5f + .5f) * Along;
        int iz = Mathf.Min((int)row, Along - 1);
        float v = row - iz;
        Vector2 edges = Vector2.Lerp(_edges[iz], _edges[iz + 1], v);
        if (x < edges.x || x > edges.y) return false;

        // Interpolate the same ground triangle rendered at this point, excluding upper platforms.
        float col = (x * .5f + .5f) * Across;
        int ix = Mathf.Min((int)col, Across - 1);
        float u = col - ix;
        int i = iz * (Across + 1) + ix;
        int next = i + Across + 1;
        float ground = u + v <= 1f
            ? _groundHeights[i] * (1f - u - v) + _groundHeights[i + 1] * u + _groundHeights[next] * v
            : _groundHeights[next + 1] * (u + v - 1f) + _groundHeights[i + 1] * (1f - v) + _groundHeights[next] * (1f - u);
        return Mathf.Abs(p.y - ground) < FeetTolerance;
    }

    private static Vector2 SampleEdges(float along)
    {
        float mid = .14f * Mathf.Sin(along * 7.3f) + .052f * Mathf.Sin(along * 20f)
            + (Mathf.PerlinNoise(along * 18f + 22f, 7.1f) - .5f) * .18f;
        float taper = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(along) / .89f, 1.5f)), .62f);
        float halfWidth = taper * (.67f + .11f * Mathf.Sin(along * 13f) + .068f * Mathf.Sin(along * 39f));
        float left = Mathf.Max(0f, halfWidth + (Mathf.PerlinNoise(along * 57f + 61f, 4.6f) - .5f) * .15f * taper);
        float right = Mathf.Max(0f, halfWidth + (Mathf.PerlinNoise(along * 57f + 61f, 8.4f) - .5f) * .15f * taper);
        return new Vector2(mid - left, mid + right);
    }

    private void OnDestroy()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
    }
}
