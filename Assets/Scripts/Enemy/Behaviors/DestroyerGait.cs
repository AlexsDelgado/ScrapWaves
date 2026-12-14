using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(DestroyerBehavior), typeof(CharacterController))]
public sealed class DestroyerGait : MonoBehaviour
{
    [SerializeField] private Transform[] _groupA;
    [SerializeField] private Transform[] _groupB;
    [SerializeField, Min(.1f)] private float _cycleDistance = 2.8f;
    [SerializeField, Min(0f)] private float _swingDegrees = 12f;
    [SerializeField, Min(0f)] private float _lift = .055f;
    [SerializeField] private Transform[] _wheels;
    [SerializeField, Min(.1f)] private float _wheelRadius = 1.3455f;

    private sealed class Limb
    {
        public Transform Transform;
        public Vector3 Rest;
        public Vector3[] Vertices;
    }

    private DestroyerBehavior _boss;
    private CharacterController _controller;
    private Limb[] _legsA;
    private Limb[] _legsB;
    private Limb[] _rollers;
    private int _groundMask;
    private Vector3 _previousPosition;
    private float _phase;
    private float _weight;
    private float _wheelAngle;

    private void Awake()
    {
        _boss = GetComponent<DestroyerBehavior>();
        _controller = GetComponent<CharacterController>();
        _groundMask = LayerMask.GetMask("Terrain", "Default");
        _legsA = Capture(_groupA);
        _legsB = Capture(_groupB);
        _rollers = Capture(_wheels);
    }

    private void OnEnable()
    {
        _previousPosition = transform.position;
        _phase = 0f;
        _weight = 0f;
        _wheelAngle = 0f;
    }

    private void OnDisable()
    {
        Restore(_legsA);
        Restore(_legsB);
        Restore(_rollers);
    }

    private void LateUpdate() => TickGait(Time.deltaTime);

    private void TickGait(float delta)
    {
        Vector3 position = transform.position;
        Vector3 travel = position - _previousPosition;
        _previousPosition = position;
        travel.y = 0f;
        float distance = travel.magnitude;
        bool moving = _boss.CanAnimateWalk && delta > 0f && distance > .02f * delta && distance < _cycleDistance;
        if (moving)
        {
            _phase = Mathf.Repeat(_phase + distance / _cycleDistance, 1f);
            _wheelAngle = Mathf.Repeat(_wheelAngle + Mathf.Rad2Deg * distance / _wheelRadius, 360f);
        }
        _weight = Mathf.MoveTowards(_weight, moving ? 1f : 0f, 10f * delta);

        float soleY = transform.TransformPoint(_controller.center - Vector3.up * (_controller.height * .5f)).y;
        float worldScale = Mathf.Abs(transform.lossyScale.y);
        ApplyPose(_legsA, FootOffset(_phase), soleY, worldScale);
        ApplyPose(_legsB, FootOffset(Mathf.Repeat(_phase + .5f, 1f)), soleY, worldScale);
        ApplyPose(_rollers, new Vector2(_wheelAngle, 0f), soleY, worldScale);
    }

    private Vector2 FootOffset(float t)
    {
        bool stepping = t < .5f;
        float swing = t * 2f;
        float angle = stepping
            ? Mathf.SmoothStep(-_swingDegrees, _swingDegrees, swing)
            : Mathf.Lerp(_swingDegrees, -_swingDegrees, swing - 1f);
        float y = stepping ? Mathf.Sin(Mathf.PI * swing) * _lift : 0f;
        return new Vector2(-angle, y) * _weight;
    }

    private static Limb[] Capture(Transform[] group)
    {
        if (group == null) return System.Array.Empty<Limb>();
        var result = new Limb[group.Length];
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] == null) continue;
            var mesh = group[i].GetComponent<MeshFilter>()?.sharedMesh;
            result[i] = new Limb { Transform = group[i], Rest = group[i].localPosition,
                Vertices = mesh != null && mesh.isReadable ? mesh.vertices : System.Array.Empty<Vector3>() };
        }
        return result;
    }

    private static void Restore(Limb[] limbs)
    {
        if (limbs == null) return;
        foreach (var limb in limbs)
        {
            if (limb?.Transform == null) continue;
            limb.Transform.localPosition = limb.Rest;
            limb.Transform.localRotation = Quaternion.identity;
        }
    }

    private void ApplyPose(Limb[] limbs, Vector2 pose, float soleY, float worldScale)
    {
        foreach (var limb in limbs)
        {
            if (limb?.Transform == null) continue;
            var part = limb.Transform;
            part.localPosition = limb.Rest;
            part.localRotation = Quaternion.AngleAxis(pose.x, Vector3.right);
            if (limb.Vertices.Length == 0) continue;

            Matrix4x4 matrix = part.localToWorldMatrix;
            Vector3 lowest = matrix.MultiplyPoint3x4(limb.Vertices[0]);
            foreach (var vertex in limb.Vertices)
            {
                Vector3 point = matrix.MultiplyPoint3x4(vertex);
                if (point.y < lowest.y) lowest = point;
            }

            Vector3 origin = new Vector3(lowest.x, soleY + .45f * worldScale, lowest.z);
            float offset = soleY - lowest.y;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit ground, .85f * worldScale, _groundMask,
                    QueryTriggerInteraction.Ignore) && ground.normal.y >= .6f)
            {
                float lowestToPlane = float.PositiveInfinity;
                foreach (var vertex in limb.Vertices)
                    lowestToPlane = Mathf.Min(lowestToPlane,
                        Vector3.Dot(ground.normal, matrix.MultiplyPoint3x4(vertex) - ground.point));
                offset = -lowestToPlane / ground.normal.y;
            }

            float lift = pose.y * worldScale;
            part.position += Vector3.up * (Mathf.Clamp(offset, -.4f * worldScale, .4f * worldScale) + lift);
        }
    }
}
