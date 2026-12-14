using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerStatusRim : MonoBehaviour
{
    private static readonly int EffectColor = Shader.PropertyToID("_EffectColor");
    private static readonly int ColorAmount = Shader.PropertyToID("_ColorAmount");

    [SerializeField] private SkinnedMeshRenderer _body;
    [SerializeField] private PlayerHealth _health;
    [SerializeField] private PlayerMovement _movement;

    [Header("Shield")]
    [SerializeField, ColorUsage(false, true)] private Color _shieldColor = new(.22f, .55f, 1f);
    [SerializeField, Min(0f)] private float _shieldIntensity = .3f;
    [SerializeField, Min(0f)] private float _shieldPulseAmount = .3f;
    [SerializeField, Min(.1f)] private float _shieldPulsePeriod = 1.6f;
    [SerializeField, Min(0f)] private float _shieldHitIntensity = 2.3f;
    [SerializeField, Min(.01f)] private float _shieldHitDuration = .18f;

    [Header("Damage")]
    [SerializeField, ColorUsage(false, true)] private Color _damageColor = new(1f, .075f, .045f);
    [SerializeField, Min(0f)] private float _damageIntensity = 1.85f;
    [SerializeField, Min(.01f)] private float _damageDuration = .15f;

    [Header("Stun")]
    [SerializeField, ColorUsage(false, true)] private Color _stunColor = new(1f, .8f, .075f);
    [SerializeField, Min(0f)] private float _stunIntensity = 1.2f;

    [Header("Accessibility")]
    [SerializeField, Range(0f, 1f)] private float _reducedIntensityScale = .45f;

    private MaterialPropertyBlock _block;
    private bool _overridden;
    private Color _appliedColor;
    private float _appliedIntensity;
    private float _shieldPhase;
    private float _shieldHitRemaining;
    private float _damageRemaining;
    private float _damageCooldownRemaining;

    private void OnEnable()
    {
        if (_body == null || _health == null || _movement == null)
            return;

        _block ??= new MaterialPropertyBlock();
        _health.OnShieldHit += ShowShieldHit;
        _health.OnHealthLost += ShowDamage;
        _health.OnPlayerDied += ResetRim;
        _health.OnReset += ResetRim;
    }

    private void OnDisable()
    {
        if (_health != null)
        {
            _health.OnShieldHit -= ShowShieldHit;
            _health.OnHealthLost -= ShowDamage;
            _health.OnPlayerDied -= ResetRim;
            _health.OnReset -= ResetRim;
        }

        ResetRim();
    }

    private void ShowShieldHit() => _shieldHitRemaining = _shieldHitDuration;

    private void ShowDamage(int lost)
    {
        if (lost <= 0 || _damageCooldownRemaining > 0f)
            return;

        _damageRemaining = _damageDuration;
        _damageCooldownRemaining = Mathf.Max(.22f, _damageDuration);
    }

    private void LateUpdate()
    {
        if (_block == null || _body == null || !_health.IsAlive || GameplayPause.IsUiPaused)
            return;

        var preferences = PresentationAccessibilityRuntime.Current;
        var settings = UserSettingsService.Instance;
        bool reduced = preferences.ReducedMotion || preferences.ReducedFlash ||
            (settings != null && (settings.ReducedMotion || !settings.ScreenFlash));
        Tick(Time.unscaledDeltaTime, reduced);
    }

    private void Tick(float delta, bool reduced)
    {
        Color color = Color.clear;
        float intensity = 0f;
        bool shielded = _health.ShieldCharges > 0;
        bool stunned = _movement.IsStunned;
        float shieldIdle = shielded ? _shieldIntensity : 0f;
        if (shielded && !reduced)
            shieldIdle += _shieldPulseAmount * (.5f - .5f * Mathf.Cos(_shieldPhase * 2f * Mathf.PI));

        if (_damageRemaining > 0f && (!reduced || !stunned))
        {
            color = _damageColor;
            float t = Mathf.Clamp01(_damageRemaining / _damageDuration);
            intensity = _damageIntensity * (reduced ? 1f : t * t);
        }
        else if (_shieldHitRemaining > 0f && (!reduced || !stunned))
        {
            color = _shieldColor;
            float t = Mathf.Clamp01(_shieldHitRemaining / _shieldHitDuration);
            intensity = Mathf.Lerp(shieldIdle, Mathf.Max(shieldIdle, _shieldHitIntensity), t * t);
        }
        else if (stunned)
        {
            color = _stunColor;
            intensity = _stunIntensity;
        }
        else if (shielded)
        {
            color = _shieldColor;
            intensity = shieldIdle;
        }

        Apply(color, reduced ? intensity * _reducedIntensityScale : intensity);
        _shieldPhase = shielded && !reduced ? Mathf.Repeat(_shieldPhase + delta / _shieldPulsePeriod, 1f) : 0f;
        _shieldHitRemaining = Mathf.Max(0f, _shieldHitRemaining - delta);
        _damageRemaining = Mathf.Max(0f, _damageRemaining - delta);
        _damageCooldownRemaining = Mathf.Max(0f, _damageCooldownRemaining - delta);
    }

    private void Apply(Color color, float intensity)
    {
        if (intensity <= 0f)
        {
            if (_overridden && _body != null)
                _body.SetPropertyBlock(null);
            _overridden = false;
            return;
        }

        if (_overridden && _appliedColor == color && _appliedIntensity == intensity)
            return;

        _body.GetPropertyBlock(_block);
        _block.SetColor(EffectColor, color);
        _block.SetFloat(ColorAmount, intensity);
        _body.SetPropertyBlock(_block);
        _appliedColor = color;
        _appliedIntensity = intensity;
        _overridden = true;
    }

    private void ResetRim()
    {
        _shieldPhase = _shieldHitRemaining = 0f;
        _damageRemaining = _damageCooldownRemaining = 0f;
        Apply(Color.clear, 0f);
    }
}
