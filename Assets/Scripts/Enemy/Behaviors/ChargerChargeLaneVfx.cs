using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A ground-projected warning. The charger supplies its committed heading and windup progress.</summary>
public sealed class ChargerChargeLaneVfx : MonoBehaviour
{
    private const float SurfaceOffset = 0.025f;
    private const float MaxGroundStep = 0.75f;
    private const float SpawnerSurfaceOffset = 0.06f;
    private const int Columns = 3;
    internal const int MaxSegments = 64;
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int GroundMask = LayerMask.GetMask("Default", "Terrain");
    private static Material s_material;
    private readonly RaycastHit[] _hits = new RaycastHit[16];
    private readonly List<Vector3> _vertices = new((MaxSegments + 1) * Columns);
    private readonly List<Vector2> _uv = new((MaxSegments + 1) * Columns);
    private readonly List<int> _triangles = new(MaxSegments * 12);
    private readonly bool[] _supported = new bool[(MaxSegments + 1) * Columns];
    private Mesh _mesh;
    private MeshRenderer _renderer;
    private MaterialPropertyBlock _properties;
    private Transform _owner;
    private BoxCollider _bodyCollider;
    private Vector3 _lastOrigin, _lastHeading;
    private float _lastDistance, _lastRadius;
    private bool _built;

    internal static ChargerChargeLaneVfx Create(Transform owner)
    {
        var child = new GameObject("Chaser charge lane");
        child.transform.SetParent(owner, false);
        var lane = child.AddComponent<ChargerChargeLaneVfx>();
        lane._owner = owner;
        lane._bodyCollider = owner.GetComponent<BoxCollider>();
        var filter = child.AddComponent<MeshFilter>();
        lane._mesh = new Mesh { name = "Chaser charge lane (runtime)" };
        lane._mesh.MarkDynamic();
        filter.sharedMesh = lane._mesh;
        lane._renderer = child.AddComponent<MeshRenderer>();
        lane._renderer.enabled = false;
        lane._renderer.shadowCastingMode = ShadowCastingMode.Off;
        lane._renderer.receiveShadows = false;
        if (s_material == null)
        {
            var shader = Resources.Load<Shader>("ChaserChargeLane");
            if (shader != null) s_material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        lane._renderer.sharedMaterial = s_material;
        lane._properties = new MaterialPropertyBlock();
        return lane;
    }

    internal void Show(Vector3 origin, Vector3 heading, float distance, float radius, float progress)
    {
        if (s_material == null || heading.sqrMagnitude < 0.0001f || radius <= 0f)
        {
            Hide();
            return;
        }

        bool rebuild = !_built || (origin - _lastOrigin).sqrMagnitude > .0009f || heading != _lastHeading
            || !Mathf.Approximately(distance, _lastDistance) || !Mathf.Approximately(radius, _lastRadius);
        if (rebuild)
        {
            _lastOrigin = origin;
            _lastHeading = heading;
            _lastDistance = distance;
            _lastRadius = radius;
        }
        transform.SetPositionAndRotation(_lastOrigin, Quaternion.identity);
        if (rebuild)
        {
            BuildGroundMesh(origin, heading, distance, radius);
            _built = true;
        }

        _properties.SetFloat(ProgressId, Mathf.Clamp01(progress));
        _renderer.SetPropertyBlock(_properties);
        _renderer.enabled = _triangles.Count > 0;
    }

    internal void Hide()
    {
        _built = false;
        if (_renderer != null) _renderer.enabled = false;
    }

    private void BuildGroundMesh(Vector3 origin, Vector3 heading, float distance, float radius)
    {
        _vertices.Clear();
        _uv.Clear();
        _triangles.Clear();
        float length = distance + 2f * radius;
        int segments = Mathf.Clamp(Mathf.CeilToInt(length / 0.55f), 1, MaxSegments);
        Vector3 side = Vector3.Cross(Vector3.up, heading);
        // Scaled elites are seated on their solid collider, which puts their pivot
        // higher than the old fixed probe could reach. Start near the actual feet
        // without extending the warning onto a separate floor below the enemy.
        float footY = _bodyCollider != null && _bodyCollider.enabled && !_bodyCollider.isTrigger
            ? Mathf.Min(origin.y, _bodyCollider.bounds.min.y)
            : origin.y;
        if (!TryStartGround(origin, heading, side, footY, radius, out Vector3 startGround))
        {
            _mesh.Clear();
            return;
        }
        float centreHeight = startGround.y;
        for (int row = 0; row <= segments; row++)
        {
            float u = (float)row / segments;
            Vector3 centre = origin + heading * (u * length - radius);
            bool centreValid = TryGround(centre, centreHeight, MaxGroundStep, out Vector3 groundedCentre);
            if (centreValid) centreHeight = groundedCentre.y;
            for (int column = 0; column < Columns; column++)
            {
                Vector3 sample = centre + side * ((column - 1) * radius);
                Vector3 ground = groundedCentre;
                bool valid = centreValid && (column == 1 || TryLaneEdge(centre, sample, centreHeight, out ground));
                _supported[_vertices.Count] = valid;
                _vertices.Add(valid ? transform.InverseTransformPoint(ground) : Vector3.zero);
                _uv.Add(new Vector2(column * 0.5f, u));
            }
        }

        for (int row = 0; row < segments; row++)
        for (int column = 0; column < Columns - 1; column++)
        {
            int a = row * Columns + column, b = a + 1, c = a + Columns, d = c + 1;
            if (_supported[a] && _supported[b] && _supported[c]) AddTriangle(a, c, b);
            if (_supported[b] && _supported[c] && _supported[d]) AddTriangle(b, c, d);
        }

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        FitWindupToVisibleLane();
        _mesh.SetUVs(0, _uv);
        _mesh.SetTriangles(_triangles, 0);
    }

    private bool TryStartGround(Vector3 origin, Vector3 heading, Vector3 side, float footY, float radius, out Vector3 ground)
    {
        if (TryGround(origin, footY, MaxGroundStep, out ground))
            return true;

        float probe = Mathf.Min(radius * .5f, .55f);
        return TryGround(origin + side * probe, footY, MaxGroundStep, out ground)
            || TryGround(origin - side * probe, footY, MaxGroundStep, out ground)
            || TryGround(origin + heading * probe, footY, MaxGroundStep, out ground)
            || TryGround(origin - heading * probe, footY, MaxGroundStep, out ground);
    }

    private bool TryLaneEdge(Vector3 centre, Vector3 edge, float height, out Vector3 ground)
    {
        return TryGround(edge, height, MaxGroundStep, out ground)
            || TryGround(Vector3.Lerp(centre, edge, .5f), height, MaxGroundStep, out ground)
            || TryGround(Vector3.Lerp(centre, edge, .25f), height, MaxGroundStep, out ground);
    }

    private void FitWindupToVisibleLane()
    {
        if (_triangles.Count == 0)
            return;

        float last = 0f;
        foreach (int index in _triangles)
            last = Mathf.Max(last, _uv[index].y);
        if (last <= 0f || last >= 1f)
            return;

        for (int i = 0; i < _uv.Count; i++)
            _uv[i] = new Vector2(_uv[i].x, Mathf.Min(1f, _uv[i].y / last));
    }

    private void AddTriangle(int a, int b, int c)
    {
        _triangles.Add(a);
        _triangles.Add(b);
        _triangles.Add(c);
    }

    private bool TryGround(Vector3 sample, float referenceY, float below, out Vector3 point)
    {
        const float above = MaxGroundStep;
        Vector3 ray = new(sample.x, referenceY + above, sample.z);
        int count = Physics.RaycastNonAlloc(ray, Vector3.down, _hits, above + below,
            GroundMask, QueryTriggerInteraction.Ignore);
        RaycastHit[] candidates = count == _hits.Length
            ? Physics.RaycastAll(ray, Vector3.down, above + below, GroundMask, QueryTriggerInteraction.Ignore)
            : _hits;
        if (candidates != _hits) count = candidates.Length;
        float nearest = float.PositiveInfinity;
        point = default;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = candidates[i];
            if (hit.distance >= nearest || !ReticleAimProvider.IsValidMortarGroundHit(hit, _owner)) continue;
            nearest = hit.distance;
            float offset = hit.collider.GetComponentInParent<ZoneSpawner>() != null
                ? SpawnerSurfaceOffset : SurfaceOffset;
            point = hit.point + Vector3.up * offset;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    private void OnDestroy()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
    }
}
