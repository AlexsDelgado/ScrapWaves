using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerStatusRim : MonoBehaviour
{
    private static readonly int EffectColor = Shader.PropertyToID("_EffectColor");
    private static readonly int ColorAmount = Shader.PropertyToID("_ColorAmount");

    [SerializeField] private SkinnedMeshRenderer _body;
    [SerializeField] private PlayerHealth _health;
    [SerializeField] private PlayerMovement _movement;

    [Header("Healing")]
    [SerializeField, ColorUsage(false, true)] private Color _healColor = new(.12f, 1f, .24f);
    [SerializeField, Min(0f)] private float _healIntensity = 1.35f;
    [SerializeField, Min(.01f)] private float _healDuration = .35f;
    [SerializeField, Min(0f)] private float _healCooldown = .55f;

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
    private float _healElapsed;
    private float _healRemaining;
    private float _healCooldownRemaining;
    private float _damageRemaining;
    private float _damageCooldownRemaining;

    private void OnEnable()
    {
        if (_body == null || _health == null || _movement == null)
            return;

        _block ??= new MaterialPropertyBlock();
        _health.OnHealed += ShowHeal;
        _health.OnHealthLost += ShowDamage;
        _health.OnPlayerDied += ResetRim;
        _health.OnReset += ResetRim;
    }

    private void OnDisable()
    {
        if (_health != null)
        {
            _health.OnHealed -= ShowHeal;
            _health.OnHealthLost -= ShowDamage;
            _health.OnPlayerDied -= ResetRim;
            _health.OnReset -= ResetRim;
        }

        ResetRim();
    }

    private void ShowHeal(int restored)
    {
        if (restored <= 0 || _healCooldownRemaining > 0f || _damageRemaining > 0f ||
            _movement.IsStunned || EntranceCinematic.StartupHeld || GameplayPause.IsUiPaused)
            return;

        _healElapsed = 0f;
        _healRemaining = _healDuration;
        _healCooldownRemaining = Mathf.Max(_healCooldown, _healDuration);
    }

    private void ShowDamage(int lost)
    {
        if (lost <= 0 || _damageCooldownRemaining > 0f)
            return;

        _healRemaining = 0f;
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
        if (_movement.IsStunned)
            _healRemaining = 0f;

        if (_damageRemaining > 0f && (!reduced || !_movement.IsStunned))
        {
            color = _damageColor;
            float t = Mathf.Clamp01(_damageRemaining / _damageDuration);
            intensity = _damageIntensity * (reduced ? 1f : t * t);
        }
        else if (_movement.IsStunned)
        {
            color = _stunColor;
            intensity = _stunIntensity;
        }
        else if (_healRemaining > 0f)
        {
            color = _healColor;
            float t = Mathf.Clamp01(_healElapsed / _healDuration);
            intensity = _healIntensity * (reduced ? 1f : Mathf.Sin(Mathf.PI * t));
        }

        Apply(color, reduced ? intensity * _reducedIntensityScale : intensity);
        _healElapsed += delta;
        _healRemaining = Mathf.Max(0f, _healRemaining - delta);
        _healCooldownRemaining = Mathf.Max(0f, _healCooldownRemaining - delta);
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

        _body.GetPropertyBlock(_block);
        _block.SetColor(EffectColor, color);
        _block.SetFloat(ColorAmount, intensity);
        _body.SetPropertyBlock(_block);
        _overridden = true;
    }

    private void ResetRim()
    {
        _healElapsed = _healRemaining = _healCooldownRemaining = 0f;
        _damageRemaining = _damageCooldownRemaining = 0f;
        Apply(Color.clear, 0f);
    }
}
