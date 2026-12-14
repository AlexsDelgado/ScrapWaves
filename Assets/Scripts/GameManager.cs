using UnityEngine;

/// <summary>
/// Estados de partida: juego activo, victoria (puerta de salida) o game over (vida 0).
/// Pausa con <see cref="Time.timeScale"/> y muestra el panel de fin de partida authored en el HUD.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-20)]
public class GameManager : MonoBehaviour
{
    public enum GameState
    {
        Playing,
        Victory,
        GameOver
    }

    public static GameManager Instance { get; private set; }

    [SerializeField, Tooltip("Vacío = FindAnyObjectByType.")]
    private PlayerHealth _playerHealth;

    [SerializeField, Tooltip("Cuenta bajas de boss vía evento del BossManager.")]
    private BossManager _bossManager;

    [SerializeField, Min(1), Tooltip("Obsoleto: la victoria es por puerta de salida. Se conserva solo para referencia.")]
    private int _bossKillsRequiredForVictory = 2;

    [SerializeField] private AdvancementBalanceProfile _advancementProfile;

    private GameState _state = GameState.Playing;
    private int _bossKills;
    private bool _holdsUiPause;

    public GameState State => _state;
    public bool IsPlaying => _state == GameState.Playing;
    public int BossKills => _bossKills;
    public VictoryTier RunTier { get; private set; }
    public AdvancementBalanceProfile AdvancementProfile => _advancementProfile;

    private void Awake()
    {
        if (_playerHealth == null)
            _playerHealth = FindAnyObjectByType<PlayerHealth>();
        if (_bossManager == null)
            _bossManager = FindAnyObjectByType<BossManager>();

        RunTier = new VictoryTier(SaveManager.Instance != null ? SaveManager.Instance.TotalEscapes : 0, _advancementProfile);
        RunSessionStats.Reset();
        DemoLeaderboardSession.BeginGameplay();
    }

    private void OnEnable()
    {
        Instance = this;

        if (_playerHealth != null)
            _playerHealth.OnPlayerDied += OnPlayerDied;

        if (_bossManager != null)
            _bossManager.OnBossDefeated += OnBossDefeated;
    }

    private void OnDisable()
    {
        if (_playerHealth != null)
            _playerHealth.OnPlayerDied -= OnPlayerDied;

        if (_bossManager != null)
            _bossManager.OnBossDefeated -= OnBossDefeated;

        if (Instance == this)
            Instance = null;

        GameplayPause.SetHeld(ref _holdsUiPause, false);
    }

    private void OnPlayerDied()
    {
        if (_state != GameState.Playing)
            return;

        EnterEndState(GameState.GameOver, "GAME OVER");
    }

    private void OnBossDefeated()
    {
        if (_state != GameState.Playing)
            return;

        _bossKills++;
        RunSessionStats.RegisterBossKill();
    }

    /// <summary>Victoria al atravesar por completo la puerta de salida activada.</summary>
    public void TriggerVictory()
    {
        if (_state != GameState.Playing)
            return;

        EnterEndState(GameState.Victory, "VICTORY!");
    }

    private void EnterEndState(GameState endState, string message)
    {
        if (endState == GameState.Victory)
            AudioManager.TryPlayVictory();
        else if (endState == GameState.GameOver)
            AudioManager.TryPlayDefeat();

        _state = endState;
        Time.timeScale = 0f;
        GameplayPause.SetHeld(ref _holdsUiPause, true);

#if UNITY_EDITOR
        if (SaveManager.Instance == null || !SaveManager.Instance.IsTestingAdvancement)
#endif
            DemoLeaderboardSession.SubmitResult(endState == GameState.Victory);
        ReportRunToSaveSystem(endState == GameState.Victory);

        if (RunEndScreenUI.Instance == null)
        {
            Debug.LogError(
                $"[{nameof(GameManager)}] An authored {nameof(RunEndScreenUI)} is required in the gameplay HUD.",
                this);
            return;
        }

        int savedTier = new VictoryTier(SaveManager.Instance != null ? SaveManager.Instance.TotalEscapes : 0).Level;
        int earnedTier = endState == GameState.Victory && !TutorialDirector.IsActive && savedTier > RunTier.Level ? savedTier : 0;
        RunEndScreenUI.Instance.Show(endState, message, earnedTier);
    }

    /// <summary>Reinicia escena o menú (Time.timeScale = 1 antes de cargar).</summary>
    public void ResetTimeScaleForReload()
    {
        Time.timeScale = 1f;
        GameplayPause.SetHeld(ref _holdsUiPause, false);
    }

    /// <summary>
    /// Acredita el progreso de la run terminada a la meta-progresión persistente (SaveManager).
    /// Fórmula de Scrap placeholder para balancear más adelante: tiempo sobrevivido + bosses +
    /// materiales sobrantes (los raros valen más, mismo criterio que XP común/rara del diseño).
    /// </summary>
    private static void ReportRunToSaveSystem(bool victory)
    {
        if (SaveManager.Instance == null)
            return;

        SaveManager.Instance.ReportRunEnded(
            victory,
            RunSessionStats.BossKills,
            RunCombatStats.EnemiesEliminated,
            RunSessionStats.ElapsedSeconds,
            CalculateScrapEarned());
    }

    private static int CalculateScrapEarned()
    {
        int scrap = Mathf.RoundToInt(RunSessionStats.ElapsedSeconds / 10f) + RunSessionStats.BossKills * 25;

        MaterialInventory inventory = FindAnyObjectByType<MaterialInventory>();
        if (inventory != null)
        {
            foreach (MaterialType type in (MaterialType[])System.Enum.GetValues(typeof(MaterialType)))
                scrap += inventory.GetAmount(type) * (IsRareMaterial(type) ? 5 : 1);
        }

        return scrap;
    }

    private static bool IsRareMaterial(MaterialType type) =>
        type == MaterialType.JellifiedFuel || type == MaterialType.PlasticExplosive || type == MaterialType.Wiring;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (_bossKillsRequiredForVictory < 1)
            _bossKillsRequiredForVictory = 1;
    }
#endif
}
