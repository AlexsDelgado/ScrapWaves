using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class DestroyerSuctionVfx : MonoBehaviour
{
    [SerializeField] private bool _includeDust = true;
    [SerializeField, Min(.1f)] private float _flowSpeed = 1f;
    [SerializeField, Min(.01f)] private float _streakWidth = .038f;
    [SerializeField, Range(0f, 1f)] private float _airOpacity = .65f;
    [SerializeField, Range(0f, 1f)] private float _dustOpacity = .65f;

    private const float FadeOut = .18f;
    private const int Segments = 5;
    private static readonly Color AirColor = new(.78f, .84f, .85f);
    private static readonly Color DustColor = new(.62f, .50f, .36f);
    private static readonly Vector3[] Starts =
    {
        new(-1.78f, -.38f, 2.36f), new(1.84f, -.20f, 1.82f),
        new(-1.18f, .70f, 1.78f), new(1.02f, .62f, 2.62f),
        new(-1.64f, -.75f, .22f), new(1.60f, -.62f, .35f),
        new(-.66f, .26f, 3.08f), new(.74f, .14f, 2.92f)
    };
    private static readonly float[] Phases = { .08f, .48f, .76f, .28f, .94f, .34f, .62f, .14f };
    private readonly Vector3[] _dustStarts = new Vector3[8];
    private readonly List<Vector3> _vertices = new(384);
    private readonly List<Color> _colors = new(384);
    private readonly List<int> _indices = new(576);
    private MeshRenderer _renderer;
    private Mesh _mesh;
    private Transform _camera;
    private float _age;
    private float _stoppedAt;
    private bool _emitting;
    private bool _active;

    public bool IsEmitting => _emitting;

    public void StartFlow()
    {
        if (!isActiveAndEnabled) return;
        EnsureMesh();
        _age = 0f;
        _stoppedAt = 0f;
        _emitting = true;
        _active = true;
        _camera = Camera.main != null ? Camera.main.transform : null;
        CacheDustStarts();
    }

    public void StopFlow()
    {
        if (!_emitting) return;
        _stoppedAt = _age;
        _emitting = false;
    }

    public void Clear()
    {
        _emitting = false;
        _active = false;
        if (_renderer != null) _renderer.enabled = false;
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
    }

    private void LateUpdate() => TickFlow(Time.deltaTime);

    private void TickFlow(float delta)
    {
        if (!_active) return;
        _age += delta;
        float fade = Mathf.Clamp01(_age / .20f);
        if (!_emitting)
        {
            fade *= 1f - Mathf.Clamp01((_age - _stoppedAt) / FadeOut);
            if (fade <= 0f)
            {
                Clear();
                return;
            }
        }

        _vertices.Clear();
        _colors.Clear();
        _indices.Clear();
        Vector3 camera = _camera != null
            ? transform.InverseTransformPoint(_camera.position) : new Vector3(0f, 1f, 6f);
        for (int i = 0; i < Starts.Length; i++)
        {
            AddFlow(i, Starts[i], dust: false, camera, fade);
            if (_includeDust) AddFlow(i, _dustStarts[i], dust: true, camera, fade);
        }

        _mesh.Clear(keepVertexLayout: true);
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_indices, 0, calculateBounds: false);
        _mesh.bounds = new Bounds(new Vector3(0f, -.45f, 1.4f), new Vector3(4.4f, 4f, 4f));
        _renderer.enabled = _indices.Count > 0;
    }

    private void AddFlow(int lane, Vector3 start, bool dust, Vector3 camera, float fade)
    {
        float speed = _flowSpeed * (.70f + lane % 4 * .10f) * (dust ? 1.12f : 1f);
        float phase = Phases[lane] + (dust ? .19f : 0f);
        float loopAge = _emitting ? _age : _stoppedAt;
        float head = Mathf.Repeat(loopAge * speed + phase, 1f);
        if (!_emitting) head += (_age - _stoppedAt) * speed;
        if (head > 1f) return;

        float tail = Mathf.Max(0f, head - (dust ? .073f : .21f));
        if (head - tail < .005f) return;
        float opacity = (dust ? _dustOpacity : _airOpacity) * fade *
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(head / .12f)) *
            (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.73f, 1f, head)));
        if (opacity < .002f) return;

        float side = Mathf.Sign(start.x);
        Vector3 end = new(side * .25f, lane % 3 == 0 ? .28f : .09f, -.13f);
        Vector3 inSweep = start * .86f + new Vector3(side * .36f, dust ? -.18f : .16f, -.29f);
        if (dust) inSweep.y = start.y;
        Vector3 throat = new(side * .67f, dust ? -.58f : end.y + .12f, .53f);
        Color color = dust ? DustColor : AirColor;
        Vector3 previous = Curve(start, inSweep, throat, end, tail);
        for (int segment = 0; segment < Segments; segment++)
        {
            float a = (float)segment / Segments;
            float b = (float)(segment + 1) / Segments;
            Vector3 next = Curve(start, inSweep, throat, end, Mathf.Lerp(tail, head, b));
            Vector3 across = Vector3.Cross(next - previous, camera - (previous + next) * .5f).normalized;
            if (across.sqrMagnitude < .01f) across = Vector3.up;
            float width = _streakWidth * (dust ? .76f : 1f);
            Vector3 w0 = across * (width * Mathf.Sin(Mathf.PI * a) * .5f);
            Vector3 w1 = across * (width * Mathf.Sin(Mathf.PI * b) * .5f);
            Color from = color;
            Color to = color;
            from.a = opacity * Mathf.Sin(Mathf.PI * a);
            to.a = opacity * Mathf.Sin(Mathf.PI * b);
            AppendQuad(previous - w0, previous + w0, next - w1, next + w1, from, to);
            previous = next;
        }
    }

    private static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float progress)
    {
        float t = Mathf.Pow(progress, 1.75f);
        float u = 1f - t;
        return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
    }

    private void AppendQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color from, Color to)
    {
        int first = _vertices.Count;
        _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
        _colors.Add(from); _colors.Add(from); _colors.Add(to); _colors.Add(to);
        _indices.Add(first); _indices.Add(first + 1); _indices.Add(first + 2);
        _indices.Add(first + 2); _indices.Add(first + 1); _indices.Add(first + 3);
    }

    private void CacheDustStarts()
    {
        int mask = LayerMask.GetMask("Terrain", "Default");
        float scale = Mathf.Abs(transform.lossyScale.y);
        for (int i = 0; i < _dustStarts.Length; i++)
        {
            Vector3 start = new(Starts[i].x * .90f, -1.29f, .28f + Starts[i].z * .74f);
            Vector3 origin = transform.TransformPoint(start) + Vector3.up * (.40f * scale);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit floor, .80f * scale, mask, QueryTriggerInteraction.Ignore)
                && floor.normal.y > .60f)
                start.y = transform.InverseTransformPoint(floor.point + Vector3.up * .045f).y;
            _dustStarts[i] = start;
        }
    }

    private void EnsureMesh()
    {
        if (_mesh != null) return;
        _renderer = GetComponent<MeshRenderer>();
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.enabled = false;
        _mesh = new Mesh { name = "Destroyer suction flow" };
        _mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = _mesh;
    }
}
