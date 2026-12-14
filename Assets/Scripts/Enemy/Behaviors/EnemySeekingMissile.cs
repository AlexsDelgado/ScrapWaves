using UnityEngine;

/// <summary>
/// Misil lanzado por el Destroyer: a diferencia de <see cref="EnemyProjectile"/> (que va recto),
/// gira hacia el jugador cada <see cref="FixedUpdate"/>. Fire-and-forget sin pool: el Destroyer
/// dispara con cadencia baja (cooldown), no en volumen, así que instanciar/destruir es suficiente.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(SphereCollider))]
public class EnemySeekingMissile : MonoBehaviour
{
    [SerializeField, Min(1)] private int _damage = 12;

    [SerializeField, Min(0.1f), Tooltip("Unidades por segundo.")]
    private float _speed = 10f;

    [SerializeField, Min(0f), Tooltip("Grados por segundo al corregir rumbo hacia el jugador.")]
    private float _turnRateDegPerSec = 90f;

    [SerializeField, Min(0.1f), Tooltip("Segundos de vida antes de autodestruirse.")]
    private float _maxLifetime = 6f;

    [SerializeField] private PooledWeaponVfx _terrainImpactVfx;

    private static readonly RaycastHit[] SweepHits = new RaycastHit[12];
    private static int s_terrainMask;
    private static int s_impactMask;
    private Rigidbody _rigidbody;
    private SphereCollider _sphere;
    private float _sphereRadius;
    private Vector3 _direction = Vector3.forward;
    private Transform _target;
    private float _elapsed;
    private bool _consumed;

    private void Awake()
    {
        _rigidbody = GetComponent<Rigidbody>();
        _rigidbody.isKinematic = true;
        _rigidbody.useGravity = false;
        _rigidbody.interpolation = RigidbodyInterpolation.Interpolate;

        _sphere = GetComponent<SphereCollider>();
        _sphere.isTrigger = true;
        Vector3 scale = _sphere.transform.lossyScale;
        _sphereRadius = _sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        if (s_impactMask == 0)
        {
            s_terrainMask = LayerMask.GetMask("Terrain", "Default");
            s_impactMask = s_terrainMask | LayerMask.GetMask("Player");
        }
    }

    /// <summary>Configura y lanza el misil; sigue a <paramref name="target"/> mientras exista.</summary>
    public void Launch(Vector3 worldDirection, Transform target, int damage, float speed, float turnRateDegPerSec)
    {
        _consumed = false;
        _target = target;
        _damage = Mathf.Max(1, damage);
        _speed = Mathf.Max(0.1f, speed);
        _turnRateDegPerSec = Mathf.Max(0f, turnRateDegPerSec);
        _elapsed = 0f;

        _direction = worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : transform.forward;
        _rigidbody.rotation = Quaternion.LookRotation(_direction);
    }

    /// <summary>Instancia y lanza un misil desde <paramref name="prefab"/> (sin pool).</summary>
    public static void Launch(GameObject prefab, Vector3 position, Vector3 worldDirection, Transform target, int damage, float speed, float turnRateDegPerSec)
    {
        if (prefab == null)
            return;

        Quaternion rotation = worldDirection.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(worldDirection.normalized) : Quaternion.identity;
        GameObject go = Instantiate(prefab, position, rotation);
        if (go.TryGetComponent(out EnemySeekingMissile missile))
            missile.Launch(worldDirection, target, damage, speed, turnRateDegPerSec);
    }

    private void FixedUpdate()
    {
        if (_consumed)
            return;

        if (_target != null)
        {
            Vector3 toTarget = _target.position - _rigidbody.position;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                Quaternion currentRotation = Quaternion.LookRotation(_direction);
                Quaternion desiredRotation = Quaternion.LookRotation(toTarget.normalized);
                Quaternion newRotation = Quaternion.RotateTowards(currentRotation, desiredRotation, _turnRateDegPerSec * Time.fixedDeltaTime);
                _direction = newRotation * Vector3.forward;
            }
        }

        Vector3 step = _direction * (_speed * DebugSpeedTool.ProjectileScale * Time.fixedDeltaTime);
        if (!TryImpactBeforeMove(step))
            _rigidbody.Move(_rigidbody.position + step, Quaternion.LookRotation(_direction));
    }

    private void Update()
    {
        if (_consumed)
            return;

        _elapsed += Time.deltaTime;
        if (_elapsed * Mathf.Max(0.05f, DebugSpeedTool.ProjectileScale) >= _maxLifetime)
            Consume();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_consumed)
            return;

        PlayerHealth player = other.GetComponentInParent<PlayerHealth>();
        if (player != null)
        {
            player.TakeDamage(_damage);
            Consume();
            return;
        }

        if (!IsTerrain(other) || other.GetComponentInParent<EnemyHealth>() != null)
            return;

        Vector3 center = _rigidbody.position;
        var ray = new Ray(center - _direction * (_sphereRadius + .05f), _direction);
        if (other.Raycast(ray, out RaycastHit hit, _sphereRadius * 2f + .1f))
            ExplodeOnTerrain(hit.point, hit.normal);
        else
            ExplodeOnTerrain(center + _direction * _sphereRadius, -_direction);
    }

    private bool TryImpactBeforeMove(Vector3 step)
    {
        float distance = step.magnitude;
        if (distance <= .0001f)
            return false;

        Vector3 center = _rigidbody.position + _rigidbody.rotation * Vector3.Scale(_sphere.center, transform.lossyScale);
        Vector3 direction = step / distance;
        int count = Physics.SphereCastNonAlloc(center, _sphereRadius, direction, SweepHits, distance,
            s_impactMask, QueryTriggerInteraction.Ignore);
        var hits = count == SweepHits.Length
            ? Physics.SphereCastAll(center, _sphereRadius, direction, distance, s_impactMask, QueryTriggerInteraction.Ignore)
            : SweepHits;
        if (hits != SweepHits) count = hits.Length;

        RaycastHit closest = default;
        float closestDistance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.distance >= closestDistance || hit.collider.GetComponentInParent<EnemyHealth>() != null)
                continue;
            if (!IsTerrain(hit.collider) && hit.collider.GetComponentInParent<PlayerHealth>() == null)
                continue;
            closest = hit;
            closestDistance = hit.distance;
        }

        if (closest.collider == null)
            return false;
        var player = closest.collider.GetComponentInParent<PlayerHealth>();
        if (player != null)
        {
            player.TakeDamage(_damage);
            Consume();
        }
        else
        {
            ExplodeOnTerrain(closest.point, closest.normal);
        }
        return true;
    }

    private static bool IsTerrain(Collider other)
    {
        return !other.isTrigger && (s_terrainMask & (1 << other.gameObject.layer)) != 0;
    }

    private void ExplodeOnTerrain(Vector3 point, Vector3 normal)
    {
        if (_consumed) return;
        Consume();
        if (_terrainImpactVfx == null) return;

        var effect = Instantiate(_terrainImpactVfx);
        var context = new WeaponPresentationContext(WeaponPresentationCue.None, null,
            point + normal * .035f, Vector3.ProjectOnPlane(_direction, normal), intensity: .7f,
            impactNormal: normal, surfaceType: ImpactSurfaceType.GroundDirt, explosionRadius: 1.35f,
            quality: EnemyReactionRuntime.Quality, reducedFlash: EnemyReactionRuntime.ReducedFlash);
        effect.Initialize();
        effect.Play(in context, .8f, Time.time, loop: false);
        Destroy(effect.gameObject, .8f);
    }

    private void Consume()
    {
        if (_consumed)
            return;

        _consumed = true;
        Destroy(gameObject);
    }
}
