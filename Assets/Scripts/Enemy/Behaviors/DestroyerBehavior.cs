using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Boss Destroyer: Hunt (camina lento, dispara misiles seeking) y Suction (al cruzar 75%, 50% y
/// 25% de vida, una vez cada umbral; inmune total, succiona jugador y swarm hacia la boca, come
/// enemigos y se cura). Ver docs/boss-destroyer.md para el diseño completo.
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class DestroyerBehavior : EnemyBehaviorBase
{
    private enum State
    {
        Hunt,
        Suction
    }

    [Header("Fase de succión")]
    [SerializeField, Tooltip("Umbrales de vida (CurrentHealth/MaxHealth) que disparan succión, en orden descendente. Cada uno se consume una sola vez.")]
    private float[] _suctionHealthThresholds = { 0.75f, 0.50f, 0.25f };

    [Header("Hunt - Misiles")]
    [SerializeField] private Transform _leftEyeMuzzle;
    [SerializeField] private Transform _rightEyeMuzzle;
    [SerializeField] private GameObject _missilePrefab;
    [SerializeField, Min(0.1f)] private float _missileIntervalMin = .8f;
    [SerializeField, Min(0.1f)] private float _missileIntervalMax = 1.6f;
    [SerializeField, Min(1)] private int _missileDamage = 12;
    [SerializeField, Min(0.1f)] private float _missileSpeed = 10f;
    [SerializeField, Min(0f)] private float _missileTurnRateDegPerSec = 90f;

    [Header("Succión - Boca y pull")]
    [SerializeField] private Transform _mouth;
    [SerializeField] private DestroyerSuctionVfx _suctionVfx;
    [SerializeField] private DestroyerMouthWeakPoint _weakPoint;
    [SerializeField, Min(0f), Tooltip("Aceleración continua de succión aplicada al jugador (PlayerCombatHooks.TryPull).")]
    private float _playerPullAcceleration = 14f;
    [SerializeField, Min(0f), Tooltip("Unidades por segundo a las que se arrastra al swarm hacia la boca.")]
    private float _swarmPullSpeed = 6f;

    [Header("Succión - Comer swarm")]
    [SerializeField, Min(0f)] private float _eatRadius = 2.5f;
    [SerializeField, Range(0f, 1f), Tooltip("Porcentaje de MaxHealth curado por cada enemigo comido.")]
    private float _healPercentPerEnemyEaten = 0.02f;

    [Header("Succión - Tragar al jugador")]
    [SerializeField, Min(0f)] private float _swallowRadius = 2.2f;
    [SerializeField, Min(1)] private int _swallowDamage = 40;
    [SerializeField, Min(0f)] private float _swallowKnockback = 35f;
    [SerializeField, Range(0f, 1f), Tooltip("Porcentaje de MaxHealth curado al tragar al jugador.")]
    private float _healPercentOnSwallow = 0.15f;

    [Header("Succión - Weak point")]
    [SerializeField, Range(0f, 1f), Tooltip("Porcentaje de MaxHealth de daño al cuerpo cuando se destruye el weak point.")]
    private float _weakPointDestroyedDamagePercent = 0.20f;

    [Header("Succión - Seguridad")]
    [SerializeField, Min(1f), Tooltip("Si nadie llega a la boca ni se rompe el weak point, corta la succión igual (evita softlock).")]
    private float _maxSuctionDuration = 15f;

    [Header("Jaw")]
    [SerializeField] private Transform _jaw;
    [SerializeField] private Transform _upperLip;
    [SerializeField, Range(0f, 45f)] private float _upperLipOpenAngle = 25f;
    [SerializeField, Range(0f, 90f)] private float _jawOpenAngle = 60f;
    [SerializeField, Min(.01f)] private float _jawOpenSeconds = .22f;
    [SerializeField, Min(.01f)] private float _jawCloseSeconds = .18f;

    private Quaternion _jawClosed;
    private Quaternion _upperLipClosed;
    private float _jawOpenness;
    private readonly List<Transform> _swarmScratch = new List<Transform>(64);

    [SerializeField, Min(0f)] private float _enrageStartingBonus = .10f;
    [SerializeField, Min(0f)] private float _enrageMaximumBonus = .50f;
    private EnemyHealth _health;
    private Animator _animator;
    private float _normalAnimatorSpeed;
    private bool _animatorAdjusted;
    public float EnrageSpeed => VictoryBossTempo.Resolve(_health, false, _enrageStartingBonus, _enrageMaximumBonus);
    internal bool CanAnimateWalk => _state == State.Hunt && _health != null && _health.CurrentHealth > 0 && !EmergenceBlocksGameplay;
    private float BossDelta => Time.deltaTime * EnrageSpeed;
    private State _state;
    private int _nextSuctionThresholdIndex;
    private float _missileTimer;
    private bool _fireFromRightEye;
    private float _suctionTimer;

    protected override void Awake()
    {
        base.Awake();
        _health = GetComponent<EnemyHealth>();
        _animator = GetComponentInChildren<Animator>();
        if (_jaw != null) _jawClosed = _jaw.localRotation;
        if (_upperLip != null) _upperLipClosed = _upperLip.localRotation;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _state = State.Hunt;
        ResetSuctionPresentation();
        if (_health != null) _health.OnDied += ResetSuctionPresentation;
        if (_animator != null) _normalAnimatorSpeed = _animator.speed;
        _nextSuctionThresholdIndex = 0;
        _fireFromRightEye = false;
        _missileTimer = NextMissileDelay();
        _suctionTimer = 0f;

        if (_weakPoint != null)
        {
            _weakPoint.Deactivate();
            _weakPoint.OnWeakPointDestroyed += HandleWeakPointDestroyed;
        }
    }

    private void OnDisable()
    {
        if (_animatorAdjusted && _animator != null) _animator.speed = _normalAnimatorSpeed;
        _animatorAdjusted = false;
        if (_health != null) _health.OnDied -= ResetSuctionPresentation;
        ResetSuctionPresentation();
        if (_weakPoint != null)
            _weakPoint.OnWeakPointDestroyed -= HandleWeakPointDestroyed;
    }

    private void Update()
    {
        if (Player == null || _health == null)
            return;

        if (_animator != null && (EnrageSpeed > 1f || _animatorAdjusted))
        {
            _animator.speed = _normalAnimatorSpeed * EnrageSpeed;
            _animatorAdjusted = EnrageSpeed > 1f;
        }
        switch (_state)
        {
            case State.Hunt:
                TickHunt();
                break;
            case State.Suction:
                TickSuction();
                break;
        }

        TickJaw(BossDelta);
    }

    private void TickJaw(float delta)
    {
        if (_jaw == null || _health.CurrentHealth <= 0) return;
        bool open = _state == State.Suction;
        float goal = open ? 1f : 0f;
        if (_jawOpenness == goal) return;
        float duration = open ? _jawOpenSeconds : _jawCloseSeconds;
        _jawOpenness = Mathf.MoveTowards(_jawOpenness, goal, delta / Mathf.Max(.01f, duration));
        float easedOpenness = Mathf.SmoothStep(0f, 1f, _jawOpenness);
        _jaw.localRotation = _jawClosed * Quaternion.AngleAxis(_jawOpenAngle * easedOpenness, Vector3.right);
        if (_upperLip != null)
            _upperLip.localRotation = _upperLipClosed * Quaternion.AngleAxis(-_upperLipOpenAngle * easedOpenness, Vector3.right);
    }

    private void ResetSuctionPresentation()
    {
        _suctionVfx?.Clear();
        _jawOpenness = 0f;
        if (_jaw != null) _jaw.localRotation = _jawClosed;
        if (_upperLip != null) _upperLip.localRotation = _upperLipClosed;
    }

    private void FixedUpdate()
    {
        if (_state != State.Suction || Player == null || _health == null || _suctionTimer >= _maxSuctionDuration)
            return;
        Vector3 mouthPos = _mouth != null ? _mouth.position : transform.position;
        PlayerCombatHooks.TryPull(mouthPos, _playerPullAcceleration * EnrageSpeed);
    }

    private void TickHunt()
    {
        _missileTimer -= BossDelta;
        if (_missileTimer <= 0f)
        {
            FireMissile();
            _missileTimer = NextMissileDelay();
        }

        if (ShouldBeginSuction())
            BeginSuction();
    }

    private float NextMissileDelay()
    {
        float min = Mathf.Max(.1f, _missileIntervalMin);
        return UnityEngine.Random.Range(min, Mathf.Max(min, _missileIntervalMax));
    }

    private void FireMissile()
    {
        Transform muzzle = _fireFromRightEye ? _rightEyeMuzzle : _leftEyeMuzzle;
        Transform target = Player;
        if (_missilePrefab == null || muzzle == null || target == null)
            return;

        Vector3 dir = target.position - muzzle.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
            dir = transform.forward;
        dir.Normalize();

        EnemySeekingMissile.Launch(_missilePrefab, muzzle.position, dir, target, EnemyOutgoingDamageScale.ScaleFrom(this, _missileDamage), _missileSpeed * EnrageSpeed, _missileTurnRateDegPerSec * EnrageSpeed);
        _fireFromRightEye = !_fireFromRightEye;
    }

    private bool ShouldBeginSuction()
    {
        if (_suctionHealthThresholds == null || _suctionHealthThresholds.Length == 0)
            return false;

        if (_nextSuctionThresholdIndex >= _suctionHealthThresholds.Length || _health.MaxHealth <= 0)
            return false;

        float ratio = (float)_health.CurrentHealth / _health.MaxHealth;
        return ratio <= _suctionHealthThresholds[_nextSuctionThresholdIndex];
    }

    private void BeginSuction()
    {
        _nextSuctionThresholdIndex++;
        _state = State.Suction;
        _suctionTimer = 0f;

        SetGenericMovement(false);
        _health.SetInvincible(true, blockDot: true);
        _suctionVfx?.StartFlow();

        if (_weakPoint != null)
            _weakPoint.Reactivate();
    }

    private void TickSuction()
    {
        _suctionTimer += BossDelta;
        if (_suctionTimer >= _maxSuctionDuration)
        {
            EndSuction();
            return;
        }

        Vector3 mouthPos = _mouth != null ? _mouth.position : transform.position;

        PullAndEatSwarm(mouthPos);
        CheckPlayerSwallowed(mouthPos);
    }

    private void PullAndEatSwarm(Vector3 mouthPos)
    {
        int count = EnemyRegistry.CollectActive(_swarmScratch);
        for (int i = 0; i < count; i++)
        {
            Transform t = _swarmScratch[i];
            if (t == null || t == transform || IsBossTransform(t) || EnemyEmergence.BlocksGameplay(t))
                continue;

            Vector3 toMouth = mouthPos - t.position;
            float dist = toMouth.magnitude;
            if (dist <= _eatRadius)
            {
                TryEatEnemy(t);
                continue;
            }

            Vector3 dir = toMouth / Mathf.Max(dist, 0.0001f);
            float step = _swarmPullSpeed * BossDelta;
            if (t.TryGetComponent(out CharacterController cc) && cc.enabled)
                cc.Move(dir * step);
            else
                t.position += dir * step;
        }
    }

    private void TryEatEnemy(Transform t)
    {
        EnemyHealth enemyHealth = t.GetComponentInParent<EnemyHealth>();
        if (enemyHealth == null || enemyHealth.CurrentHealth <= 0)
            return;

        if (!enemyHealth.ApplyDamage(enemyHealth.CurrentHealth))
            return;

        _health.Heal(Mathf.RoundToInt(_health.MaxHealth * _healPercentPerEnemyEaten));
    }

    private void CheckPlayerSwallowed(Vector3 mouthPos)
    {
        Vector3 toPlayer = Player.position - mouthPos;
        if (toPlayer.magnitude > _swallowRadius)
            return;

        PlayerHealth playerHealth = Player.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null)
            playerHealth.TakeDamage(EnemyOutgoingDamageScale.ScaleFrom(this, _swallowDamage));

        PlayerCombatHooks.TryPush(mouthPos, _swallowKnockback);
        _health.Heal(Mathf.RoundToInt(_health.MaxHealth * _healPercentOnSwallow));
        EndSuction();
    }

    private void HandleWeakPointDestroyed()
    {
        _health.SetInvincible(false);
        int damage = Mathf.Max(1, Mathf.RoundToInt(_health.MaxHealth * _weakPointDestroyedDamagePercent));
        _health.ApplyDamage(damage);
        EndSuction();
    }

    private void EndSuction()
    {
        if (_state != State.Suction)
            return;

        _state = State.Hunt;
        _suctionVfx?.StopFlow();
        _missileTimer = NextMissileDelay();

        if (_weakPoint != null)
            _weakPoint.Deactivate();

        _health.SetInvincible(false);
        SetGenericMovement(true);
    }

    private static bool IsBossTransform(Transform t)
    {
        Transform root = t.root;
        return root != null && root.name.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
