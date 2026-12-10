using UnityEngine;

/// <summary>
/// Comportamiento de embestida parametrizable, compartido por Chaser Bot y Shocker
/// Bot. Persigue (usando el follower generico) y, al entrar en distancia, se frena,
/// carga (telegraph) y hace un dash recto super rapido. Si impacta: dano + empuje
/// (hook). Si no logra alcanzar al jugador en un tiempo dado, "overheatea" y se
/// ralentiza. Con <see cref="_overcharged"/> (Shocker) añade dano de descarga +
/// stun (hook) al chocar y un cooldown post-choque mayor.
/// </summary>
public class ChargerEnemyBehavior : EnemyBehaviorBase
{
    private enum State { Chase, Charging, Dashing, Recover, Overheat }

    // Read-only presentation: the animation follows these phases; it never advances combat.
    public enum PresentationPhase { Chase, Charging, Dashing, Recover, Overheat }
    public PresentationPhase CurrentPresentationPhase => (PresentationPhase)_state;
    internal bool IsRecoveringFromCrash => isActiveAndEnabled && _state == State.Recover && _stateTimer > 0f;
    public float PresentationElapsedSeconds => _state switch
    {
        State.Charging => Mathf.Max(0f, _chargeSeconds - _stateTimer),
        State.Dashing => Mathf.Max(0f, _dashDuration - _stateTimer),
        State.Recover => Mathf.Max(0f, RecoverySeconds - _stateTimer),
        State.Overheat => Mathf.Max(0f, _overheatSeconds - _stateTimer),
        _ => 0f
    };
    public float PresentationNormalizedProgress => _state switch
    {
        State.Charging => Fraction(PresentationElapsedSeconds, _chargeSeconds),
        State.Dashing => Mathf.Max(Fraction(PresentationElapsedSeconds, _dashDuration), Fraction(_dashTravelled, _dashMaxDistance)),
        State.Recover => Fraction(PresentationElapsedSeconds, RecoverySeconds),
        State.Overheat => Fraction(PresentationElapsedSeconds, _overheatSeconds),
        _ => 0f
    };
    private float RecoverySeconds => _overcharged ? _postCrashCooldown : Mathf.Min(0.6f, _postCrashCooldown);
    private static float Fraction(float elapsed, float duration) => duration > 0f ? Mathf.Clamp01(elapsed / duration) : 1f;

    [Header("Enganche / carga")]
    [SerializeField, Min(0.5f), Tooltip("Distancia a la que se frena y empieza a cargar el dash.")]
    private float _lockInDistance = 5f;
    [SerializeField, Min(0f), Tooltip("Telegraph: tiempo cargando antes de lanzar el dash.")]
    private float _chargeSeconds = 1f;
    [SerializeField, Min(60f)] private float _rotationSpeed = 540f;

    [Header("Dash")]
    [SerializeField, Min(1f)] private float _dashSpeed = 30f;
    [SerializeField, Min(0.05f)] private float _dashDuration = 0.5f;
    [SerializeField, Min(0.5f)] private float _dashMaxDistance = 12f;
    [SerializeField, Min(0.2f), Tooltip("Distancia al jugador que cuenta como impacto del dash.")]
    private float _contactRadius = 1.5f;
    [SerializeField, Min(1)] private int _hitDamage = 12;
    [SerializeField, Min(0f), Tooltip("Fuerza de empuje al jugador (hook). Chaser debe empujar mucho más que el contacto genérico.")]
    private float _pushForce = 20f;

    [Header("Overheat (no alcanza al jugador)")]
    [SerializeField, Min(0.5f), Tooltip("Si no impacta en este tiempo desde que engancha, overheatea.")]
    private float _maxEngageSeconds = 5f;
    [SerializeField, Min(0.1f)] private float _overheatSeconds = 2.5f;
    [SerializeField, Min(0f), Tooltip("Velocidad reducida al moverse durante el overheat.")]
    private float _overheatSpeed = 1f;

    [Header("Shocker (overcargado)")]
    [SerializeField, Tooltip("Activa descarga (dano extra) + stun al chocar y cooldown mayor.")]
    private bool _overcharged;
    [SerializeField, Min(0)] private int _dischargeDamage = 8;
    [SerializeField, Min(0f)] private float _stunSeconds = 1f;
    [SerializeField, Min(0f)] private float _postCrashCooldown = 1.5f;

    private State _state;
    private float _stateTimer;
    private Vector3 _dashDir;
    private float _dashTravelled;
    private float _committedDashSpeed;
    private ChargerChargeLaneVfx _chargeLane;
    private EnemyHealth _health;
    private EnemyHitFeedback _hitFeedback;
    private bool _engaged;
    private float _engageStartTime;
    private PlayerHealth _playerHealth;

    protected override bool HasApproachMovementProfile => true;
    protected override EnemyMovementProfile ApproachMovementProfile => EnemyMovementProfile.ChargerApproach;

    protected override void OnEnable()
    {
        base.OnEnable();
        SetGenericMovement(true);
        _state = State.Chase;
        _engaged = false;
        _stateTimer = 0f;
        CachePlayerHealth();
        _health = GetComponent<EnemyHealth>();
        if (_health != null) _health.OnDied += ClearCombatPresentation;
        HideChargeLane();
    }

    private void OnDisable()
    {
        if (_health != null) _health.OnDied -= ClearCombatPresentation;
        ClearCombatPresentation();
        SetGenericMovement(true);
    }

    public override void OnPoolDespawn()
    {
        ClearCombatPresentation();
        base.OnPoolDespawn();
    }

    private void ClearCombatPresentation()
    {
        HideChargeLane();
        if (_hitFeedback != null)
            _hitFeedback.SetStunned(false);
    }

    private void HideChargeLane()
    {
        if (_chargeLane != null) _chargeLane.Hide();
    }

    private void ShowChargeLane(float progress)
    {
        if (_chargeSeconds <= 0f) return;
        if (_chargeLane == null)
            _chargeLane = ChargerChargeLaneVfx.Create(transform);
        _chargeLane.Show(transform.position, _dashDir,
            Mathf.Min(_dashMaxDistance, _committedDashSpeed * _dashDuration), _contactRadius, progress);
    }

    private void CachePlayerHealth()
    {
        Transform player = Player;
        if (player != null)
            _playerHealth = player.GetComponentInParent<PlayerHealth>();
    }

    private void Update()
    {
        if (EmergenceBlocksGameplay || Player == null || (_health != null && _health.CurrentHealth <= 0))
        {
            HideChargeLane();
            return;
        }

        if (GameplayPause.IsUiPaused) return;

        if (EnemyVerticalEngagement.IsDisengaged(this))
        {
            HideChargeLane();
            SetGenericMovement(false);
            return;
        }

        switch (_state)
        {
            case State.Chase:
                TickChase();
                break;
            case State.Charging:
                TickCharging(Time.deltaTime);
                break;
            case State.Dashing:
                TickDashing(Time.deltaTime);
                break;
            case State.Recover:
                TickRecover();
                break;
            case State.Overheat:
                TickOverheat();
                break;
        }
    }

    private void TickChase()
    {
        if (_engaged && Time.time - _engageStartTime >= _maxEngageSeconds)
        {
            EnterOverheat();
            return;
        }

        if (PlanarDistanceToPlayer() <= _lockInDistance)
        {
            if (!_engaged)
            {
                _engaged = true;
                _engageStartTime = Time.time;
            }

            SetGenericMovement(false);
            _state = State.Charging;
            _stateTimer = _chargeSeconds;
            _dashDir = PlanarDirectionToPlayer();
            if (_dashDir.sqrMagnitude < 0.0001f)
                _dashDir = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (_dashDir.sqrMagnitude < 0.0001f) _dashDir = Vector3.forward;
            _committedDashSpeed = Mathf.Max(0f, _dashSpeed * DebugSpeedTool.EnemyScale * SpawnMovementScale);
            ShowChargeLane(0f);
        }
    }

    private void TickCharging(float deltaTime)
    {
        FacePlanar(_dashDir, _rotationSpeed);

        _stateTimer -= deltaTime;
        ShowChargeLane(PresentationNormalizedProgress);
        if (_stateTimer > 0f)
            return;

        _dashTravelled = 0f;
        _state = State.Dashing;
        _stateTimer = _dashDuration;
    }

    private void TickDashing(float deltaTime)
    {
        // Show the completed indicator on the launch transition, then clear it
        // before the first move. Hit-stop must not move the enemy or test contact.
        HideChargeLane();
        if (deltaTime <= 0f) return;
        float step = Mathf.Min(Mathf.Max(0f, _dashMaxDistance - _dashTravelled),
            _committedDashSpeed * Mathf.Min(deltaTime, Mathf.Max(0f, _stateTimer)));
        transform.position += _dashDir * step;
        _dashTravelled += step;

        if (PlanarDistanceToPlayer() <= _contactRadius)
        {
            OnCrash();
            return;
        }

        _stateTimer -= deltaTime;
        if (_stateTimer <= 0f || _dashTravelled >= _dashMaxDistance)
        {
            if (Time.time - _engageStartTime >= _maxEngageSeconds)
                EnterOverheat();
            else
            {
                SetGenericMovement(true);
                _state = State.Chase;
            }
        }
    }

    private void OnCrash()
    {
        if (_playerHealth == null)
            CachePlayerHealth();

        int damage = EnemyOutgoingDamageScale.ScaleFrom(this, _hitDamage + (_overcharged ? _dischargeDamage : 0));
        if (_playerHealth != null)
            _playerHealth.TakeDamage(damage);

        PlayerCombatHooks.TryPush(transform.position, _pushForce);
        if (_overcharged)
            PlayerCombatHooks.TryStun(_stunSeconds);

        _engaged = false;
        SetGenericMovement(false);
        _state = State.Recover;
        _stateTimer = RecoverySeconds;
        if (_stateTimer > 0f && EnemyReactionRuntime.Enabled)
        {
            if (_hitFeedback == null && !TryGetComponent(out _hitFeedback))
                _hitFeedback = gameObject.AddComponent<EnemyHitFeedback>();
            _hitFeedback.SetStunned(true);
        }
    }

    private void TickRecover()
    {
        FacePlanar(PlanarDirectionToPlayer(), _rotationSpeed * 0.5f);
        _stateTimer -= Time.deltaTime;
        if (_stateTimer <= 0f)
        {
            if (_hitFeedback != null)
                _hitFeedback.SetStunned(false);
            SetGenericMovement(true);
            _state = State.Chase;
        }
    }

    private void EnterOverheat()
    {
        _engaged = false;
        SetGenericMovement(false);
        _state = State.Overheat;
        _stateTimer = _overheatSeconds;
    }

    private void TickOverheat()
    {
        Vector3 dir = PlanarDirectionToPlayer();
        FacePlanar(dir, _rotationSpeed * 0.4f);
        if (dir.sqrMagnitude > 0.0001f)
            transform.position += dir * (_overheatSpeed * DebugSpeedTool.EnemyScale * Time.deltaTime);

        _stateTimer -= Time.deltaTime;
        if (_stateTimer <= 0f)
        {
            SetGenericMovement(true);
            _state = State.Chase;
        }
    }
}
