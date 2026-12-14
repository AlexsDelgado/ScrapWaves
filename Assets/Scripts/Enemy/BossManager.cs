using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns one or more bosses on each Overheat. From the configured cycle onward it can spawn several at once.
/// When the last boss in the phase dies, notifies <see cref="OverheatManager"/>.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-31)]
public class BossManager : MonoBehaviour
{
    [SerializeField, Tooltip("Overheat manager (same phase duration as the player's timer).")]
    private OverheatManager _overheatManager;

    [SerializeField, Tooltip("Root boss prefab: EnemyHealth + EnemyFollow; no SwarmPooledEnemy.")]
    private GameObject _bossPrefab;

    [SerializeField, Tooltip("Second boss (Boss_2). Alternates with the first on each even Overheat. Empty = always use the first.")]
    private GameObject _secondBossPrefab;

    [SerializeField, Tooltip("Bosses only appear on even Overheats (2nd, 4th...). Odd Overheats spawn the elite wave.")]
    private bool _spawnOnlyOnEvenCycles = true;

    [SerializeField, Min(2f), Tooltip("XZ distance from the player where each boss appears.")]
    private float _spawnDistance = 12f;

    [SerializeField, Min(1), Tooltip("Overheat number (1 = first, 2 = second...). Several bosses spawn at once on this cycle.")]
    private int _multiBossOverheatCycle = 3;

    [SerializeField, Min(2), Tooltip("How many bosses to spawn on the multi-boss cycle (for example, 2 on the 3rd Overheat).")]
    private int _bossCountOnMultiCycle = 2;

    [SerializeField, Tooltip("Log spawn, success, and failure.")]
    private bool _logState;

    [Header("Ground Spawn")]
    [SerializeField, Tooltip("Primary downward raycast (0 in Awake = Terrain only).")]
    private LayerMask _groundRaycastMask;

    [SerializeField, Tooltip("If the primary raycast fails (0 in Awake = Terrain + Default).")]
    private LayerMask _fallbackGroundRaycastMask;

    [SerializeField, Tooltip("Solid colliders for overlap (0 in Awake = Terrain + Default).")]
    private LayerMask _overlapSolidMask;

    [SerializeField, Min(1f), Tooltip("Height above the reference Y for the downward raycast.")]
    private float _raycastStartHeight = 48f;

    [SerializeField, Min(1f), Tooltip("Maximum length of the downward raycast.")]
    private float _raycastMaxDistance = 220f;

    [SerializeField, Min(0f), Tooltip("Prefer surfaces with |Y - reference| <= this value. 0 = no preference.")]
    private float _maxAbsSpawnSurfaceDeltaY = 3.5f;

    [SerializeField, Min(0f), Tooltip("Separation from the hit along the normal.")]
    private float _surfaceSeparation = 0.02f;

    [SerializeField, Min(0), Tooltip("Maximum anti-interior projection steps.")]
    private int _maxProjectionIterations = 14;

    [SerializeField, Min(0f), Tooltip("Vertical step per iteration.")]
    private float _resolveStepUp = 0.08f;

    [SerializeField, Min(0f), Tooltip("Horizontal step per iteration.")]
    private float _resolveStepOut = 0.06f;

    [SerializeField, Min(1), Tooltip("Bounded ground-placement attempts per boss. Failed slots are skipped rather than spawned in the void.")]
    private int _placementAttemptsPerBoss = 8;

    private readonly List<EnemyHealth> _activeBosses = new List<EnemyHealth>(4);
    private readonly Dictionary<EnemyHealth, Action> _onBossDiedHandlers = new Dictionary<EnemyHealth, Action>();

    private readonly List<EnemyHealth> _endlessBosses = new(2);
    private readonly Dictionary<EnemyHealth, Action> _onEndlessBossDiedHandlers = new();

    private int _overheatCycleIndex;
    private bool _exitPhaseActive;
    private bool _spawnPending;
    private bool _spawning;
    private int _batchVersion;
    private GameObject _pendingBossPrefab;
    private int _pendingBossCount;
    private PlayerPlatformState _pendingPlayerState;
    private PlayerHealth _pendingPlayerHealth;

    /// <summary>Every time a boss is defeated (for global victory in <see cref="GameManager"/>).</summary>
    public event Action OnBossDefeated;

    /// <summary>Active boss spawn or death (bar and objective HUD).</summary>
    public event Action OnActiveBossesChanged;

    /// <summary>Living bosses in the current Overheat phase.</summary>
    public IReadOnlyList<EnemyHealth> ActiveBosses => _activeBosses;

    // Separate from normal objective bosses: never count these towards the exit battery or Overheat.
    public IReadOnlyList<EnemyHealth> EndlessBosses => _endlessBosses;
    public event Action OnEndlessBossesChanged;

    public bool HasActiveBosses => _activeBosses.Count > 0;
    public bool IsWaitingForBase => _spawnPending;

    /// <summary>First living boss (health bar and offscreen arrow).</summary>
    public EnemyHealth PrimaryBoss
    {
        get
        {
            for (int i = 0; i < _activeBosses.Count; i++)
            {
                EnemyHealth h = _activeBosses[i];
                if (h != null && h.CurrentHealth > 0)
                    return h;
            }

            return null;
        }
    }

    /// <summary>Started Overheat cycles (1-based during the current phase after incrementing).</summary>
    public int CurrentOverheatCycle => _overheatCycleIndex;

    public void SetExitPhaseActive(bool active)
    {
        _exitPhaseActive = active;
        if (active)
            CancelPendingSpawn();
    }

    public void CollectBossPrefabs(List<GameObject> destination)
    {
        if (destination == null)
            return;

        if (_bossPrefab != null)
            destination.Add(_bossPrefab);
        if (_secondBossPrefab != null)
            destination.Add(_secondBossPrefab);
    }

    private void Awake()
    {
        if (_overheatManager == null)
            _overheatManager = FindAnyObjectByType<OverheatManager>();

        if (_groundRaycastMask.value == 0)
            _groundRaycastMask = LayerMask.GetMask("Terrain");
        if (_fallbackGroundRaycastMask.value == 0)
            _fallbackGroundRaycastMask = LayerMask.GetMask("Terrain", "Default");
        if (_overlapSolidMask.value == 0)
            _overlapSolidMask = LayerMask.GetMask("Terrain", "Default");
    }

    private void OnEnable()
    {
        if (_overheatManager != null)
        {
            _overheatManager.OnOverheatStarted += OnOverheatStarted;
            _overheatManager.OnOverheatFinished += OnOverheatFinished;
        }
    }

    private void OnDisable()
    {
        if (_overheatManager != null)
        {
            _overheatManager.OnOverheatStarted -= OnOverheatStarted;
            _overheatManager.OnOverheatFinished -= OnOverheatFinished;
        }

        bool hadObjective = _spawnPending || _spawning || HasActiveBosses;
        DespawnAllBossesImmediate();
        DespawnEndlessBosses();
        if (hadObjective && !_exitPhaseActive && (GameManager.Instance == null || GameManager.Instance.IsPlaying))
            EndOverheatIfNoObjective();
    }

    private void Update() => TryReleasePendingSpawn();

    private void OnOverheatStarted()
    {
        _overheatCycleIndex++;
        DespawnAllBossesImmediate();

        // Another start listener may already have ended this phase. Still count the event
        // above so the boss/elite parity counters cannot drift after a failed objective.
        if (_overheatManager == null || !_overheatManager.IsOverheating || _overheatManager.IsPermanentOverheat)
            return;

        if (_exitPhaseActive)
        {
            if (_logState)
                Debug.Log("BossManager: fase de salida activa; sin spawn de boss.", this);
            return;
        }

        // Los bosses solo en ciclos pares; los impares los cubre la oleada de elites.
        if (_spawnOnlyOnEvenCycles && (_overheatCycleIndex % 2 != 0))
        {
            if (_logState)
                Debug.Log($"BossManager: Overheat impar #{_overheatCycleIndex}; sin boss (turno de elites).", this);
            return;
        }

        GameObject bossPrefab = SelectBossPrefabForCurrentCycle();
        if (bossPrefab == null || bossPrefab.GetComponent<EnemyHealth>() == null || bossPrefab.GetComponent<CharacterController>() == null)
        {
            Debug.LogError("BossManager: a boss prefab with EnemyHealth and CharacterController is required.", this);
            EndOverheatIfNoObjective();
            return;
        }

        Transform player = PlayerMovement.PlayerTransform;
        if (player == null)
        {
            if (_logState)
                Debug.LogWarning("BossManager: no hay jugador; no se spawnea boss.", this);
            EndOverheatIfNoObjective();
            return;
        }

        PlayerPlatformState state = player.GetComponent<PlayerPlatformState>();
        if (state == null || !state.isActiveAndEnabled || !state.IsConfigured)
        {
            Debug.LogError("BossManager: the player requires a configured, enabled PlayerPlatformState; ending the empty objective.", this);
            EndOverheatIfNoObjective();
            return;
        }

        if (!state.IsRunActive)
        {
            EndOverheatIfNoObjective();
            return;
        }

        _pendingBossPrefab = bossPrefab;
        _pendingBossCount = GetBossSpawnCountForCurrentCycle();
        _pendingPlayerState = state;
        _pendingPlayerHealth = player.GetComponent<PlayerHealth>();
        if (_pendingPlayerHealth != null)
        {
            _pendingPlayerHealth.OnPlayerDied += CancelPendingSpawn;
            _pendingPlayerHealth.OnReset += OnPlayerReset;
        }
        _spawnPending = true;
        NotifyActiveBossesChanged();
        TryReleasePendingSpawn();
    }

    private void TryReleasePendingSpawn()
    {
        if (!_spawnPending)
            return;
        if (!isActiveAndEnabled || _exitPhaseActive || _overheatManager == null || !_overheatManager.IsOverheating || _overheatManager.IsPermanentOverheat)
        {
            CancelPendingSpawn();
            return;
        }
        if (_pendingPlayerState == null || !_pendingPlayerState.isActiveAndEnabled || !_pendingPlayerState.IsConfigured)
        {
            Debug.LogError("BossManager: PlayerPlatformState was lost while waiting; ending the empty objective.", this);
            CancelPendingSpawn();
            EndOverheatIfNoObjective();
            return;
        }
        if (!_pendingPlayerState.IsRunActive)
        {
            CancelPendingSpawn();
            EndOverheatIfNoObjective();
            return;
        }
        if (!_overheatManager.AreEncountersReady || !_pendingPlayerState.CanSpawnObjectives)
            return;

        PlayerPlatformState state = _pendingPlayerState;
        GameObject prefab = _pendingBossPrefab;
        int count = _pendingBossCount;
        // Consume before calling any spawn/lifecycle code. A second landing cannot
        // release the same batch, and callbacks cannot mistake it for an empty phase.
        ClearPendingSpawn(keepHealthSubscription: true);
        _spawning = true;
        int version = _batchVersion;
        try
        {
            SpawnBossBatch(state, prefab, count, version);
        }
        finally
        {
            if (version == _batchVersion)
            {
                _spawning = false;
                ClearPendingSpawn();
            }
        }
        NotifyActiveBossesChanged();
        if (version == _batchVersion && state != null && state.IsRunActive)
            EndOverheatIfNoObjective();
    }

    private void CancelPendingSpawn()
    {
        _batchVersion++;
        _spawning = false;
        bool wasWaiting = _spawnPending;
        ClearPendingSpawn();
        if (wasWaiting)
            NotifyActiveBossesChanged();
    }

    private void OnPlayerReset()
    {
        CancelPendingSpawn();
        EndOverheatIfNoObjective();
    }

    public void CancelPendingSpawnForQa()
    {
        if (!_spawnPending && !_spawning)
            return;
        CancelPendingSpawn();
        EndOverheatIfNoObjective();
    }

    private void ClearPendingSpawn(bool keepHealthSubscription = false)
    {
        if (!keepHealthSubscription && _pendingPlayerHealth != null)
        {
            _pendingPlayerHealth.OnPlayerDied -= CancelPendingSpawn;
            _pendingPlayerHealth.OnReset -= OnPlayerReset;
        }
        if (!keepHealthSubscription)
            _pendingPlayerHealth = null;
        _pendingPlayerState = null;
        _pendingBossPrefab = null;
        _pendingBossCount = 0;
        _spawnPending = false;
    }

    private void SpawnBossBatch(PlayerPlatformState state, GameObject bossPrefab, int count, int version)
    {
        if (bossPrefab == null)
            return;
        Transform player = state.transform;
        float ringOffset = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        bool playedSpawn = false;

        for (int i = 0; i < count; i++)
        {
            if (!IsSpawnBatchCurrent(state, version))
                break;
            float angle = ringOffset + (Mathf.PI * 2f * i) / Mathf.Max(1, count);
            Vector3 offset = new Vector3(Mathf.Cos(angle) * _spawnDistance, 0f, Mathf.Sin(angle) * _spawnDistance);
            Vector3 ringPos = player.position + offset;

            GameObject go = Instantiate(bossPrefab, ringPos, Quaternion.identity);
            if (!IsSpawnBatchCurrent(state, version))
            {
                Destroy(go);
                break;
            }
            EnemyHealth health = go.GetComponent<EnemyHealth>();
            if (health == null)
            {
                if (_logState)
                    Debug.LogError("BossManager: el prefab debe tener EnemyHealth.", this);
                Destroy(go);
                continue;
            }

            CharacterController cc = go.GetComponent<CharacterController>();
            if (cc == null)
            {
                if (_logState)
                    Debug.LogError("BossManager: el prefab del boss debe tener CharacterController (EnemyFollow lo requiere).", this);
                Destroy(go);
                continue;
            }

            if (!TryPlaceBoss(state, go.transform, cc, player.position, ringPos))
            {
                if (_logState)
                    Debug.LogWarning("BossManager: no valid ground after bounded placement attempts; skipping this boss.", this);
                Destroy(go);
                continue;
            }

            if (!go.activeSelf)
                go.SetActive(true);
            if (!IsSpawnBatchCurrent(state, version))
            {
                Destroy(go);
                break;
            }

            DifficultyManager.Instance?.ApplySpawnModifiers(go);
            if (!playedSpawn)
            {
                AudioManager.TryPlayBossSpawn();
                playedSpawn = true;
            }

            if (go.GetComponent<EnemyScrapDrop>() == null)
                go.AddComponent<EnemyScrapDrop>();
            if (go.GetComponent<EnemyTemporaryPowerupDrop>() == null)
                go.AddComponent<EnemyTemporaryPowerupDrop>();
            // El boss es objetivo de progresión: nunca se duerme ni se despawnea por altura.
            // GetComponent y no EnsureOn: EnsureOn devuelve null si el prefab es GigaWorm.
            EnemyVerticalEngagement bossEngagement = EnemyVerticalEngagement.EnsureOn(go);
            if (bossEngagement == null)
                bossEngagement = go.GetComponent<EnemyVerticalEngagement>();
            if (bossEngagement != null)
            {
                bossEngagement.ResetEngagement();
                bossEngagement.SetExempt(true);
            }

            EnemyHealth captured = health;
            Action handler = () => OnBossInstanceDied(captured);
            _onBossDiedHandlers[health] = handler;
            health.OnDied += handler;

            _activeBosses.Add(health);
            // Preserve objective occupancy without gating required objective admission.
            EnemySpawnPopulationMember.RecordSpawn(go, EnemySpawnSource.Objective);

            Vector3 toPlayer = player.position - go.transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.0001f)
                go.transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
        }

        if (_logState && _activeBosses.Count > 0)
            Debug.Log($"Boss spawn x{_activeBosses.Count} (ciclo Overheat #{_overheatCycleIndex})", this);

    }

    public EnemyHealth SpawnEndlessBoss(bool stalker, PlayerPlatformState playerState, Vector3 origin, float scale)
    {
        if (!_exitPhaseActive || playerState == null || !playerState.IsRunActive) return null;
        GameObject prefab = IsStalkerPrefab(_bossPrefab) == stalker ? _bossPrefab : _secondBossPrefab;
        if (prefab == null || IsStalkerPrefab(prefab) != stalker) return null;
        Vector3 first = origin + Vector3.right * (stalker ? -6f : 6f);
        GameObject boss = Instantiate(prefab, first, Quaternion.identity);
        if (!boss.TryGetComponent(out CharacterController controller) || !boss.TryGetComponent(out EnemyHealth health)
            || !TryPlaceBoss(playerState, boss.transform, controller, origin, first))
        {
            boss.SetActive(false);
            Destroy(boss);
            return null;
        }
        if (!boss.activeSelf) boss.SetActive(true);
        DifficultyManager.Instance?.ApplySpawnModifiers(boss, scale);
        EnemyVerticalEngagement engagement = EnemyVerticalEngagement.EnsureOn(boss);
        if (engagement == null) engagement = boss.GetComponent<EnemyVerticalEngagement>();
        if (engagement != null)
        {
            engagement.ResetEngagement();
            engagement.SetExempt(true);
        }
        EnemySpawnPopulationMember.RecordSpawn(boss, EnemySpawnSource.Objective);
        // Endless bosses are not battery/Overheat objectives.
        RegisterEndlessBoss(health);
        AudioManager.TryPlayBossSpawn();
        return health;
    }

    private void RegisterEndlessBoss(EnemyHealth health)
    {
        Action handler = null;
        handler = () =>
        {
            health.OnDied -= handler;
            _onEndlessBossDiedHandlers.Remove(health);
            _endlessBosses.Remove(health);
            OnEndlessBossesChanged?.Invoke();
            OnBossDefeated?.Invoke();
        };
        _onEndlessBossDiedHandlers.Add(health, handler);
        health.OnDied += handler;
        _endlessBosses.Add(health);
        OnEndlessBossesChanged?.Invoke();
    }

    private void DespawnEndlessBosses()
    {
        foreach (var pair in _onEndlessBossDiedHandlers)
        {
            if (pair.Key == null) continue;
            pair.Key.OnDied -= pair.Value;
            if (Application.isPlaying) Destroy(pair.Key.gameObject);
            else DestroyImmediate(pair.Key.gameObject);
        }
        _onEndlessBossDiedHandlers.Clear();
        if (_endlessBosses.Count == 0) return;
        _endlessBosses.Clear();
        OnEndlessBossesChanged?.Invoke();
    }

    private static bool IsStalkerPrefab(GameObject prefab) => prefab != null && prefab.GetComponent<GigaWormBehavior>() != null;

    private bool IsSpawnBatchCurrent(PlayerPlatformState state, int version) =>
        version == _batchVersion && isActiveAndEnabled && !_exitPhaseActive &&
        _overheatManager != null && _overheatManager.IsOverheating && !_overheatManager.IsPermanentOverheat &&
        _overheatManager.AreEncountersReady && state != null && state.CanSpawnObjectives;

    private bool TryPlaceBoss(PlayerPlatformState state, Transform boss, CharacterController controller, Vector3 playerPosition, Vector3 firstPosition)
    {
        bool burrowsOnSpawn = boss.GetComponent<GigaWormBehavior>() != null;
        for (int attempt = 0; attempt < Mathf.Max(1, _placementAttemptsPerBoss); attempt++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            Vector3 candidate = attempt == 0 ? firstPosition : playerPosition + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * _spawnDistance;
            if (EnemySpawnBlockVolume.Blocks(candidate))
                continue;

            // The worm disables its colliders in OnEnable and starts below the surface.
            // Seating that disabled, centered capsule leaves it intersecting the floor;
            // above-ground clearance would reject every valid burrow spawn.
            Vector3 foot, groundPoint;
            bool placed = burrowsOnSpawn
                ? SpawnGroundUtility.TrySampleGround(
                    candidate, playerPosition.y, _maxAbsSpawnSurfaceDeltaY,
                    _groundRaycastMask, _fallbackGroundRaycastMask,
                    _raycastStartHeight, _raycastMaxDistance, _surfaceSeparation,
                    out foot, out groundPoint, out _)
                : SpawnGroundUtility.TryResolveFootPosition(
                    new Vector3(candidate.x, 0f, candidate.z), boss, controller, playerPosition.y,
                    _maxAbsSpawnSurfaceDeltaY, _groundRaycastMask, _fallbackGroundRaycastMask, _overlapSolidMask,
                    _raycastStartHeight, _raycastMaxDistance, _surfaceSeparation, _maxProjectionIterations,
                    _resolveStepUp, _resolveStepOut, out foot, out groundPoint, out _);
            if (!placed || state.IsUpperPosition(groundPoint) || EnemySpawnBlockVolume.Blocks(foot))
                continue;
            boss.position = foot;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Anti-softlock: como el Overheat ya no termina por tiempo, si este ciclo no logró
    /// generar objetivo (sin boss), lo cierra para no bloquear el loop.
    /// </summary>
    private void EndOverheatIfNoObjective()
    {
        if (_spawnPending || _spawning || HasActiveBosses || _exitPhaseActive ||
            (GameManager.Instance != null && !GameManager.Instance.IsPlaying))
            return;
        PlayerHealth playerHealth = PlayerMovement.PlayerTransform != null ? PlayerMovement.PlayerTransform.GetComponent<PlayerHealth>() : null;
        if (playerHealth != null && !playerHealth.IsAlive)
            return;
        OverheatEliteWaveSpawner elites = FindAnyObjectByType<OverheatEliteWaveSpawner>();
        if (elites != null && (elites.IsWaitingForBase || elites.IsEliteWaveActive))
            return;
        if (_overheatManager != null && _overheatManager.IsOverheating)
            _overheatManager.NotifyOverheatObjectiveCleared();
    }

    private int GetBossSpawnCountForCurrentCycle()
    {
        if (_overheatCycleIndex == _multiBossOverheatCycle && _bossCountOnMultiCycle > 1)
            return _bossCountOnMultiCycle;
        return 1;
    }

    /// <summary>
    /// Elige el boss del ciclo actual. Si hay segundo prefab, alterna entre ambos en
    /// cada aparición par: 2.º Overheat -> boss 1, 4.º -> boss 2, 6.º -> boss 1…
    /// </summary>
    private GameObject SelectBossPrefabForCurrentCycle()
    {
        if (_secondBossPrefab == null)
            return _bossPrefab;
        if (_bossPrefab == null)
            return _secondBossPrefab;

        // appearanceIndex 1-based para los ciclos pares (2->1, 4->2, 6->3…).
        int appearanceIndex = _spawnOnlyOnEvenCycles
            ? _overheatCycleIndex / 2
            : _overheatCycleIndex;

        return (appearanceIndex % 2 == 1) ? _bossPrefab : _secondBossPrefab;
    }

    private void OnBossInstanceDied(EnemyHealth health)
    {
        if (health == null)
            return;

        if (_onBossDiedHandlers.TryGetValue(health, out Action handler))
        {
            health.OnDied -= handler;
            _onBossDiedHandlers.Remove(health);
        }

        _activeBosses.Remove(health);
        OnBossDefeated?.Invoke();
        NotifyActiveBossesChanged();

        if (health.gameObject != null)
            Destroy(health.gameObject, 0.05f);

        EndOverheatIfNoObjective();

        if (_logState)
            Debug.Log("Boss derrotado.", this);
    }

    private void OnOverheatFinished(OverheatEndReason reason)
    {
        if (reason == OverheatEndReason.TimeExpired && _activeBosses.Count > 0 && _logState)
            Debug.Log("Tiempo de Overheat agotado: fallo (boss(es) sigue(n) vivo(s)).", this);

        DespawnAllBossesImmediate();
    }

    private void DespawnAllBossesImmediate()
    {
        CancelPendingSpawn();
        for (int i = _activeBosses.Count - 1; i >= 0; i--)
        {
            EnemyHealth h = _activeBosses[i];
            if (h == null)
                continue;

            if (_onBossDiedHandlers.TryGetValue(h, out Action handler))
            {
                h.OnDied -= handler;
                _onBossDiedHandlers.Remove(h);
            }

            if (h.gameObject != null)
                Destroy(h.gameObject);
        }

        _activeBosses.Clear();
        _onBossDiedHandlers.Clear();
        NotifyActiveBossesChanged();
    }

    private void NotifyActiveBossesChanged() => OnActiveBossesChanged?.Invoke();

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (_spawnDistance < 2f)
            _spawnDistance = 2f;
        if (_multiBossOverheatCycle < 1)
            _multiBossOverheatCycle = 1;
        if (_bossCountOnMultiCycle < 2)
            _bossCountOnMultiCycle = 2;
        _placementAttemptsPerBoss = Mathf.Max(1, _placementAttemptsPerBoss);
    }
#endif
}
