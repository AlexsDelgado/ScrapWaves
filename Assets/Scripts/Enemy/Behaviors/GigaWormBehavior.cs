using UnityEngine;

/// <summary>
/// Boss Giga Worm: caza bajo tierra, telegrapha en el suelo, emerge desde el centro del circulo,
/// sube hacia un apex (Jump), cae hacia donde estaba el jugador al saltar (Fall) y escupe en el ascenso.
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class GigaWormBehavior : EnemyBehaviorBase
{
    private enum AttackState { Burrow, Jump, Chase }
    private enum ChasePhase { Warning, Emerge, Pursue, Dive }

    // These phases still drive the original, authored jump sequence.
    private enum State
    {
        SpawnUnderground,
        HuntUnderground,
        Telegraph,
        Jump,
        Fall,
        ReturnUnderground
    }

    [Header("Burrow")]
    [SerializeField, Min(0.5f)] private float _buryDepth = 2.5f;
    [SerializeField, Min(0.5f)] private float _undergroundMoveSpeed = 8f;
    public float AuthoredMoveSpeed => _undergroundMoveSpeed;
    [SerializeField, Min(0.5f)] private float _groundBurstIntervalMeters = 1.5f;
    [SerializeField] private LayerMask _groundMask;

    [Header("Hunt (suelo)")]
    [SerializeField, Min(0.5f)] private float _huntDurationBeforeTelegraph = 2.5f;
    [SerializeField, Min(1f)] private float _sameGroundRadius = 25f;
    [SerializeField, Min(0f)] private float _maxGroundHeightDelta = 2f;

    [Header("Telegraph (suelo)")]
    [SerializeField, Min(0.2f)] private float _telegraphDuration = 1.2f;
    [SerializeField, Min(0.5f)] private float _attackRadius = 3f;
    [SerializeField, Tooltip("Color of the ground warning before unburrowing. Pulse and fade timing are unchanged.")]
    private Color _telegraphColor = new(1f, 0.08f, 0.04f, 0.85f);

    [Header("Jump (subida)")]
    [SerializeField, Min(0.5f)] private float _jumpRiseSpeed = 14f;
    [SerializeField, Min(0f), Tooltip("Height of the open head/body arch above the higher ground endpoint.")] private float _jumpArcHeight = 5f;
    [SerializeField, Range(0f, 1f), Tooltip("Horizontal apex preference. Clamped inside the rounded crown on narrow routes so the full body can follow without curling.")]
    private float _apexHorizontalLead = 0.65f;
    [SerializeField, Min(60f)] private float _airTiltSpeed = 540f;

    [Header("Fall (caida)")]
    [SerializeField, Min(0.5f)] private float _fallSpeed = 20f;
    [SerializeField, Min(0.05f)] private float _landingSnapDistance = 0.15f;
    [SerializeField, Min(1f), Tooltip("Distancia minima en XZ entre origen del salto y punto de caida.")]
    private float _minFallDistanceFromOrigin = 4f;
    [SerializeField, Min(0.1f)] private float _apexArrivalThreshold = 0.75f;

    [Header("Impacto aereo / aterrizaje")]
    [SerializeField, Min(1)] private int _emergeDamage = 20;
    [SerializeField, Min(0f)] private float _emergePushForce = 14f;
    [SerializeField, Min(0.2f)] private float _airborneHitRadius = 1.8f;
    [SerializeField, Min(0f)] private float _airborneHitCooldown = 0.35f;

    [Header("Spit (solo durante Jump)")]
    [SerializeField, Min(0.05f)] private float _spitInterval = 0.35f;
    [SerializeField, Min(1)] private int _spitProjectilesPerBurst = 2;
    [SerializeField, Min(5f)] private float _spitSpreadDegrees = 45f;
    [SerializeField, Min(0.2f)] private float _spitTravelTime = 0.75f;
    [SerializeField, Min(0f)] private float _spitArcHeight = 2.5f;
    [SerializeField, Min(0.05f)] private float _spitCollisionRadius = 0.25f;
    [SerializeField, Min(2f)] private float _spitLandingRadius = 6f;
    [SerializeField] private GameObject _corrosiveSlimeAreaPrefab;

    [Header("Surface Chase Prototype")]
    [SerializeField] private bool _surfaceChaseEnabled;
    [SerializeField, Min(.1f)] private float _chaseWarning = .85f;
    [SerializeField, Min(.1f)] private float _chaseDuration = 4f;
    [SerializeField, Min(.1f)] private float _chaseSpeed = 9f;
    [SerializeField, Min(1f)] private float _chaseTurnRate = 85f;
    [SerializeField, Min(.5f)] private float _chaseHeight = 1.6f;
    [SerializeField, Min(1f)] private float _chaseStartOffset = 9f;
    [SerializeField, Min(.1f)] private float _chaseGroundTolerance = .8f;
    [SerializeField, Min(.1f)] private float _chaseHitRadius = 2f;
    [SerializeField, Min(1)] private int _chaseDamage = 20;
    [SerializeField, Min(.1f)] private float _chaseHitCooldown = .8f;

    private AttackState _attackState;
    private ChasePhase _chasePhase;
    private State _state;
    private int _jumpsRemaining = -1;
    private bool _countCurrentJump;
    private bool _forceChase;
#if UNITY_EDITOR
    private bool _testChaseRotation;
#endif
    private Vector3 _chaseOrigin;
    private Vector3 _chaseFloor;
    private Vector3 _chaseHeading;
    private Vector3 _chaseDiveStart;
    private float _chaseEntryHeight;
    private float _chaseClock;
    private float _chaseDiveTravel;
    private float _chaseLostGround;
    private float _chaseHitTimer;
    private CapsuleCollider _playerCapsule;
    private float _stateTimer;
    private float _huntTimer;
    private float _distanceSinceLastBurst;
    private float _spitTimer;
    private float _airborneHitTimer;
    private Vector3 _surfacePosition;
    private Vector3 _emergeOriginGround;
    private Vector3 _playerSnapshotGround;
    private Vector3 _apexPoint;
    private Vector3 _landingPoint;
    private bool _landingImpactApplied;
    private AttackTelegraphVfx _activeTelegraph;
    private Collider _debrisGroundSupport;
    private readonly StalkerFlightPath _flightPath = new();
    private float _flightDistance;
    private float _ascentPathSpeedMultiplier = 1f;
    private float _fallPathSpeedMultiplier = 1f;

    private StalkerRigAnimation _rigAnimation;
    private StalkerUndergroundTrail _undergroundTrail;
    [SerializeField, Min(0f)] private float _enrageStartingBonus = .10f;
    [SerializeField, Min(0f)] private float _enrageMaximumBonus = .50f;
    private EnemyHealth _health;
    private VictoryTier StalkerProgressionTier
    {
        get
        {
#if UNITY_EDITOR
            if (_testChaseRotation) return new VictoryTier(VictoryTier.StalkerEnrageTier);
#endif
            return VictoryTier.Current;
        }
    }
    public float EnrageSpeed => _health == null || _health.MaxHealth <= 0 ? 1f :
        VictoryBossTempo.Resolve(StalkerProgressionTier, true, (float)_health.CurrentHealth / _health.MaxHealth,
            _enrageStartingBonus, _enrageMaximumBonus);
    private float BossDelta => Time.deltaTime * EnrageSpeed;
    private float TravelDelta => BossDelta * SpawnMovementScale;
    private EnemyRegistryMember _registryMember;
    private CharacterController _characterController;
    private Collider[] _colliders;
    private Renderer[] _renderers;
    private PlayerMovement _playerMovement;
    private PlayerHealth _playerHealth;

    protected override void Awake()
    {
        base.Awake();
        _health = GetComponent<EnemyHealth>();
        _rigAnimation = GetComponent<StalkerRigAnimation>();
        _undergroundTrail = GetComponent<StalkerUndergroundTrail>();
        _registryMember = GetComponent<EnemyRegistryMember>();
        _characterController = GetComponent<CharacterController>();
        _colliders = GetComponentsInChildren<Collider>(true);
        _renderers = GetComponentsInChildren<Renderer>(true);

        if (_groundMask.value == 0)
            _groundMask = LayerMask.GetMask("Terrain", "Default");
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        CachePlayerComponents();
        SetGenericMovement(false);
        _attackState = AttackState.Burrow;
        _jumpsRemaining = -1;
        _countCurrentJump = false;
        _forceChase = false;
#if UNITY_EDITOR
        _testChaseRotation = false;
#endif
        _state = State.SpawnUnderground;
        _stateTimer = 0f;
        _huntTimer = 0f;
        _spitTimer = 0f;
        _airborneHitTimer = 0f;
        _distanceSinceLastBurst = _groundBurstIntervalMeters;
        _landingImpactApplied = false;
        _debrisGroundSupport = null;
        _undergroundTrail?.ResetTrail();
        EnterBurrow();
    }

    private void OnDisable()
    {
        _undergroundTrail?.ResetTrail();
        _rigAnimation?.ResetPose();
        ClearTelegraph();
        ExitBurrowVisualOnly();
        SetGenericMovement(true);
        if (_characterController != null)
            _characterController.enabled = true;
    }

    private void Update()
    {
        if (Player == null)
            return;

        if (_attackState == AttackState.Chase)
        {
            TickChase();
            return;
        }

        switch (_state)
        {
            case State.SpawnUnderground:
                TickSpawnUnderground();
                break;
            case State.HuntUnderground:
                TickHuntUnderground();
                break;
            case State.Telegraph:
                TickTelegraph();
                break;
            case State.Jump:
                TickJump();
                break;
            case State.Fall:
                TickFall();
                break;
            case State.ReturnUnderground:
                TickReturnUnderground();
                break;
        }
    }

    private void CachePlayerComponents()
    {
        Transform player = Player;
        if (player == null)
            return;

        _playerMovement = player.GetComponentInParent<PlayerMovement>();
        _playerHealth = player.GetComponentInParent<PlayerHealth>();
        _playerCapsule = player.GetComponentInParent<CapsuleCollider>();
    }

    private void TickSpawnUnderground()
    {
        SnapUndergroundToGround();
        _undergroundTrail?.BeginTrack(_surfacePosition, _groundMask, _debrisGroundSupport);
        _state = State.HuntUnderground;
        _huntTimer = 0f;
    }

    private void TickHuntUnderground()
    {
        MoveUndergroundTowardPlayer();
        _huntTimer += BossDelta;

        bool unlocked = _surfaceChaseEnabled && ChaseTierUnlocked() && _health != null
            && _health.CurrentHealth > 0 && _health.CurrentHealth <= _health.MaxHealth / 2;
        if (!unlocked)
            _jumpsRemaining = -1;
        else if (_jumpsRemaining < 0)
            RollNextChase();

        if (_huntTimer < _huntDurationBeforeTelegraph && !_forceChase)
            return;

        if (_forceChase || (unlocked && _jumpsRemaining == 0))
        {
            if (TryBeginChase()) _forceChase = false;
            return; // A due chase waits for a valid surface, rather than adding a fourth Jump.
        }

        if (!CanSensePlayerOnSameGround())
            return;

        _countCurrentJump = unlocked;
        BeginTelegraph();
    }

    private void TickTelegraph()
    {
        _stateTimer -= BossDelta;
        _undergroundTrail?.AdvanceBridge(1f - _stateTimer / Mathf.Max(.01f, _telegraphDuration));
        if (_stateTimer > 0f)
            return;

        ClearTelegraph();
        BeginJump();
    }

    private void TickJump()
    {
        AdvanceAlongFlight(_jumpRiseSpeed * _ascentPathSpeedMultiplier, _flightPath.ApexDistance);

        TickAirborneHit();
        TickSpitDuringJump();

        if (_flightDistance >= _flightPath.ApexDistance)
        {
            _state = State.Fall;
            _rigAnimation?.BeginDive();
        }
    }

    private void TickFall()
    {
        AdvanceAlongFlight(_fallSpeed * _fallPathSpeedMultiplier, _flightPath.Length);

        TickAirborneHit();

        if (_flightDistance >= _flightPath.Length)
        {
            transform.position = _landingPoint;
            ApplyLandingImpact();
            _rigAnimation?.BeginReburrow();
            _surfacePosition = _landingPoint;
            _state = State.ReturnUnderground;
            _stateTimer = 0.35f;
        }
    }

    private void TickReturnUnderground()
    {
        // Read the last completed visible pose before moving the head again. Hiding is
        // allowed only after a rendered frame already had the whole body below ground.
        bool bodyAboveGround = _rigAnimation != null
            ? _rigAnimation.GetHighestBodyPoint() > _landingPoint.y - 0.05f
            : transform.position.y > _landingPoint.y - _buryDepth;
        _stateTimer -= BossDelta;
        // Keep feeding the entire body through the entry point; reaching the head is only
        // the start of burrowing. The impact clip finishes and holds while the tail follows.
        AdvanceAlongFlight(_fallSpeed, float.PositiveInfinity);

        if (_stateTimer > 0f || bodyAboveGround)
            return;

        if (_countCurrentJump && _jumpsRemaining > 0)
            _jumpsRemaining--;
        _countCurrentJump = false;
        ReturnToHunt(_landingPoint);
    }

    private void ReturnToHunt(Vector3 ground)
    {
        EnterBurrow();
        // Use the resolved floor, not a probe above a deeply submerged head.
        PlaceUndergroundAt(ground);
        _undergroundTrail?.BeginTrack(ground, _groundMask, _debrisGroundSupport);
        _attackState = AttackState.Burrow;
        _state = State.HuntUnderground;
        _huntTimer = 0f;
        _distanceSinceLastBurst = _groundBurstIntervalMeters;
    }

    private void RollNextChase() => _jumpsRemaining = Random.Range(1, 4);

    private bool ChaseTierUnlocked() => StalkerProgressionTier.BossEnrages(stalker: true);

#if UNITY_EDITOR
    public void EnableChaseRotationForTesting() => _testChaseRotation = true;

    public string TestChaseStatus => _attackState == AttackState.Chase ? $"Chase: {_chasePhase}"
        : _forceChase ? $"{_attackState} (forced chase queued)"
        : _jumpsRemaining >= 0 ? $"{_attackState} ({_jumpsRemaining} jumps until chase)"
        : _attackState.ToString();

    [ContextMenu("Force Next Surface Chase (Play Mode)")]
    public void ForceNextChaseForTesting()
    {
        if (Application.isPlaying && isActiveAndEnabled && _health != null && _health.CurrentHealth > 0)
            _forceChase = true; // Test override: never interrupts a live attack.
    }
#endif

    private bool TryBeginChase()
    {
        if (_attackState != AttackState.Burrow || !TryGetChasePlayerFloor(out Vector3 targetFloor))
            return false;

        Vector3 radial = _surfacePosition - targetFloor;
        radial.y = 0f;
        if (radial.sqrMagnitude < 1f)
        {
            radial = -Player.forward;
            radial.y = 0f;
        }
        if (radial.sqrMagnitude < .01f) radial = Vector3.back;
        radial.Normalize();
        for (int i = 0; i < 8; i++)
        {
            float angle = ((i + 1) / 2) * 45f * (i % 2 == 0 ? -1f : 1f);
            Vector3 offset = Quaternion.AngleAxis(angle, Vector3.up) * radial;
            if (!TrySampleChaseFloor(targetFloor + offset * _chaseStartOffset, targetFloor.y, out Vector3 origin))
                continue;

            Vector3 heading = -offset;
            if (!TryChaseStep(origin, heading, _chaseHeight, out Vector3 entry))
                continue;
            if (Vector3.Distance(origin, transform.position + Vector3.up * _buryDepth) > _sameGroundRadius)
                continue;

            Vector3 previousSurface = targetFloor;
            if (TrySampleChaseFloor(_surfacePosition, targetFloor.y, out Vector3 actualSurface))
                previousSurface = actualSurface;
            _attackState = AttackState.Chase;
            _chasePhase = ChasePhase.Warning;
            _chaseOrigin = _chaseFloor = origin;
            _chaseHeading = heading;
            _chaseEntryHeight = entry.y;
            _chaseClock = 0f;
            _chaseLostGround = 0f;
            _chaseHitTimer = 0f;
            PlaceUndergroundAt(origin);
            ClearTelegraph();
            _activeTelegraph = AttackTelegraphVfx.Spawn(origin, 3.5f, _chaseWarning, new Color(1f, .45f, .05f));
            SpawnUndergroundDebris(origin);
            _undergroundTrail?.BeginBridge(previousSurface, origin, _groundMask, _debrisGroundSupport);
            return true;
        }
        return false;
    }

    private void TickChase()
    {
        float travelDelta = TravelDelta * DebugSpeedTool.EnemyScale;
        switch (_chasePhase)
        {
            case ChasePhase.Warning:
                _chaseClock += Time.deltaTime;
                _undergroundTrail?.AdvanceBridge(Mathf.Clamp01(_chaseClock / _chaseWarning));
                if (_chaseClock < _chaseWarning) return;
                ClearTelegraph();
                _undergroundTrail?.EndTravel(finishBridge: true);
                ExitBurrow();
                SetChasePose(_chaseOrigin, Vector3.up);
                _rigAnimation?.BeginJump();
                GigaWormGroundBurstVfx.SpawnEntry(_chaseOrigin);
                _chaseClock = 0f;
                _chasePhase = ChasePhase.Emerge;
                break;
            case ChasePhase.Emerge:
                _chaseClock = Mathf.Min(1f, _chaseClock + travelDelta * _jumpRiseSpeed / (_chaseHeight * Mathf.PI * .5f));
                float rise = _chaseClock * Mathf.PI * .5f;
                // Quarter-turn out of the ground, ending low and tangent to the chase.
                float advance = 1f - Mathf.Cos(rise);
                Vector3 emerge = _chaseOrigin + _chaseHeading * (_chaseHeight * advance);
                emerge.y = Mathf.Lerp(_chaseOrigin.y, _chaseEntryHeight, advance);
                if (!Mathf.Approximately(_chaseClock, 1f))
                    SetChasePose(emerge + Vector3.up * (_chaseHeight * Mathf.Sin(rise)),
                        Vector3.up * Mathf.Cos(rise) + _chaseHeading * Mathf.Sin(rise));
                else
                {
                    _chaseFloor = emerge;
                    SetChasePose(emerge + Vector3.up * _chaseHeight, _chaseHeading);
                    _chaseClock = 0f;
                    _chasePhase = ChasePhase.Pursue;
                }
                break;
            case ChasePhase.Pursue:
                TickSurfacePursuit(travelDelta);
                break;
            case ChasePhase.Dive:
                TickChaseDive(travelDelta);
                break;
        }
    }

    private void TickSurfacePursuit(float travelDelta)
    {
        _chaseClock += Time.deltaTime;
        _chaseHitTimer -= Time.deltaTime;
        bool sameFloor = TryGetChasePlayerFloor(out Vector3 playerFloor)
            && Mathf.Abs(playerFloor.y - _chaseFloor.y) <= _chaseGroundTolerance;
        _chaseLostGround = sameFloor ? 0f : _chaseLostGround + Time.deltaTime;
        if (_chaseClock >= _chaseDuration || _chaseLostGround >= .4f)
        {
            BeginChaseDive();
            return;
        }

        if (sameFloor)
        {
            Vector3 desired = playerFloor - _chaseFloor;
            desired.y = 0f;
            if (desired.sqrMagnitude > .04f)
                _chaseHeading = Vector3.RotateTowards(_chaseHeading, desired.normalized,
                    _chaseTurnRate * Mathf.Deg2Rad * travelDelta, 0f).normalized;
        }

        // Subdivide long frames so the head cannot skip a gap or climb onto a platform.
        float distance = _chaseSpeed * travelDelta;
        while (distance > .001f)
        {
            float step = Mathf.Min(.35f, distance);
            if (!TryChaseStep(_chaseFloor, _chaseHeading, step, out Vector3 next))
            {
                SetChasePose(_chaseFloor + Vector3.up * _chaseHeight, _chaseHeading);
                BeginChaseDive();
                return;
            }
            _chaseFloor = next;
            distance -= step;
        }

        SetChasePose(_chaseFloor + Vector3.up * _chaseHeight, _chaseHeading);
        if (_chaseHitTimer <= 0f && _playerHealth != null)
        {
            Vector3 head = GetHeadWorldPosition();
            Vector3 nearest = _playerCapsule != null && _playerCapsule.enabled
                ? _playerCapsule.ClosestPoint(head) : Player.position + Vector3.up;
            Vector3 contact = nearest - head;
            if (contact.sqrMagnitude <= _chaseHitRadius * _chaseHitRadius &&
                !Physics.Linecast(head, nearest, _groundMask, QueryTriggerInteraction.Ignore))
            {
                _playerHealth.TakeDamage(EnemyOutgoingDamageScale.ScaleFrom(this, _chaseDamage));
                PlayerCombatHooks.TryPush(head, _emergePushForce);
                _chaseHitTimer = _chaseHitCooldown;
            }
        }
    }

    private void BeginChaseDive()
    {
        _chasePhase = ChasePhase.Dive;
        _chaseDiveStart = transform.position;
        _chaseDiveTravel = 0f;
        _chaseClock = 0f;
        _rigAnimation?.BeginReburrow();
        GigaWormGroundBurstVfx.SpawnEntry(_chaseFloor);
    }

    private void TickChaseDive(float travelDelta)
    {
        // Use the last rendered pose so it never hides with visible segments above the entry.
        bool cleared = _rigAnimation != null
            ? _rigAnimation.GetHighestBodyPoint() <= _chaseFloor.y - .05f
            : transform.position.y <= _chaseFloor.y - _buryDepth;
        _chaseClock += Time.deltaTime;
        if (cleared && _chaseClock >= .35f)
        {
            if (_playerMovement != null && _playerMovement.TryGetGroundSupport(out Collider support)
                && TryGetChasePlayerFloor(out Vector3 floor)
                && Mathf.Abs(floor.y - _chaseFloor.y) <= _chaseGroundTolerance)
                _debrisGroundSupport = support;
            RollNextChase();
            ReturnToHunt(_chaseFloor);
            return;
        }
        _chaseDiveTravel += _fallSpeed * travelDelta;
        float curve = Mathf.Clamp01(_chaseDiveTravel / _chaseHeight);
        Vector3 tangent = Vector3.Slerp(_chaseHeading, Vector3.down, curve);
        SetChasePose(_chaseDiveStart - Vector3.up * _chaseDiveTravel, tangent);
    }

    private void SetChasePose(Vector3 position, Vector3 tangent) =>
        transform.SetPositionAndRotation(position,
            Quaternion.LookRotation(Vector3.Cross(tangent, Vector3.Cross(_chaseHeading, Vector3.up)), tangent));

    private bool TryGetChasePlayerFloor(out Vector3 floor)
    {
        floor = default;
        if (_playerMovement == null) CachePlayerComponents();
        // Sample the player's support at foot level, not the platform overhead.
        if (_playerMovement == null || !_playerMovement.TryGetGroundSupport(out Collider support)
            || !support.Raycast(new Ray(Player.position + Vector3.up * 2f, Vector3.down), out RaycastHit hit, 4f))
            return false;
        floor = hit.point;
        return true;
    }

    private bool TrySampleChaseFloor(Vector3 point, float referenceY, out Vector3 floor) =>
        SpawnGroundUtility.TrySampleGround(point, referenceY, _chaseGroundTolerance, _groundMask, 0,
            _chaseGroundTolerance + .05f, 2f * _chaseGroundTolerance + .1f, 0f,
            out _, out floor, out Vector3 normal) && normal.y >= .65f
        && Mathf.Abs(floor.y - referenceY) <= _chaseGroundTolerance;

    private bool TryChaseStep(Vector3 floor, Vector3 heading, float step, out Vector3 next)
    {
        if (!TrySampleChaseFloor(floor + heading * step, floor.y, out next)
            || (_attackState == AttackState.Chase && Mathf.Abs(next.y - _chaseOrigin.y) > _maxGroundHeightDelta))
            return false;

        Vector3 from = floor + Vector3.up * _chaseHeight;
        Vector3 delta = next + Vector3.up * _chaseHeight - from;
        return !Physics.SphereCast(from, .6f, delta.normalized, out _, delta.magnitude + .3f,
            _groundMask, QueryTriggerInteraction.Ignore);
    }

    private void BeginTelegraph()
    {
        _attackState = AttackState.Jump;
        Vector3 previousSurface = _surfacePosition;
        _state = State.Telegraph;
        _stateTimer = _telegraphDuration;

        Vector3 playerPos = Player.position;
        if (!TryGetGroundPoint(new Vector3(playerPos.x, transform.position.y, playerPos.z), out _emergeOriginGround))
            _emergeOriginGround = playerPos;

        _surfacePosition = _emergeOriginGround;
        PlaceUndergroundAt(_emergeOriginGround);

        ClearTelegraph();
        _activeTelegraph = AttackTelegraphVfx.Spawn(_emergeOriginGround, _attackRadius, _telegraphDuration, _telegraphColor);
        if (_activeTelegraph != null) _activeTelegraph.Tempo = () => this != null ? EnrageSpeed : 1f;
        SpawnUndergroundDebris(_emergeOriginGround);
        _undergroundTrail?.BeginBridge(previousSurface, _emergeOriginGround, _groundMask, _debrisGroundSupport);
    }

    private void BeginJump()
    {
        _attackState = AttackState.Jump;
        _undergroundTrail?.EndTravel(finishBridge: true);
        SnapshotPlayerGroundAtJump(out _playerSnapshotGround);
        _landingPoint = _playerSnapshotGround;
        EnforceMinimumFallDistance();
        _apexPoint = CalculateApexPoint(_emergeOriginGround, _landingPoint);

        _surfacePosition = _emergeOriginGround;
        ExitBurrow();

        _state = State.Jump;
        _spitTimer = 0f;
        _airborneHitTimer = 0f;
        _landingImpactApplied = false;
        float authoredAscentDistance = Vector3.Distance(_emergeOriginGround, _apexPoint);
        _flightPath.Configure(_emergeOriginGround, _apexPoint, _landingPoint,
            _rigAnimation != null ? _rigAnimation.BodyLength : 12f * Mathf.Abs(transform.lossyScale.y));
        _apexPoint = _flightPath.ApexPosition;
        // The rounded route is longer than the former direct ascent. Preserve its nominal
        // duration so the existing spit interval has the same firing window.
        _ascentPathSpeedMultiplier = _flightPath.ApexDistance
            / Mathf.Max(0.01f, authoredAscentDistance);
        _fallPathSpeedMultiplier = (_flightPath.Length - _flightPath.ApexDistance) / _flightPath.AuthoredFallDistance;
        _flightDistance = 0f;
        transform.SetPositionAndRotation(_flightPath.GetPosition(0f), _flightPath.GetRotation(0f));
        _rigAnimation?.BeginJump();
    }

    private void EnforceMinimumFallDistance()
    {
        Vector3 planar = _landingPoint - _emergeOriginGround;
        planar.y = 0f;
        float dist = planar.magnitude;

        Vector3 dir = dist > 0.0001f ? planar / dist : GetRandomPlanarDirection();

        if (dist >= _minFallDistanceFromOrigin)
            return;

        Vector3 pushed = _emergeOriginGround + dir * _minFallDistanceFromOrigin;
        if (TryGetGroundPoint(pushed, out Vector3 ground))
            _landingPoint = ground;
        else
        {
            _landingPoint = pushed;
            _landingPoint.y = _emergeOriginGround.y;
        }
    }

    private static Vector3 GetRandomPlanarDirection()
    {
        float angle = Random.Range(0f, 360f);
        return Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
    }

    private void SnapshotPlayerGroundAtJump(out Vector3 ground)
    {
        Vector3 playerPos = Player.position;
        if (!TryGetGroundPoint(new Vector3(playerPos.x, transform.position.y, playerPos.z), out ground))
            ground = playerPos;
    }

    private Vector3 CalculateApexPoint(Vector3 origin, Vector3 landing)
    {
        Vector3 planarDelta = landing - origin;
        planarDelta.y = 0f;

        Vector3 apex = origin;
        if (planarDelta.sqrMagnitude > 0.0001f)
            apex += planarDelta.normalized * (planarDelta.magnitude * _apexHorizontalLead);

        float groundY = Mathf.Max(origin.y, landing.y);
        apex.y = groundY + _jumpArcHeight;
        return apex;
    }

    private void TickSpitDuringJump()
    {
        if (_corrosiveSlimeAreaPrefab == null)
            return;

        _spitTimer -= BossDelta;
        if (_spitTimer > 0f)
            return;

        _spitTimer = _spitInterval;
        FireSpitBurst();
    }

    private void FireSpitBurst()
    {
        Vector3 origin = GetHeadWorldPosition();
        Vector3 toTarget = _landingPoint - origin;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.0001f)
            toTarget = transform.up;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.0001f)
            toTarget = Vector3.forward;
        toTarget.Normalize();

        int count = Mathf.Max(1, _spitProjectilesPerBurst);
        float halfSpread = _spitSpreadDegrees * 0.5f;

        for (int i = 0; i < count; i++)
        {
            float t = count == 1 ? 0.5f : i / (float)(count - 1);
            float angle = Mathf.Lerp(-halfSpread, halfSpread, t);
            Vector3 dir = Quaternion.AngleAxis(angle, Vector3.up) * toTarget;
            Vector3 landing = origin + dir * Random.Range(_spitLandingRadius * 0.35f, _spitLandingRadius);

            if (TryGetGroundPoint(new Vector3(landing.x, origin.y, landing.z), out Vector3 ground))
                landing = ground;

            CorrosiveSpitProjectile.Launch(
                _corrosiveSlimeAreaPrefab,
                origin,
                landing,
                _spitTravelTime / EnrageSpeed,
                _spitArcHeight,
                _spitCollisionRadius,
                EnemyOutgoingDamageScale.ResolveMultiplier(this));
        }
    }

    private void TickAirborneHit()
    {
        if (_airborneHitTimer > 0f)
        {
            _airborneHitTimer -= BossDelta;
            return;
        }

        if (_playerHealth == null)
            CachePlayerComponents();

        if (_playerHealth == null)
            return;

        Vector3 toPlayer = Player.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > _airborneHitRadius * _airborneHitRadius)
            return;

        _playerHealth.TakeDamage(EnemyOutgoingDamageScale.ScaleFrom(this, _emergeDamage));
        PlayerCombatHooks.TryPush(transform.position, _emergePushForce);
        _airborneHitTimer = _airborneHitCooldown;
    }

    private void ApplyLandingImpact()
    {
        if (_landingImpactApplied)
            return;

        _landingImpactApplied = true;
        ExplosionRadiusVfx.Spawn(_landingPoint, _attackRadius);
        GigaWormGroundBurstVfx.SpawnEntry(_landingPoint);

        if (_playerHealth == null)
            CachePlayerComponents();

        if (_playerHealth == null)
            return;

        Vector3 offset = Player.position - _landingPoint;
        offset.y = 0f;
        if (offset.sqrMagnitude <= _attackRadius * _attackRadius)
        {
            _playerHealth.TakeDamage(EnemyOutgoingDamageScale.ScaleFrom(this, _emergeDamage));
            PlayerCombatHooks.TryPush(_landingPoint, _emergePushForce);
        }
    }

    /// <summary>Moves the head along one continuous arch; the rig samples the same path behind it.</summary>
    private void AdvanceAlongFlight(float speed, float phaseEnd)
    {
        float next = Mathf.Min(phaseEnd, _flightDistance + speed * DebugSpeedTool.EnemyScale * TravelDelta);
        float angle = Quaternion.Angle(transform.rotation, _flightPath.GetRotation(next));
        float allowedAngle = _airTiltSpeed * DebugSpeedTool.EnemyScale * TravelDelta;
        if (angle > allowedAngle && angle > 0.0001f)
            next = Mathf.Lerp(_flightDistance, next, allowedAngle / angle);
        _flightDistance = next;
        transform.SetPositionAndRotation(_flightPath.GetPosition(next), _flightPath.GetRotation(next));
    }

    private Vector3 GetHeadWorldPosition()
    {
        float halfBodyLength = Mathf.Max(0.5f, transform.localScale.y * 0.45f);
        return transform.position + transform.up * halfBodyLength;
    }

    /// <summary>Base reward position; the pickup applies its usual lift above this anchor.</summary>
    public Vector3 GetRewardDropPosition()
    {
        // The diving head can be far below the ground while the tail is still visible.
        // Its resolved entry point remains the accessible reward surface for this jump.
        if (_attackState == AttackState.Chase)
            return _chaseFloor;
        if (_state == State.ReturnUnderground)
            return _landingPoint;
        if (_state == State.Jump || _state == State.Fall)
            return transform.position;

        // Hidden hunting moves away from the last landing point. Resolve the current XZ,
        // with the normal hunt depth as fallback instead of a stale cached surface.
        if (TryGetGroundPoint(transform.position, out Vector3 ground))
            return ground;
        return transform.position + Vector3.up * _buryDepth;
    }

    private void PlaceUndergroundAt(Vector3 surfaceGround)
    {
        _surfacePosition = surfaceGround;
        transform.position = surfaceGround - Vector3.up * _buryDepth;
    }

    private void MoveUndergroundTowardPlayer()
    {
        Vector3 target = Player.position;
        Vector3 pos = transform.position;
        Vector3 planarDelta = new Vector3(target.x - pos.x, 0f, target.z - pos.z);
        float step = _undergroundMoveSpeed * DebugSpeedTool.EnemyScale * TravelDelta;

        if (planarDelta.sqrMagnitude > step * step)
            pos += planarDelta.normalized * step;
        else
        {
            pos.x = target.x;
            pos.z = target.z;
        }

        SnapUndergroundPosition(ref pos);
        transform.position = pos;

        _undergroundTrail?.Track(_surfacePosition, _groundMask, _debrisGroundSupport);

        _distanceSinceLastBurst += step;
        if (_distanceSinceLastBurst >= _groundBurstIntervalMeters)
        {
            _distanceSinceLastBurst = 0f;
            if (TryGetGroundPoint(pos, out Vector3 ground))
                SpawnUndergroundDebris(ground);
        }
    }

    private void SpawnUndergroundDebris(Vector3 surfacePoint)
    {
        if (_playerMovement != null && _playerMovement.TryGetGroundSupport(out Collider support))
            _debrisGroundSupport = support;
        GigaWormGroundBurstVfx.SpawnOnSurface(surfacePoint, _groundMask, _debrisGroundSupport);
    }

    private void SnapUndergroundToGround()
    {
        Vector3 pos = transform.position;
        SnapUndergroundPosition(ref pos);
        transform.position = pos;
        _surfacePosition = pos + Vector3.up * _buryDepth;
    }

    private void SnapUndergroundPosition(ref Vector3 pos)
    {
        if (TryGetGroundPoint(pos, out Vector3 ground))
        {
            _surfacePosition = ground;
            pos.y = ground.y - _buryDepth;
        }
    }

    private bool CanSensePlayerOnSameGround()
    {
        if (_playerMovement == null)
            CachePlayerComponents();

        if (_playerMovement == null || !_playerMovement.IsGroundedOnSurface)
            return false;

        if (!TryGetGroundPoint(transform.position, out Vector3 wormGround))
            return false;

        if (!TryGetGroundPoint(Player.position, out Vector3 playerGround))
            return false;

        Vector3 delta = playerGround - wormGround;
        delta.y = 0f;
        if (delta.sqrMagnitude > _sameGroundRadius * _sameGroundRadius)
            return false;

        return Mathf.Abs(playerGround.y - wormGround.y) <= _maxGroundHeightDelta;
    }

    private bool TryGetGroundPoint(Vector3 sample, out Vector3 groundPoint)
    {
        Vector3 origin = new Vector3(sample.x, sample.y + 30f, sample.z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 80f, _groundMask, QueryTriggerInteraction.Ignore))
        {
            groundPoint = hit.point;
            return true;
        }

        groundPoint = sample;
        return false;
    }

    private void EnterBurrow()
    {
        if (_health != null)
            _health.SetInvincible(true);

        SetGenericMovement(false);
        SetCollidersEnabled(false);
        SetRenderersEnabled(false);
        _rigAnimation?.EnterBurrow();

        if (_registryMember != null)
            _registryMember.enabled = false;
        else
            EnemyRegistry.Unregister(transform);

        if (_characterController != null)
            _characterController.enabled = false;

        SnapUndergroundToGround();
    }

    private void ExitBurrow()
    {
        if (_health != null)
            _health.SetInvincible(false);

        SetCollidersEnabled(true);
        SetRenderersEnabled(true);

        if (_registryMember != null)
            _registryMember.enabled = true;
        else
            EnemyRegistry.Register(transform);

        if (_characterController != null)
            _characterController.enabled = false;

        transform.position = _surfacePosition;
    }

    private void ExitBurrowVisualOnly()
    {
        SetCollidersEnabled(true);
        SetRenderersEnabled(true);

        if (_health != null)
            _health.SetInvincible(false);

        if (_registryMember != null && !_registryMember.enabled)
            _registryMember.enabled = true;
    }

    private void SetCollidersEnabled(bool enabled)
    {
        if (_colliders == null)
            return;

        for (int i = 0; i < _colliders.Length; i++)
        {
            if (_colliders[i] != null)
                _colliders[i].enabled = enabled;
        }
    }

    private void SetRenderersEnabled(bool enabled)
    {
        if (_renderers == null)
            return;

        for (int i = 0; i < _renderers.Length; i++)
        {
            if (_renderers[i] != null)
                _renderers[i].enabled = enabled;
        }
    }

    private void ClearTelegraph()
    {
        if (_activeTelegraph != null)
        {
            Destroy(_activeTelegraph.gameObject);
            _activeTelegraph = null;
        }
    }
}
