using UnityEngine;

/// <summary>Base resets the exposure clock; damage escalation persists until the Overheat event or run resets.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerPlatformState))]
public sealed class PlayerUpperLevelOverheat : MonoBehaviour
{
    [SerializeField] private PlayerPlatformState _platformState;
    [SerializeField] private PlayerHealth _health;
    [SerializeField] private OverheatManager _overheatManager;
    [SerializeField, Tooltip("The authored upper volume owns starting damage and the per-hit multiplier.")]
    private UpperLevelVolume _upperLevelVolume;
    [SerializeField, Min(0f)] private float _graceSeconds = 2f;
    [SerializeField, Min(.1f)] private float _tickInterval = 2f;
    [SerializeField, Tooltip("Authored one-shot fire effect for Overheat ticks that take HP.")]
    private ParticleSystem _fireBurst;

    // Keep fractional growth here; never multiply the rounded integer submitted to PlayerHealth.
    private double _nextDamage;
    private float _exposure;
    private float _tickRemaining;
    // Height of the last upper platform stood on. No platform yet (entering the volume by air from Base) is not exposure.
    private bool _hasPlatform;
    private float _lastPlatformFeetY;
    // Latched once the player drops well below that platform; cleared only by landing on an upper platform again.
    private bool _droppedOff;
    private bool _arenaIncinerationActive;

    private void Awake()
    {
        if (_platformState == null) _platformState = GetComponent<PlayerPlatformState>();
        if (_health == null) _health = GetComponent<PlayerHealth>();
        if (_overheatManager == null) _overheatManager = FindAnyObjectByType<OverheatManager>();
    }

    private void OnEnable()
    {
        if (_health != null)
        {
            _health.OnPlayerDied += ResetHazard;
            _health.OnReset += ResetHazard;
        }
        if (_overheatManager != null)
        {
            _overheatManager.OnOverheatStarted += ResetHazard;
            _overheatManager.OnOverheatFinished += HandleOverheatFinished;
        }
        ResetHazard();
    }

    private void OnDisable()
    {
        if (_health != null)
        {
            _health.OnPlayerDied -= ResetHazard;
            _health.OnReset -= ResetHazard;
        }
        if (_overheatManager != null)
        {
            _overheatManager.OnOverheatStarted -= ResetHazard;
            _overheatManager.OnOverheatFinished -= HandleOverheatFinished;
        }
        ResetHazard();
    }

    private void Update() => Tick(Time.deltaTime);

    private void Tick(float deltaTime)
    {
        if (_arenaIncinerationActive || _platformState == null || !_platformState.IsRunActive || _upperLevelVolume == null ||
            _overheatManager == null || !_overheatManager.IsOverheating)
        {
            ResetHazard();
            return;
        }

        // Always reconcile spatial exit before pause or a due hit, including a teleport.
        if (!_platformState.IsInsideUpper)
        {
            ClearFireBurst();
            _hasPlatform = false;
            if (_platformState.IsSimulationActive && _platformState.IsBaseSupported) ResetExposure();
            return;
        }
        if (!_platformState.IsSimulationActive)
        {
            if (_fireBurst != null && _fireBurst.isPlaying) _fireBurst.Pause(false);
            return;
        }

        // Exposed while standing on an upper platform, and while airborne above the last platform's height, so no
        // number of jumps, air jumps or dashes dodges the hazard. Falling well below that height (off a ledge)
        // pauses it (no exposure, no tick) until the next landing on an upper platform.
        float elapsed = Mathf.Max(0f, deltaTime);
        float feetY = _platformState.FeetPosition.y;
        if (_platformState.IsOnUpperPlatform)
        {
            _hasPlatform = true;
            _droppedOff = false;
            _lastPlatformFeetY = feetY;
        }
        else if (_hasPlatform && feetY < _lastPlatformFeetY - _upperLevelVolume.DropBelowPlatformMeters)
        {
            _droppedOff = true;
        }

        if (!_hasPlatform || _droppedOff)
        {
            ClearFireBurst();
            return;
        }

        if (_fireBurst != null && _fireBurst.isPaused) _fireBurst.Play(false);
        if (_exposure < _graceSeconds)
        {
            _exposure = Mathf.Min(_graceSeconds, _exposure + elapsed);
            if (_exposure < _graceSeconds) return;
            // First hit when the grace completes. Discard overshoot instead of catching up.
            _tickRemaining = 0f;
        }
        else _tickRemaining -= elapsed;

        if (_tickRemaining > 0f) return;
        _tickRemaining = Mathf.Max(.1f, _tickInterval);
        int damage = (int)System.Math.Min(int.MaxValue, System.Math.Max(1d, System.Math.Round(_nextDamage)));
        // Advance per hazard tick even when a shield absorbs it. Advance first so
        // synchronous death/reset callbacks retain their freshly reset value.
        _nextDamage = System.Math.Min(int.MaxValue, _nextDamage * _upperLevelVolume.DamageMultiplier);
        int healthLost = _health.TakeUpperLevelOverheatDamage(damage);
        if (healthLost > 0 && _platformState.IsRunActive && _overheatManager.IsOverheating &&
            _fireBurst != null && _fireBurst.gameObject.activeInHierarchy)
        {
            PlayFireBurst();
        }
    }

    private void HandleOverheatFinished(OverheatEndReason reason) => ResetHazard();

    private void ResetHazard()
    {
        _nextDamage = _upperLevelVolume != null ? _upperLevelVolume.StartingDamage : 1d;
        ResetExposure();
    }

    private void ResetExposure()
    {
        _hasPlatform = false;
        _droppedOff = false;
        _exposure = 0f;
        _tickRemaining = 0f;
        ClearFireBurst();
    }

    public void SetArenaIncinerationActive()
    {
        _arenaIncinerationActive = true;
        ClearFireBurst();
    }

    public ParticleSystem CreateHazardFireCopy()
    {
        if (_fireBurst == null) return null;
        ParticleSystem copy = Instantiate(_fireBurst, _fireBurst.transform.parent, false);
        copy.name = "Incineration fire burst";
        copy.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        return copy;
    }

    public void PlayFireBurst()
    {
        if (_fireBurst == null || !_fireBurst.gameObject.activeInHierarchy) return;
        ClearFireBurst();
        _fireBurst.Play(false);
    }

    private void ClearFireBurst()
    {
        if (_fireBurst != null && (_fireBurst.isPlaying || _fireBurst.isPaused || _fireBurst.particleCount > 0))
            _fireBurst.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}
