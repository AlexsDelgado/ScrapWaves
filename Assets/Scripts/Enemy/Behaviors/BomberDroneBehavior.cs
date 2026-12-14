using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Bomber Drone. Unidad voladora que persigue al jugador y hace 3 dashes soltando
/// 5 cargas <see cref="EnemyC4"/> en linea por dash; tras los 3 dashes se comporta
/// como dron normal (acercarse y disparar) hasta recargar las bombas, y repite.
///
/// Toma control total del movimiento: desactiva los followers genericos y mantiene
/// altura de vuelo. Engage/DronePhase usan strafe orbital; el bomb-run dash sigue recto.
/// </summary>
public class BomberDroneBehavior : EnemyBehaviorBase
{
    private enum State { Engage, Dash, BetweenDash, DronePhase }

    [Header("Vuelo")]
    [SerializeField, Min(0f)] private float _hoverHeight = 3.5f;
    [SerializeField, Min(0f), Tooltip("Vertical pursuit speed as a fraction of ordinary movement speed.")]
    private float _verticalFollowSpeedRatio = 1.5f;
    [FormerlySerializedAs("_verticalDeadZone")]
    [SerializeField, Min(0f), Tooltip("Height above the current flight plane that the desired hover altitude must exceed before ascending. Once started, follows until settled.")]
    private float _upwardDeadZone = 5f;
    [SerializeField, Min(0.1f), Tooltip("Height above the desired reachable hover altitude allowed before descending. Minimum 0.1 matches the settling tolerance and prevents jitter.")]
    private float _downwardDeadZone = 0.1f;
    [SerializeField, Min(0f)] private float _moveSpeed = 5.5f;
    public float AuthoredMoveSpeed => _moveSpeed;
    [SerializeField, Min(60f)] private float _rotationSpeed = 360f;
    [SerializeField] private LayerMask _groundMask;
    [SerializeField, Min(1f)] private float _hoverRaycastUp = 40f;

    [Header("Bomb run")]
    [SerializeField, Min(0.5f), Tooltip("Distancia a la que arranca la corrida de bombas.")]
    private float _bombRunStartDistance = 10f;
    [SerializeField, Min(1)] private int _dashCount = 3;
    [SerializeField, Min(1f)] private float _dashSpeed = 18f;
    [SerializeField, Min(0.5f)] private float _dashDistance = 8f;
    [SerializeField, Min(1)] private int _bombsPerDash = 5;
    [SerializeField] private GameObject _c4Prefab;
    [SerializeField, Min(0f)] private float _betweenDashSeconds = 0.35f;

    [Header("Fase dron (recarga)")]
    [SerializeField, Min(0.1f)] private float _rechargeSeconds = 5f;
    [SerializeField] private GameObject _bulletPrefab;
    [SerializeField, Min(1)] private int _bulletDamage = 6;
    [SerializeField, Min(0.1f)] private float _bulletSpeed = 16f;
    [SerializeField, Min(0.1f)] private float _shootInterval = 1.5f;
    [SerializeField, Min(0.5f)] private float _droneStandoffDistance = 8f;

    [SerializeField, Min(1f), Tooltip("Maximum 3D distance from the muzzle to start or keep a shot.")]
    private float _shotRange = 18f;
    [SerializeField, Tooltip("Solid obstacles that block bullets. Empty uses Default and Terrain.")]
    private LayerMask _shotBlockMask;

    [Header("Shot warning (visual only)")]
    [SerializeField] private bool _showLockingLine = true;
    [SerializeField, Min(.005f)] private float _lockingLineWidth = .045f;
    [SerializeField] private Transform _muzzle;
    private SkinnedMeshRenderer _muzzleBody;
    private DroneAimLine _aimLine;
    private EnemyHealth _aimHealth;
    private Vector3 MuzzlePosition => _muzzle != null ? _muzzle.position
        : _muzzleBody != null ? _muzzleBody.bounds.center : transform.position;

    [Header("Orbit / strafe")]
    [SerializeField, Min(0f)] private float _engageOrbitWeight = 0.32f;
    [SerializeField, Min(0f)] private float _droneOrbitWeight = 0.6f;

    private EnemyStatRandomizer _statRandomizer;
    private DroneHoverMotion _hoverMotion;
    private float HoverHeight => _hoverHeight
        * (_statRandomizer != null ? _statRandomizer.DroneHoverHeightMultiplier : 1f);
    private State _state;
    private float _stateTimer;
    private int _dashesDone;
    private Vector3 _dashDir;
    private Vector3 _dashStart;
    private float _dashTravelled;
    private int _bombsDropped;
    private float _shootTimer;
    private float _orbitSign = 1f;

    protected override void Awake()
    {
        base.Awake();
        _aimHealth = GetComponent<EnemyHealth>();
        _muzzleBody = GetComponentInChildren<SkinnedMeshRenderer>(true);
        _statRandomizer = GetComponent<EnemyStatRandomizer>();
        if (_groundMask.value == 0)
            _groundMask = LayerMask.GetMask("Terrain", "Default");
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        HideAimLine();
        SetGenericMovement(false);
        if (TryGetComponent(out Rigidbody rb))
            rb.isKinematic = true;
        _state = State.Engage;
        _dashesDone = 0;
        _orbitSign = Random.value < 0.5f ? -1f : 1f;
    }

    public override void OnPoolSpawn()
    {
        base.OnPoolSpawn();
        HideAimLine();
        _hoverMotion = default;
        _orbitSign = Random.value < 0.5f ? -1f : 1f;
    }

    private void OnDisable()
    {
        HideAimLine();
        SetGenericMovement(true);
    }

    public override void OnPoolDespawn()
    {
        HideAimLine();
        base.OnPoolDespawn();
    }

    private void OnDestroy() => _aimLine?.Dispose();
    private void HideAimLine() => _aimLine?.Hide();

    private DroneShotClearance CheckShot(Transform player) =>
        DroneShotSight.Check(transform, MuzzlePosition, player, _shotRange, _shotBlockMask);

    private void ResetShot()
    {
        _shootTimer = _shootInterval;
        HideAimLine();
    }

    private void LateUpdate()
    {
        Transform player = Player;
        if (!_showLockingLine || !isActiveAndEnabled || _state != State.DronePhase ||
            player == null || !player.gameObject.activeInHierarchy || _bulletPrefab == null ||
            (_aimHealth != null && _aimHealth.CurrentHealth <= 0) || EmergenceBlocksGameplay ||
            EnemyVerticalEngagement.IsDisengaged(this) || GameplayPause.IsUiPaused ||
            Time.timeScale <= 0f || EntranceCinematic.StartupHeld ||
            _stateTimer < _shootTimer ||
            !DroneAimLine.TryGetWarningProgress(_shootTimer, _shootInterval, out float progress))
        {
            HideAimLine();
            return;
        }
        if (CheckShot(player) != DroneShotClearance.Clear)
        {
            ResetShot();
            return;
        }

        _aimLine ??= new DroneAimLine(transform);
        _aimLine.Show(MuzzlePosition, player.position, progress, _lockingLineWidth,
            Mathf.Min(_shootInterval, DroneAimLine.WarningSeconds));
    }

    private void Update()
    {
        if (EmergenceBlocksGameplay)
            return;

        if (Player == null)
            return;

        if (EnemyVerticalEngagement.IsDisengaged(this))
            return;

        MaintainHover(Time.deltaTime);

        switch (_state)
        {
            case State.Engage:
                TickEngage();
                break;
            case State.Dash:
                TickDash();
                break;
            case State.BetweenDash:
                TickBetweenDash();
                break;
            case State.DronePhase:
                TickDronePhase();
                break;
        }
    }

    private void MaintainHover(float deltaTime)
    {
        Transform player = Player;
        if (player == null)
            return;

        float hoverHeight = HoverHeight;
        Vector3 pos = transform.position;
        Vector3 origin = pos + Vector3.up * _hoverRaycastUp;
        // A missed probe must not become a floor at the current altitude: island drops
        // can put the ground outside the probe's range while the drone descends.
        float minimumY = float.NegativeInfinity;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, _hoverRaycastUp * 2f, _groundMask, QueryTriggerInteraction.Ignore))
            minimumY = hit.point.y + hoverHeight;

        float verticalSpeed = _moveSpeed * _verticalFollowSpeedRatio
            * (_statRandomizer != null ? _statRandomizer.MovementSpeedMultiplier : 1f)
            * DebugSpeedTool.EnemyScale * SpawnMovementScale;
        pos.y = _hoverMotion.Step(pos.y, player.position.y + hoverHeight, minimumY,
            _upwardDeadZone, _downwardDeadZone, verticalSpeed, deltaTime);
        transform.position = pos;
    }

    public override Vector3 ResolveEmergenceRestPosition(Vector3 groundPoint)
    {
        Vector3 restPosition = transform.position;
        restPosition.y = groundPoint.y + HoverHeight;
        _hoverMotion.SetHeight(restPosition.y);
        return restPosition;
    }

    private void TickEngage()
    {
        FacePlanar(PlanarDirectionToPlayer(), _rotationSpeed);

        if (PlanarDistanceToPlayer() > _bombRunStartDistance)
        {
            EnemyMovementProfile profile = EnemyMovementProfile.BomberEngage;
            Vector3 slotDir = PlanarDirectionToPoint(
                PlanarPointAroundPlayer(SteeringSlotAngle, Mathf.Max(0.5f, _bombRunStartDistance * 0.35f)));
            EnemyMovementSteering.RefreshPositionCacheIfNeeded();
            Vector3 weave = EnemyMovementSteering.GetWeaveOffset(
                slotDir,
                Time.time,
                SteeringWeavePhase,
                profile.weaveAmplitude,
                profile.weaveFrequency);
            Vector3 sep = EnemyMovementSteering.SampleSeparation(
                transform.position,
                profile.separationRadius,
                profile.maxSeparationSamples,
                GetInstanceID());
            Vector3 toPlayer = PlanarDirectionToPlayer();
            Vector3 tangent = Vector3.Cross(Vector3.up, toPlayer);
            if (tangent.sqrMagnitude > 0.0001f)
                tangent.Normalize();

            // Prioriza acercarse, con strafe lateral para no ir en línea perfecta.
            Vector3 move = toPlayer + slotDir * 0.35f + weave + sep * profile.separationWeight
                + tangent * (_orbitSign * _engageOrbitWeight);
            MovePlanar(move);
            return;
        }

        StartDash();
    }

    private void StartDash()
    {
        _dashDir = PlanarDirectionToPlayer();
        if (_dashDir.sqrMagnitude < 0.0001f)
            _dashDir = transform.forward;

        _dashStart = transform.position;
        _dashTravelled = 0f;
        _bombsDropped = 0;
        _state = State.Dash;
    }

    private void TickDash()
    {
        FacePlanar(_dashDir, _rotationSpeed);
        float step = _dashSpeed * SpawnMovementScale * Time.deltaTime;
        transform.position += _dashDir * step;
        _dashTravelled += step;

        float spacing = _dashDistance / Mathf.Max(1, _bombsPerDash);
        while (_bombsDropped < _bombsPerDash && _dashTravelled >= spacing * (_bombsDropped + 1))
        {
            DropBomb();
            _bombsDropped++;
        }

        if (_dashTravelled >= _dashDistance)
        {
            while (_bombsDropped < _bombsPerDash)
            {
                DropBomb();
                _bombsDropped++;
            }

            _dashesDone++;
            if (_dashesDone >= _dashCount)
            {
                _state = State.DronePhase;
                _stateTimer = _rechargeSeconds;
                _shootTimer = _shootInterval;
            }
            else
            {
                _state = State.BetweenDash;
                _stateTimer = _betweenDashSeconds;
            }
        }
    }

    private void TickBetweenDash()
    {
        FacePlanar(PlanarDirectionToPlayer(), _rotationSpeed);
        _stateTimer -= Time.deltaTime;
        if (_stateTimer <= 0f)
            StartDash();
    }

    private void TickDronePhase()
    {
        FacePlanar(PlanarDirectionToPlayer(), _rotationSpeed);

        EnemyMovementProfile profile = EnemyMovementProfile.FlyingStandoff;
        Vector3 move = ComposeOrbitStandoffDirection(
            _droneStandoffDistance,
            _orbitSign,
            _droneOrbitWeight,
            profile.weaveAmplitude,
            profile.weaveFrequency,
            profile.separationWeight,
            profile.separationRadius,
            profile.maxSeparationSamples);
        MovePlanar(move);

        Transform player = Player;
        if (CheckShot(player) != DroneShotClearance.Clear)
            ResetShot();
        else
        {
            _shootTimer -= Time.deltaTime;
            if (_shootTimer <= 0f)
            {
                ResetShot();
                FireBullet(player.position);
            }
        }

        _stateTimer -= Time.deltaTime;
        if (_stateTimer <= 0f)
        {
            _dashesDone = 0;
            _state = State.Engage;
        }
    }

    private void MovePlanar(Vector3 planarDir)
    {
        planarDir.y = 0f;
        if (planarDir.sqrMagnitude < 0.0001f)
            return;
        float speed = _moveSpeed
            * (_statRandomizer != null ? _statRandomizer.MovementSpeedMultiplier : 1f)
            * DebugSpeedTool.EnemyScale * SpawnMovementScale;
        transform.position += planarDir.normalized * (speed * Time.deltaTime);
    }

    private void DropBomb()
    {
        if (_c4Prefab == null)
            return;

        Vector3 pos = transform.position;
        Vector3 origin = pos + Vector3.up * 20f;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 60f, _groundMask, QueryTriggerInteraction.Ignore))
            pos = hit.point;

        if (EnemyTimedAreaPool.TrySpawn(_c4Prefab, pos, Quaternion.identity, out GameObject charge)
            && charge.TryGetComponent(out EnemyC4 bomb)) bomb.ConfigureSourceScale(EnemyOutgoingDamageScale.ResolveMultiplier(this));
    }

    private void FireBullet(Vector3 target)
    {
        if (_bulletPrefab == null)
            return;

        Vector3 muzzle = MuzzlePosition;
        Vector3 dir = target - muzzle;
        if (dir.sqrMagnitude < 0.0001f)
            dir = transform.forward;

        EnemyProjectilePool.TryLaunch(
            _bulletPrefab,
            muzzle,
            Quaternion.LookRotation(dir.normalized),
            dir,
            EnemyOutgoingDamageScale.ScaleFrom(this, _bulletDamage),
            _bulletSpeed);
    }
}
