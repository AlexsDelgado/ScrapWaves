using UnityEngine;

[DisallowMultipleComponent]
public sealed class DoorEndgame : MonoBehaviour
{
    public const float IncinerationDelay = 60f;
    public const float DualBossDelay = 300f;

    [SerializeField] private Vector3 _arenaCenter;
    [SerializeField, Min(1f)] private float _burstRadius = 18f;
    [SerializeField, Min(2.1f)] private float _incinerationInterval = 3f;
    [SerializeField, Min(1f)] private float _incinerationGrowth = 1.45f;
    [SerializeField, Min(1)] private int _initialIncinerationDamage = 3;
    [SerializeField] private AudioClip _fissureBlastSound;

    private ExitDoor _door;
    private BossManager _bosses;
    private OrbitalSpawner _hordes;
    private Transform _fissure;
    private Material _fissureMaterial;
    private ParticleSystem _incinerationFire;
    private EnemyHealth _stalker;
    private EnemyHealth _destroyer;
    private bool _opened;
    private bool _endless;
    private bool _nextStalker = true;
    private float _elapsed;
    private float _nextDamageAt = IncinerationDelay;
    private float _nextWaveAt;
    private float _nextBossAt;
    private float _fissureCooldown;
    private double _nextDamage;

    public bool IsOpen => _opened;
    public bool IsEndless => _opened && _endless;
    public int IncinerationSecondsLeft => Mathf.CeilToInt(Mathf.Max(0f, IncinerationDelay - _elapsed));

    public void Configure(ExitDoor door, BossManager bosses)
    {
        if (_door != null) _door.OnDoorReady -= Begin;
        _door = door;
        _bosses = bosses;
        _hordes = FindAnyObjectByType<OrbitalSpawner>();
        if (_door != null) _door.OnDoorReady += Begin;
    }

    private void OnDestroy()
    {
        if (_door != null) _door.OnDoorReady -= Begin;
        if (_incinerationFire != null) Destroy(_incinerationFire.gameObject);
        if (_fissureMaterial != null) Destroy(_fissureMaterial);
    }

    private void Begin()
    {
        if (_opened || TutorialDirector.IsActive || GameManager.Instance == null || !GameManager.Instance.IsPlaying)
            return;
        _opened = true;
        _endless = VictoryTier.Current.Endless;
        _nextDamage = _initialIncinerationDamage;
        if (!_endless) return;

        CreateFissure();
        ExplosionRadiusVfx.Spawn(_fissure.position, _burstRadius, new Color(1f, .30f, .04f, .6f));
        if (_fissureBlastSound != null) AudioSource.PlayClipAtPoint(_fissureBlastSound, _fissure.position);
        else AudioManager.Instance?.PlayOverheatStart();
        Transform player = PlayerMovement.PlayerTransform;
        if (player != null && player.TryGetComponent(out PlayerMovement movement) &&
            Vector3.Distance(player.position, _fissure.position) <= _burstRadius)
            Eject(movement, player.position, 21f);
    }

    private void Update()
    {
        if (!_opened || GameManager.Instance == null || !GameManager.Instance.IsPlaying ||
            GameplayPause.IsUiPaused || Time.deltaTime <= 0f)
            return;

        _elapsed += Time.deltaTime;
        Transform player = PlayerMovement.PlayerTransform;
        if (player == null || !player.TryGetComponent(out PlayerHealth health) || !health.IsAlive) return;
        if (!_endless)
        {
            if (_elapsed < _nextDamageAt) return;
            _nextDamageAt = _elapsed + Mathf.Max(2.1f, _incinerationInterval);
            int damage = (int)System.Math.Min(int.MaxValue, System.Math.Round(_nextDamage));
            _nextDamage = System.Math.Min(int.MaxValue, _nextDamage * _incinerationGrowth);
            if (player.TryGetComponent(out PlayerUpperLevelOverheat exposure))
                exposure.SetArenaIncinerationActive();
            if (health.TakeUpperLevelOverheatDamage(damage) > 0 && health.IsAlive)
            {
                if (_incinerationFire == null && exposure != null)
                    _incinerationFire = exposure.CreateHazardFireCopy();
                if (_incinerationFire != null)
                {
                    _incinerationFire.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    _incinerationFire.Play(false);
                }
            }
            return;
        }

        if (!player.TryGetComponent(out PlayerPlatformState platform)) return;
        int minutes = Mathf.FloorToInt(_elapsed / 60f);
        float scale = 1f + .20f * minutes;
        if (_elapsed >= _nextWaveAt && _hordes != null)
        {
            _nextWaveAt = _elapsed + Mathf.Max(1.5f, 7f - minutes * .3f);
            _hordes.SpawnFissureWave(_fissure, Mathf.Min(36, 5 + minutes * 2), scale);
        }

        if (_elapsed >= _nextBossAt && _bosses != null)
        {
            _nextBossAt = _elapsed + .8f;
            bool stalkerAlive = _stalker != null && _stalker.CurrentHealth > 0;
            bool destroyerAlive = _destroyer != null && _destroyer.CurrentHealth > 0;
            if (_elapsed >= DualBossDelay)
            {
                if (!stalkerAlive) TrySpawnBoss(true, platform, scale);
                if (!destroyerAlive) TrySpawnBoss(false, platform, scale);
            }
            else if (!stalkerAlive && !destroyerAlive && TrySpawnBoss(_nextStalker, platform, scale))
                _nextStalker = !_nextStalker;
        }

        Vector3 feet = platform.FeetPosition - _fissure.position;
        if (_elapsed >= _fissureCooldown && Mathf.Abs(feet.y) < 1.25f &&
            Mathf.Abs(feet.x) <= 1.25f && Mathf.Abs(feet.z) <= 4.6f &&
            player.TryGetComponent(out PlayerMovement jump))
        {
            _fissureCooldown = _elapsed + 2f;
            health.TakeEndlessFissureDamage();
            if (health.IsAlive) Eject(jump, player.position, 36f);
        }
    }

    private bool TrySpawnBoss(bool stalker, PlayerPlatformState platform, float scale)
    {
        EnemyHealth boss = _bosses.SpawnEndlessBoss(stalker, platform, _fissure.position, scale);
        if (boss == null) return false;
        if (stalker) _stalker = boss;
        else _destroyer = boss;
        return true;
    }

    private void Eject(PlayerMovement player, Vector3 position, float force)
    {
        Vector3 away = position - _fissure.position;
        away.y = 0f;
        if (away.sqrMagnitude < .01f) away = Vector3.right;
        player.LaunchWithVelocity(away.normalized * force + Vector3.up * 9f, 1.8f);
    }

    private void CreateFissure()
    {
        _fissure = new GameObject("Endless fissure").transform;
        _fissure.SetParent(transform);
        Vector3 origin = _arenaCenter;
        int terrain = LayerMask.GetMask("Terrain");
        if (terrain != 0 && Physics.Raycast(origin + Vector3.up * 180f, Vector3.down,
            out RaycastHit ground, 400f, terrain, QueryTriggerInteraction.Ignore))
            origin.y = ground.point.y;
        _fissure.position = origin;
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        if (shader == null) return;
        _fissureMaterial = new Material(shader);
        if (_fissureMaterial.HasProperty("_BaseColor")) _fissureMaterial.SetColor("_BaseColor", new Color(1f, .27f, .03f));
        var edge = _fissure.gameObject.AddComponent<LineRenderer>();
        edge.useWorldSpace = false;
        edge.sharedMaterial = _fissureMaterial;
        edge.startColor = new Color(1f, .24f, .025f);
        edge.endColor = new Color(1f, .51f, .06f);
        edge.startWidth = .88f;
        edge.endWidth = .24f;
        edge.alignment = LineAlignment.TransformZ;
        _fissure.rotation = Quaternion.Euler(90, 0, 0);
        edge.positionCount = 6;
        edge.SetPositions(new[] { new Vector3(-.35f, -5, -.09f), new Vector3(.4f, -3, -.09f),
            new Vector3(-.35f, -1.3f, -.09f), new Vector3(.68f, .5f, -.09f),
            new Vector3(-.27f, 2.7f, -.09f), new Vector3(.48f, 5, -.09f) });
        var glow = new GameObject("Fissure glow").AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, .22f, .03f);
        glow.range = 12f;
        glow.intensity = 4f;
        glow.transform.SetParent(_fissure);
        glow.transform.position = origin + Vector3.up * 1.1f;
    }
}
