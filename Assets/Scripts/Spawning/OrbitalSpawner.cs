using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Continuous orbital spawner for the final loop. On each tick it rolls the roulette
/// (<see cref="EnemySpawnRoulette"/>) to decide which enemy type and how many enemies
/// appear, then places them on random orbital points around the player
/// (<see cref="OrbitalSpawnPlacement"/>), always following the player. Cadence scales
/// with <see cref="DifficultyManager"/> and Overheat state.
///
/// Replaces the old <c>SwarmSpawner</c> (which only pulled slimes from the pool) as
/// the constant spawner around the player.
/// </summary>
public class OrbitalSpawner : MonoBehaviour
{
    [Header("Roulette")]
    [SerializeField] private EnemySpawnRouletteConfig _config;

    [SerializeField, Tooltip("Vacío = PlayerMovement.PlayerTransform.")]
    private Transform _player;

    [SerializeField, Tooltip("Vacio = se resuelve desde el player.")]
    private PlayerStats _playerStats;

    [SerializeField, Tooltip("Vacío = FindAnyObjectByType. Escala la cantidad de enemigos por oleada.")]
    private DifficultyManager _difficultyManager;

    [SerializeField, Tooltip("Si está asignado, de acá salen el intervalo base y el techo de enemigos. Normalmente lo inyecta el GameObject BalanceTuning.")]
    private SpawnBalanceProfile _profile;

    [SerializeField, Tooltip("Vacío = FindAnyObjectByType. Usado para pausar spawn tras Overheat.")]
    private OverheatManager _overheatManager;

    [SerializeField, Tooltip("Vacío = HeatManager.GetInstance().")]
    private HeatManager _heatManager;

    [Header("Cadencia (intervalo base * escalado por heat)")]
    [SerializeField, Min(0.05f), Tooltip("Fallback: se usa si no hay profile asignado.")]
    private float _spawnInterval = 1.5f;

    [SerializeField, Min(0f), Tooltip("Fallback delay for one extra batch after a wipe. The normal spawn schedule is unchanged; an assigned profile takes precedence.")]
    private float _wipeSpawnDelay = 3f;

    [SerializeField, Tooltip("Empieza a spawnear apenas arranca la escena.")]
    private bool _spawnOnStart = true;

    [SerializeField, Min(1), Tooltip("Fallback: se usa si no hay profile asignado.")]
    private int _maxActiveEnemies = 300;

    [Header("Pausa post-Overheat")]
    [SerializeField, Tooltip("Si true, no spawnea mientras heat >= umbral (primer tramo / 80% visual).")]
    private bool _pauseSpawnWhileHeatElevated = true;

    [Header("Colocación orbital")]
    [SerializeField, Min(0f)] private float _minSpawnRadius = 10f;

    [SerializeField, Min(0f)] private float _maxSpawnRadius = 20f;

    [SerializeField] private float _spawnHeightOffset;

    [Header("Spawn en suelo")]
    [SerializeField] private LayerMask _groundRaycastMask;

    [SerializeField] private LayerMask _fallbackGroundRaycastMask;

    [SerializeField] private LayerMask _overlapSolidMask;

    [SerializeField, Min(1f)] private float _raycastStartHeight = 48f;

    [SerializeField, Min(1f)] private float _raycastMaxDistance = 220f;

    [SerializeField, Min(0f)] private float _maxAbsSpawnSurfaceDeltaY = 3.5f;

    [SerializeField, Min(0f)] private float _surfaceSeparation = 0.02f;

    [SerializeField, Min(0)] private int _maxProjectionIterations = 14;

    [SerializeField, Min(0f)] private float _resolveStepUp = 0.08f;

    [SerializeField, Min(0f)] private float _resolveStepOut = 0.06f;

    private EnemySpawnRoulette _roulette;
    private float _nextSpawnTime;
    private float _wipeSpawnTime = float.PositiveInfinity;
    private float _runStartTime;
    private readonly List<GameObject> _spawned = new(256);

    public int ActiveSpawnedCount
    {
        get
        {
            PruneSpawned();
            return _spawned.Count;
        }
    }

    /// <summary>Lo llama <see cref="BalanceTuningHub"/> antes de que nadie lea valores.</summary>
    public void SetProfile(SpawnBalanceProfile profile) => _profile = profile;

    public SpawnBalanceProfile Profile => _profile;
    public EnemySpawnRouletteConfig SpawnConfig => _config;

    /// <summary>Intervalo antes de aplicar el escalado por heat.</summary>
    public float BaseSpawnInterval => _profile != null ? _profile.SpawnInterval : _spawnInterval;

    public float WipeSpawnDelay => _profile != null ? _profile.WipeSpawnDelay : Mathf.Max(0f, _wipeSpawnDelay);

    public int MaxActiveEnemies
    {
        get
        {
            if (_heatManager == null)
                _heatManager = HeatManager.GetInstance();
            int completedCycles = _heatManager != null ? _heatManager.CompletedOverheatCycles : 0;
            return _profile != null
                ? _profile.GetMaxActiveEnemiesForCycle(completedCycles)
                : Mathf.Max(1, _maxActiveEnemies);
        }
    }

    public int CappedActiveEnemies => EnemySpawnPopulationMember.ActiveCount;

    /// <summary>Intervalo real entre oleadas con el heat actual y los overheats ya terminados. Para readouts de QA y del hub de balance.</summary>
    public float CurrentSpawnInterval => EffectiveSpawnInterval();

    private void Awake()
    {
        if (_difficultyManager == null)
            _difficultyManager = FindAnyObjectByType<DifficultyManager>();

        if (_groundRaycastMask.value == 0)
            _groundRaycastMask = LayerMask.GetMask("Terrain");
        if (_fallbackGroundRaycastMask.value == 0)
            _fallbackGroundRaycastMask = LayerMask.GetMask("Terrain", "Default");
        if (_overlapSolidMask.value == 0)
            _overlapSolidMask = LayerMask.GetMask("Terrain", "Default");

        if (_config != null)
        {
            _roulette = new EnemySpawnRoulette(_config);
            EnemyPoolRegistry registry = FindAnyObjectByType<EnemyPoolRegistry>();
            if (registry != null)
                registry.RegisterFromRoulette(_config);
            else
                EnemyPoolRegistry.EnsureExists();
        }
    }

    private void OnEnable()
    {
        _runStartTime = Time.timeSinceLevelLoad;

        // Se resuelven ANTES del primer EffectiveSpawnInterval(): ahora la cadencia sale del heat,
        // así que con _heatManager en null el primer intervalo tras cada re-enable saldría sin escalar.
        if (_overheatManager == null)
            _overheatManager = FindAnyObjectByType<OverheatManager>();
        if (_heatManager == null)
            _heatManager = HeatManager.GetInstance();

        _nextSpawnTime = _spawnOnStart ? 0f : Time.time + EffectiveSpawnInterval();
        CancelWipeSpawn();
        EnemyHealth.AnyDied += OnEnemyDied;
        if (_overheatManager != null)
        {
            _overheatManager.OnOverheatStarted += CancelWipeSpawn;
            _overheatManager.OnOverheatFinished += OnOverheatFinished;
        }
    }

    private void OnDisable()
    {
        EnemyHealth.AnyDied -= OnEnemyDied;
        if (_overheatManager != null)
        {
            _overheatManager.OnOverheatStarted -= CancelWipeSpawn;
            _overheatManager.OnOverheatFinished -= OnOverheatFinished;
        }
        CancelWipeSpawn();
    }

    private void OnValidate()
    {
        if (_maxSpawnRadius < _minSpawnRadius)
        {
            (_minSpawnRadius, _maxSpawnRadius) = (_maxSpawnRadius, _minSpawnRadius);
        }
    }

    private void Update() => TickSpawning(Time.time);

    private void TickSpawning(float now)
    {
        if (!CanSpawn())
        {
            CancelWipeSpawn();
            return;
        }

        // Ordinary batches keep their existing Overheat behavior; only wipe bonuses are excluded.
        if (_overheatManager != null && _overheatManager.IsOverheating)
            CancelWipeSpawn();

        // A normal batch gets priority when both deadlines fall in the same frame.
        if (now >= _nextSpawnTime)
        {
            _nextSpawnTime = now + EffectiveSpawnInterval();
            if (SpawnRouletteWave())
                CancelWipeSpawn();
        }

        if (now < _wipeSpawnTime)
            return;

        // Consume before attempting placement: an empty/blocked scene must never self-rearm.
        CancelWipeSpawn();
        if (!HasLivingEnemies())
            SpawnRouletteWave();
    }

    private bool CanSpawn()
    {
        if (!isActiveAndEnabled || EntranceCinematic.StartupHeld || TutorialDirector.IsActive)
            return false;
        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying)
            return false;

        if (_overheatManager != null && _overheatManager.IsPreparing)
            return false;

        if (_roulette == null || _config == null)
            return false;

        if (_player == null)
            _player = PlayerMovement.PlayerTransform;
        if (_player == null)
            return false;

        return CanSpawnByHeat();
    }

    private void OnEnemyDied(EnemyHealth enemy)
    {
        if (!CanSpawn() || (_overheatManager != null && _overheatManager.IsOverheating))
            return;

        // AnyDied fires once per life. A fresh wipe (e.g. an intervening ambush) gets its own
        // full delay rather than inheriting the earlier wipe's nearly expired deadline.
        if (!HasLivingEnemies())
            _wipeSpawnTime = Time.time + WipeSpawnDelay;
    }

    private static bool HasLivingEnemies()
    {
        // Fast path for ordinary placed leases; unlike targeting this includes emergence/dormancy.
        if (EnemySpawnPopulationMember.ActiveCount > 0)
            return true;

        // Ambushes and authored enemies do not all consume the ordinary cap. Count their health
        // too, even when disabled/burrowed/untargetable. Inactive pool stock is excluded.
        // Ordinary placement is synchronous, so there is no pending ordinary batch to reserve.
        foreach (EnemyHealth health in FindObjectsByType<EnemyHealth>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (health.CurrentHealth > 0)
                return true;
        }
        return false;
    }

    private void CancelWipeSpawn() => _wipeSpawnTime = float.PositiveInfinity;

    private void OnOverheatFinished(OverheatEndReason reason) => CancelWipeSpawn();

    /// <summary>
    /// Tras Overheat el heat queda residual y decae; no spawneamos hasta bajar del primer tramo.
    /// </summary>
    private bool CanSpawnByHeat()
    {
        if (!_pauseSpawnWhileHeatElevated)
            return true;

        if (_heatManager == null)
            _heatManager = HeatManager.GetInstance();
        if (_heatManager == null)
            return true;

        // Solo pausar mientras el cooldown post-Overheat está activo (decay corriendo).
        // Si el heat está alto por otra razón (p. ej. kills) pero no hay cooldown, no bloquear spawn.
        if (!_heatManager.IsPostOverheatDecayActive)
            return true;

        return _heatManager.CurrentHeat < _heatManager.PointsFirstSegment;
    }

    /// <summary>
    /// La frecuencia de spawn depende del heat y de los overheats ya terminados, no del tiempo de
    /// partida (el tiempo escala cantidad y stats de los enemigos, no la cadencia).
    /// </summary>
    private float EffectiveSpawnInterval()
    {
        if (_heatManager == null)
            _heatManager = HeatManager.GetInstance();

        float heatScale = _heatManager != null ? _heatManager.GetSpawnIntervalScale() : 1f;
        float cycleScale = _heatManager != null ? _heatManager.GetCompletedCycleIntervalScale() : 1f;
        return Mathf.Max(0.05f, BaseSpawnInterval * heatScale * cycleScale);
    }

    private float RunTimeSeconds => RunSessionStats.ElapsedSeconds;

    public bool SpawnFissureWave(Transform origin, int batch, float scale) =>
        origin != null && _roulette != null && SpawnWaveAt(origin, batch, scale);

    private bool SpawnRouletteWave() => SpawnWaveAt(null, 0, 1f);

    private bool SpawnWaveAt(Transform fissure, int desiredBatch, float encounterScale)
    {
        EnemySpawnRollResult roll = _roulette.Roll(RunTimeSeconds, ResolvePlayerStats());
        if (roll.Prefab == null)
            return false;

        float diffCount = _difficultyManager != null ? _difficultyManager.GetSpawnCountMultiplier() : 1f;
        float heatCount = _heatManager != null ? _heatManager.GetSpawnCountMultiplier() : 1f;
        float cycleBatch = _heatManager != null ? _heatManager.GetCompletedCycleBatchScale() : 1f;
        // Max y no producto entre heat y exit pressure: antes los dos se fusionaban con Max dentro de
        // OverheatSwarmBoost.SpeedMultiplier, multiplicarlos duplicaría la ráfaga en la fase de escape.
        float pressure = Mathf.Max(heatCount, OverheatSwarmBoost.ExitPressureSpawnMultiplier);
        int batch = Mathf.Max(1, Mathf.RoundToInt(roll.BatchSize * diffCount * pressure * cycleBatch));
        if (fissure != null) batch = Mathf.Max(1, desiredBatch);
        bool spawnedAny = false;

        for (int i = 0; i < batch; i++)
        {
            if (CappedActiveEnemies >= MaxActiveEnemies)
                break;

            int dir = OrbitalSpawnPlacement.PickRandomDirectionIndex();
            if (OrbitalSpawnPlacement.TrySpawnAtOrbitalPoint(
                    fissure != null ? fissure : _player,
                    roll.Prefab,
                    dir,
                    fissure != null ? 3f : _minSpawnRadius,
                    fissure != null ? 10f : _maxSpawnRadius,
                    _spawnHeightOffset,
                    _groundRaycastMask,
                    _fallbackGroundRaycastMask,
                    _overlapSolidMask,
                    _raycastStartHeight,
                    _raycastMaxDistance,
                    _maxAbsSpawnSurfaceDeltaY,
                    _surfaceSeparation,
                    _maxProjectionIterations,
                    _resolveStepUp,
                    _resolveStepOut,
                    out GameObject instance,
                    out _,
                    out _))
            {
                _difficultyManager?.ApplySpawnModifiers(instance, encounterScale);
                EnemySpawnPopulationMember.RecordSpawn(instance, EnemySpawnSource.Orbital);
                _spawned.Add(instance);
                spawnedAny = true;
            }
        }
        return spawnedAny;
    }

    /// <summary>Devuelve al pool o destruye enemigos rastreados (QA / fin de Overheat).</summary>
    public void ClearSpawned()
    {
        CancelWipeSpawn();
        if (EnemyPoolRegistry.UseEnemyPool && EnemyPoolRegistry.Instance != null)
        {
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                GameObject go = _spawned[i];
                if (go != null && go.activeSelf)
                    EnemyPoolRegistry.Instance.Release(go);
            }
        }
        else
        {
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                {
                    Destroy(_spawned[i]);
                    EnemyPoolProfiler.RegisterDestroy();
                }
            }
        }

        _spawned.Clear();
    }

    private void PruneSpawned()
    {
        for (int i = _spawned.Count - 1; i >= 0; i--)
        {
            if (_spawned[i] == null)
                _spawned.RemoveAt(i);
        }
    }

    private PlayerStats ResolvePlayerStats()
    {
        if (_playerStats != null)
            return _playerStats;

        if (_player != null)
            _playerStats = _player.GetComponentInParent<PlayerStats>();

        if (_playerStats == null && PlayerMovement.PlayerTransform != null)
            _playerStats = PlayerMovement.PlayerTransform.GetComponentInParent<PlayerStats>();

        return _playerStats;
    }
}
