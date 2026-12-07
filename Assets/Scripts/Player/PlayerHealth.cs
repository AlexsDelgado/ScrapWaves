using System;
using System.Collections.Generic;
using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    [SerializeField, Min(1)] private int _maxHealth = 100;
    [SerializeField] private PlayerStats _playerStats;

    [SerializeField, Min(0f), Tooltip("Tras recibir daño, no se puede volver a dañar hasta pasados estos segundos (i-frames globales).")]
    private float _hitInvulnerabilitySeconds = 1.5f;

    [SerializeField]private int _currentHealth;
    [SerializeField, Min(0f), Tooltip("Segundos sin recibir dano antes de regenerar vida.")]
    private float _regenerationDelaySeconds = 5f;

    private float _invulnerableUntil;
    // Explicit pickup/ability protection also blocks burn; ordinary hit recovery does not.
    private float _grantedInvulnerabilityUntil;
    private float _lastDamageTime;
    private float _regenerationRemainder;
    private bool _isDead;
#if UNITY_EDITOR
    private bool _debugDamageImmune;

    public void SetDebugDamageImmunity(bool enabled)
    {
        _debugDamageImmune = enabled;
        if (enabled)
            ClearBurn();
    }
#endif

    private readonly List<Collider> _playerCollisionColliders = new();
    private readonly List<Collider> _enemyCollisionColliders = new();
    private readonly List<IgnoredEnemyCollisionPair> _ignoredEnemyCollisionPairs = new();

    private const float BurnTickInterval = 0.5f;
    private float _burnRemaining;
    private float _burnTickTimer;
    private int _burnDps;

    private int _shieldCharges;
    private int _maxShieldCharges;
    private float _shieldRechargeDelaySeconds;

    public int CurrentHealth => _currentHealth;
    public int MaxHealth => _maxHealth;
    public bool IsAlive => _currentHealth > 0 && !_isDead;

    /// <summary>Cargas de escudo actuales (Electromagnetic Shield). Cada una absorbe un impacto entero.</summary>
    public int ShieldCharges => _shieldCharges;
    public int MaxShieldCharges => _maxShieldCharges;

    /// <summary>Cambios en cargas de escudo (equipar/subir de nivel, consumir, recargar).</summary>
    public event Action OnShieldChanged;

    /// <summary>Se dispara una vez al llegar a 0 HP (para <see cref="GameManager"/>).</summary>
    public event System.Action OnPlayerDied;

    /// <summary>Fresh player activation or explicit QA reset; cancels phase-local exposure and pending objectives.</summary>
    public event Action OnReset;

    /// <summary>Blocks ordinary hits and enemy collisions; upper-level Overheat bypasses this protection.</summary>
    public bool IsInvulnerable => Time.time < _invulnerableUntil;
    public float InvulnerabilityRemaining => Mathf.Max(0f, _invulnerableUntil - Time.time);

    /// <summary>Explicit powerup/ability protection only; excludes automatic post-hit recovery.</summary>
    public float GrantedInvulnerabilityRemaining =>
        Mathf.Max(0f, Mathf.Min(_invulnerableUntil, _grantedInvulnerabilityUntil) - Time.time);

    private bool IsBurnProtected => Time.time < _grantedInvulnerabilityUntil ||
        (TemporaryPowerupController.Instance != null && TemporaryPowerupController.Instance.IsPowerupInvulnerable);

    public bool IsBurning => _burnRemaining > 0f;

    /// <summary>Cambios de vida actuales/máxima (daño, subida de max, etc.).</summary>
    public event Action OnHealthChanged;

    /// <summary>Actual HP restored by gameplay healing, including regeneration and lifesteal.
    /// Initialization, stat changes and QA resets do not emit healing feedback.</summary>
    public event Action<int> OnHealed;

    /// <summary>Daño directo (no burn); para flash de impacto en HUD.</summary>
    public event Action OnHitDamageTaken;
    public event Action<int> OnHealthLost;

    /// <summary>Grants pickup/ability protection against hits and burn, without shortening an existing grant.</summary>
    public void GrantInvulnerability(float seconds)
    {
        if (seconds <= 0f)
            return;

        _invulnerableUntil = Mathf.Max(_invulnerableUntil, Time.time + seconds);
        _grantedInvulnerabilityUntil = Mathf.Max(_grantedInvulnerabilityUntil, Time.time + seconds);
        SyncEnemyCollisionIgnores();
    }

    private PlayerStats Stats
    {
        get
        {
            if (_playerStats == null)
                _playerStats = GetComponent<PlayerStats>();
            return _playerStats;
        }
    }

    private void Awake()
    {
        if (_playerStats == null)
            _playerStats = GetComponent<PlayerStats>();

        if (_currentHealth <= 0)
            _currentHealth = _maxHealth;
    }

    /// <summary>
    /// Applies a signed maximum-health change. Positive changes heal by the amount gained;
    /// negative changes clamp current health to the new maximum.
    /// </summary>
    public void ApplyMaxHealthDelta(int delta)
    {
        if (delta == 0)
            return;

        int previousMax = _maxHealth;
        _maxHealth = Mathf.Max(1, _maxHealth + delta);
        int appliedDelta = _maxHealth - previousMax;

        if (appliedDelta > 0)
            _currentHealth = Mathf.Min(_maxHealth, _currentHealth + appliedDelta);
        else if (appliedDelta < 0)
            _currentHealth = Mathf.Min(_currentHealth, _maxHealth);

        OnHealthChanged?.Invoke();
    }

    /// <summary>Suma a vida maxima y cura la misma cantidad (mejoras de MaxHealth).</summary>
    public void ApplyMaxHealthIncrease(int delta)
    {
        if (delta > 0)
            ApplyMaxHealthDelta(delta);
    }

    /// <summary>
    /// Sincroniza el máximo de cargas de escudo y su delay de recarga (Electromagnetic Shield).
    /// Un aumento de máximo otorga la diferencia como cargas disponibles de inmediato.
    /// </summary>
    public void SetShieldConfig(int maxCharges, float rechargeDelaySeconds)
    {
        int previousMax = _maxShieldCharges;
        _maxShieldCharges = Mathf.Max(0, maxCharges);
        _shieldRechargeDelaySeconds = Mathf.Max(0f, rechargeDelaySeconds);

        if (_maxShieldCharges > previousMax)
            _shieldCharges += _maxShieldCharges - previousMax;

        _shieldCharges = Mathf.Clamp(_shieldCharges, 0, _maxShieldCharges);
        OnShieldChanged?.Invoke();
    }

    /// <summary>Restores every configured shield charge immediately.</summary>
    public void RefillShields()
    {
        _shieldCharges = _maxShieldCharges;
        OnShieldChanged?.Invoke();
    }

    /// <summary>Rellena vida al máximo (power-up Full Heal).</summary>
    public void HealToFull()
    {
        if (_isDead)
            return;

        int restored = Mathf.Max(0, _maxHealth - _currentHealth);
        _currentHealth = _maxHealth;
        ClearBurn();
        RefillShields();
        OnHealthChanged?.Invoke();
        if (restored > 0) OnHealed?.Invoke(restored);
    }

    private void OnEnable()
    {
        _isDead = false;
        _currentHealth = _maxHealth;
        _invulnerableUntil = 0f;
        _grantedInvulnerabilityUntil = 0f;
        _lastDamageTime = Time.time - _regenerationDelaySeconds;
        _regenerationRemainder = 0f;
        ClearBurn();
        ClearEnemyCollisionIgnores();
        OnHealthChanged?.Invoke();
        OnReset?.Invoke();
    }

    private void OnDisable()
    {
        ClearEnemyCollisionIgnores();
    }

    private void OnDestroy()
    {
        ClearEnemyCollisionIgnores();
    }

    private void Update()
    {
        SyncEnemyCollisionIgnores();

        if (_isDead)
            return;

        UpdateBurn(Time.deltaTime);
        ApplyRegeneration(Time.deltaTime, Time.time);
        TickShieldRecharge(Time.time);
    }

    private void TickShieldRecharge(float currentTime)
    {
        if (_maxShieldCharges <= 0 || _shieldCharges >= _maxShieldCharges)
            return;

        if (currentTime - _lastDamageTime < _shieldRechargeDelaySeconds)
            return;

        _shieldCharges = _maxShieldCharges;
        OnShieldChanged?.Invoke();
    }

    private void UpdateBurn(float deltaTime)
    {
        if (_burnRemaining <= 0f)
            return;

        _burnRemaining -= deltaTime;
        _burnTickTimer -= deltaTime;

        if (_burnTickTimer <= 0f)
        {
            // Consume suppressed ticks even when a long frame spans the end of a grant.
            // Keep the remaining fraction of the cadence without queuing protected damage.
            bool frameOverlapsProtection = IsBurnProtected ||
                (_grantedInvulnerabilityUntil != 0f && _grantedInvulnerabilityUntil > Time.time - deltaTime);
            _burnTickTimer = frameOverlapsProtection
                ? BurnTickInterval - Mathf.Repeat(-_burnTickTimer, BurnTickInterval)
                : _burnTickTimer + BurnTickInterval;
            int tickDamage = Mathf.Max(1, Mathf.RoundToInt(_burnDps * BurnTickInterval));
            ApplyBurnTick(tickDamage);
        }

        if (_burnRemaining <= 0f)
            ClearBurn();
    }

    /// <summary>
    /// Aplica una quemadura (DoT) por <paramref name="seconds"/> a <paramref name="dps"/> de daño
    /// por segundo. Ignora la recuperacion tras impactos, pero respeta la proteccion de powerup/arma.
    /// Refresca la duración (no apila) y conserva el dps más alto.
    /// </summary>
    public void ApplyBurn(float seconds, int dps)
    {
#if UNITY_EDITOR
        if (_debugDamageImmune) return;
#endif
        if (EntranceCinematic.StartupHeld) return;
        if (IsBurnProtected) return;
        if (seconds <= 0f || dps <= 0 || _isDead || _currentHealth <= 0)
            return;

        _burnRemaining = Mathf.Max(_burnRemaining, seconds);
        _burnDps = Mathf.Max(_burnDps, dps);
        if (_burnTickTimer <= 0f)
            _burnTickTimer = BurnTickInterval;
    }

    private void ApplyBurnTick(int amount)
    {
#if UNITY_EDITOR
        if (_debugDamageImmune) return;
#endif
        if (IsBurnProtected) return;
        if (amount <= 0 || _currentHealth <= 0 || _isDead)
            return;

        int healthBefore = _currentHealth;
        int finalAmount = PlayerStatMath.ApplyDamageResistance(Stats, amount);
        _currentHealth -= finalAmount;
        if (_currentHealth < 0)
            _currentHealth = 0;

        RegisterDamageTaken(Time.time);
        int healthLost = healthBefore - _currentHealth;
        if (healthLost > 0) OnHealthLost?.Invoke(healthLost);
        OnHealthChanged?.Invoke();

        if (_currentHealth <= 0 && !_isDead)
        {
            _isDead = true;
            ClearBurn();
            ChallengeProgressTracker.NotifyPlayerDied();
            OnPlayerDied?.Invoke();
        }
    }

    private void ClearBurn()
    {
        _burnRemaining = 0f;
        _burnTickTimer = 0f;
        _burnDps = 0;
    }

    /// <summary>Cura al jugador hasta un maximo de <see cref="MaxHealth"/>.</summary>
    public void Heal(int amount)
    {
        if (amount <= 0 || _isDead)
            return;

        int before = _currentHealth;
        _currentHealth = (int)Math.Min(_maxHealth, (long)_currentHealth + amount);
        int restored = Mathf.Max(0, _currentHealth - before);
        OnHealthChanged?.Invoke();
        if (restored > 0) OnHealed?.Invoke(restored);
    }

    /// <summary>Restaura la vida al maximo (revive si estaba muerto). Util para QA.</summary>
    public void FullHeal(bool resetPhase = false)
    {
        _isDead = false;
        _currentHealth = _maxHealth;
        _invulnerableUntil = 0f;
        _grantedInvulnerabilityUntil = 0f;
        _lastDamageTime = Time.time - _regenerationDelaySeconds;
        _regenerationRemainder = 0f;
        ClearBurn();
        OnHealthChanged?.Invoke();
        if (resetPhase) OnReset?.Invoke();
    }

    public void TakeDamage(int amount)
    {
        TakeDamageInternal(amount, bypassInvulnerability: false);
    }

    /// <summary>Upper-level heat bypasses all i-frames, retaining shields and normal hit handling.</summary>
    public int TakeUpperLevelOverheatDamage(int amount) =>
        TakeDamageInternal(amount, bypassInvulnerability: true);

    public int TakeEndlessFissureDamage() =>
        TakeDamageInternal(Mathf.Max(1, _currentHealth / 2), bypassInvulnerability: true, bypassDefense: true);

    private int TakeDamageInternal(int amount, bool bypassInvulnerability, bool bypassDefense = false)
    {
#if UNITY_EDITOR
        if (_debugDamageImmune) return 0;
#endif
        if (EntranceCinematic.StartupHeld) return 0;
        if (amount <= 0 || _currentHealth <= 0 || _isDead)
            return 0;

        if (!bypassInvulnerability && TemporaryPowerupController.Instance != null && TemporaryPowerupController.Instance.IsPowerupInvulnerable)
            return 0;

        if (!bypassInvulnerability && IsInvulnerable)
            return 0;

        if (!bypassDefense && _shieldCharges > 0)
        {
            _shieldCharges--;
            _invulnerableUntil = Mathf.Max(_invulnerableUntil, Time.time + _hitInvulnerabilitySeconds);
            SyncEnemyCollisionIgnores();
            RegisterDamageTaken(Time.time);
            ChallengeProgressTracker.NotifyPlayerDamaged(this, _currentHealth, _currentHealth);
            OnShieldChanged?.Invoke();
            return 0;
        }

        int healthBefore = _currentHealth;
        int finalAmount = bypassDefense ? amount : PlayerStatMath.ApplyDamageResistance(Stats, amount);
        _currentHealth -= finalAmount;
        if (_currentHealth < 0)
            _currentHealth = 0;
        int healthLost = healthBefore - _currentHealth;

        _invulnerableUntil = Mathf.Max(_invulnerableUntil, Time.time + _hitInvulnerabilitySeconds);
        SyncEnemyCollisionIgnores();
        RegisterDamageTaken(Time.time);
        ChallengeProgressTracker.NotifyPlayerDamaged(this, healthBefore, _currentHealth);

        AudioManager.TryPlayPlayerHurt();
        OnHitDamageTaken?.Invoke();
        if (healthLost > 0) OnHealthLost?.Invoke(healthLost);
        OnHealthChanged?.Invoke();

        if (_currentHealth <= 0 && !_isDead)
        {
            _isDead = true;
            ChallengeProgressTracker.NotifyPlayerDied();
            OnPlayerDied?.Invoke();
        }
        return healthLost;
    }

    private void ApplyRegeneration(float deltaTime, float currentTime)
    {
        if (deltaTime <= 0f || _currentHealth <= 0 || _currentHealth >= _maxHealth)
            return;

        float delayReduction = Stats != null ? Stats.GetStat(StatType.HealthRegenerationDelayReduction) : 0f;
        float effectiveDelay = Mathf.Max(0f, _regenerationDelaySeconds - delayReduction);
        if (currentTime - _lastDamageTime < effectiveDelay)
            return;

        float regeneration = PlayerStatMath.GetHealthRegenerationPerSecond(Stats);
        if (regeneration <= 0f)
            return;

        float healFloat = regeneration * deltaTime + _regenerationRemainder;
        int healAmount = Mathf.FloorToInt(healFloat);
        _regenerationRemainder = healFloat - healAmount;

        if (healAmount <= 0)
            return;

        Heal(healAmount);
        if (_currentHealth >= _maxHealth)
            _regenerationRemainder = 0f;
    }

    private void RegisterDamageTaken(float currentTime)
    {
        _lastDamageTime = currentTime;
        _regenerationRemainder = 0f;
    }

    private void SyncEnemyCollisionIgnores()
    {
        if (IsInvulnerable)
        {
            RefreshEnemyCollisionIgnores();
            return;
        }

        ClearEnemyCollisionIgnores();
    }

    private void RefreshEnemyCollisionIgnores()
    {
        CollectPlayerCollisionColliders();
        EnemyRegistry.CollectActiveEnemyColliders(_enemyCollisionColliders);
        RemoveStaleEnemyCollisionIgnores();

        for (int p = 0; p < _playerCollisionColliders.Count; p++)
        {
            Collider playerCollider = _playerCollisionColliders[p];
            if (playerCollider == null)
                continue;

            for (int e = 0; e < _enemyCollisionColliders.Count; e++)
            {
                Collider enemyCollider = _enemyCollisionColliders[e];
                if (enemyCollider == null || playerCollider == enemyCollider)
                    continue;

                if (ContainsIgnoredEnemyCollisionPair(playerCollider, enemyCollider))
                    continue;

                Physics.IgnoreCollision(playerCollider, enemyCollider, true);
                _ignoredEnemyCollisionPairs.Add(new IgnoredEnemyCollisionPair(playerCollider, enemyCollider));
            }
        }
    }

    private void CollectPlayerCollisionColliders()
    {
        _playerCollisionColliders.Clear();
        GetComponentsInChildren(false, _playerCollisionColliders);
        for (int i = _playerCollisionColliders.Count - 1; i >= 0; i--)
        {
            Collider collider = _playerCollisionColliders[i];
            if (collider == null || !collider.enabled || collider.isTrigger)
                _playerCollisionColliders.RemoveAt(i);
        }
    }

    private void RemoveStaleEnemyCollisionIgnores()
    {
        for (int i = _ignoredEnemyCollisionPairs.Count - 1; i >= 0; i--)
        {
            IgnoredEnemyCollisionPair pair = _ignoredEnemyCollisionPairs[i];
            if (pair.PlayerCollider != null
                && pair.EnemyCollider != null
                && _playerCollisionColliders.Contains(pair.PlayerCollider)
                && _enemyCollisionColliders.Contains(pair.EnemyCollider))
                continue;

            RestoreIgnoredEnemyCollisionPair(pair);
            _ignoredEnemyCollisionPairs.RemoveAt(i);
        }
    }

    private bool ContainsIgnoredEnemyCollisionPair(Collider playerCollider, Collider enemyCollider)
    {
        for (int i = 0; i < _ignoredEnemyCollisionPairs.Count; i++)
        {
            IgnoredEnemyCollisionPair pair = _ignoredEnemyCollisionPairs[i];
            if (pair.PlayerCollider == playerCollider && pair.EnemyCollider == enemyCollider)
                return true;
        }

        return false;
    }

    private void ClearEnemyCollisionIgnores()
    {
        for (int i = _ignoredEnemyCollisionPairs.Count - 1; i >= 0; i--)
            RestoreIgnoredEnemyCollisionPair(_ignoredEnemyCollisionPairs[i]);

        _ignoredEnemyCollisionPairs.Clear();
    }

    private static void RestoreIgnoredEnemyCollisionPair(IgnoredEnemyCollisionPair pair)
    {
        if (pair.PlayerCollider != null && pair.EnemyCollider != null)
            Physics.IgnoreCollision(pair.PlayerCollider, pair.EnemyCollider, false);
    }

    private readonly struct IgnoredEnemyCollisionPair
    {
        public readonly Collider PlayerCollider;
        public readonly Collider EnemyCollider;

        public IgnoredEnemyCollisionPair(Collider playerCollider, Collider enemyCollider)
        {
            PlayerCollider = playerCollider;
            EnemyCollider = enemyCollider;
        }
    }
}
