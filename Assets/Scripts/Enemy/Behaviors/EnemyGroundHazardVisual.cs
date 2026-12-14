using UnityEngine;

/// <summary>Fits the authored ground-hazard surface to nearby terrain without moving its trigger.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider), typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class EnemyGroundHazardVisual : MonoBehaviour
{
    private const int Tiles = 8;
    private const float Lift = .055f;
    private Mesh _mesh;
    private Vector3[] _vertices;
    private Vector2[] _uv;

    public void ProjectToGround()
    {
        if (_mesh == null) CreateMesh();
        BoxCollider trigger = GetComponent<BoxCollider>();
        Vector3 center = trigger.center;
        int terrain = LayerMask.GetMask("Terrain");
        Vector3 groundOrigin = transform.TransformPoint(center);
        // If a hazard is on a platform, don't snap its visuals to terrain many meters below.
        for (int n = 0; n < _vertices.Length; n++)
        {
            Vector2 uv = _uv[n];
            Vector3 local = center + new Vector3((uv.x - .5f) * trigger.size.x, 0f, (uv.y - .5f) * trigger.size.z);
            Vector3 world = transform.TransformPoint(local);
            if (terrain != 0 && Physics.Raycast(world + Vector3.up * .85f, Vector3.down,
                out RaycastHit hit, 1.55f, terrain, QueryTriggerInteraction.Ignore))
                world.y = hit.point.y;
            else
                world.y = groundOrigin.y;
            _vertices[n] = transform.InverseTransformPoint(world + Vector3.up * Lift);
        }
        _mesh.vertices = _vertices;
        _mesh.RecalculateBounds();
    }

    private void CreateMesh()
    {
        const int row = Tiles + 1;
        _vertices = new Vector3[row * row];
        _uv = new Vector2[_vertices.Length];
        var indices = new int[Tiles * Tiles * 6];
        for (int z = 0; z <= Tiles; z++)
        for (int x = 0; x <= Tiles; x++)
        {
            int i = z * row + x;
            _uv[i] = new Vector2(x / (float)Tiles, z / (float)Tiles);
            if (x >= Tiles || z >= Tiles) continue;
            int t = (z * Tiles + x) * 6;
            indices[t] = i; indices[t + 1] = i + row; indices[t + 2] = i + 1;
            indices[t + 3] = i + 1; indices[t + 4] = i + row; indices[t + 5] = i + row + 1;
        }
        _mesh = new Mesh { name = "Enemy ground hazard surface" };
        _mesh.MarkDynamic();
        _mesh.vertices = _vertices;
        _mesh.uv = _uv;
        _mesh.triangles = indices;
        GetComponent<MeshFilter>().sharedMesh = _mesh;
    }

    private void OnDestroy()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
    }
}
