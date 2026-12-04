using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class WeaponManager : MonoBehaviour
{
    public const int MaxWeaponSlots = 3;

    [SerializeField] private List<WeaponData> _startingWeapons = new();
    [SerializeField] private Transform _projectileSpawn;
    [SerializeField] private ProjectilePool _projectilePool;
    [SerializeField, Tooltip("Center-screen aim resolver. Empty uses a ReticleAimProvider on the same player if one exists.")]
    private ReticleAimProvider _reticleAimProvider;
    [SerializeField] private WeaponPresentationController _presentationController;
    [SerializeField] private PlayerWeaponMountController _mountController;

    [SerializeField, Min(0f), Tooltip("How long the body briefly faces reticle aim when manual fire starts.")]
    private float _aimFacingHoldTime = 0.08f;

    [SerializeField, Min(0f), Tooltip("Manual fire lockout between equipped weapons, in gameplay seconds.")] private float _manualCycleCooldown = 3f;
    [SerializeField, Min(0f), Tooltip("Manual fire lockout when reloading the only equipped weapon.")] private float _singleWeaponCycleCooldown = 6f;

    private readonly List<IWeaponBehaviour> _equipped = new();
    private int _currentManualIndex;
    private float _manualCooldownTimer;
    private float _activeManualCycleDuration;
    private int _pendingManualIndex = -1;

    public bool IsManualCycleInProgress => _pendingManualIndex >= 0 && _manualCooldownTimer > 0f;
    public WeaponInstance GetPendingManualWeapon() => _pendingManualIndex >= 0 && _pendingManualIndex < _equipped.Count
        ? _equipped[_pendingManualIndex].Runtime : null;

    private PlayerStats _stats;
    private PlayerMovement _movement;
    private PlayerAnimationDriver _animationDriver;
    private HeatManager _heat;
    private IWeaponTargeting _targeting;
    public AimSolution CurrentAimSolution { get; private set; }

    // Initializes dependencies and equips configured starter weapons.
    private void Awake()
    {
        _stats = GetComponent<PlayerStats>();
        _movement = GetComponent<PlayerMovement>();
        _animationDriver = GetComponent<PlayerAnimationDriver>();
        if (_reticleAimProvider == null)
            _reticleAimProvider = GetComponent<ReticleAimProvider>();
        if (_presentationController == null)
            _presentationController = GetComponent<WeaponPresentationController>();
        if (_mountController == null)
            _mountController = GetComponent<PlayerWeaponMountController>();
        if (_mountController == null)
            _mountController = gameObject.AddComponent<PlayerWeaponMountController>();
        _mountController.Initialize(GetProjectileSpawn());

        _heat = HeatManager.GetInstance();
        _targeting = new ConfiguredEnemyTargeting();
        AddStartingWeapons();
    }

    // Updates automatic fire, manual input, and cycle cooldown.
    private void Update()
    {
        Vector3 aimDirection = GetAimDirection();
        if (Time.timeScale <= 0f || GameplayPause.IsUiPaused)
            return;

        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying)
            return;

        // Camera gameplay aim is already current (Update order -100). Evaluate
        // the animated/aimed skeleton before any behaviour reads its muzzle.
        // Re-resolving then uses the new muzzle without shifting weapon cadence.
        if (_animationDriver != null && _animationDriver.isActiveAndEnabled)
        {
            _animationDriver.ClearManualWeaponOverride();
            _animationDriver.EvaluatePoseForWeapons(Time.deltaTime, CurrentAimSolution.TargetPoint);
            aimDirection = GetAimDirection();
        }
        UpdateManualCycle(Time.deltaTime);
        _mountController?.RefreshWeaponModes();
        UpdateAutomaticWeapons(Time.deltaTime, aimDirection);
        UpdateManualWeapon(Time.deltaTime, aimDirection);
    }

    // Returns equipped weapon behaviors in immutable list form.
    public IReadOnlyList<IWeaponBehaviour> GetEquippedWeapons() => _equipped;

    // Returns currently manual weapon runtime, or null.
    public WeaponInstance GetCurrentManualWeapon()
    {
        if (_equipped.Count == 0)
            return null;
        return _equipped[_currentManualIndex].Runtime;
    }

    // Returns the active manual behavior so presentation can read weapon-specific status.
    public IWeaponBehaviour GetCurrentManualBehaviour()
    {
        if (_equipped.Count == 0)
            return null;
        return _equipped[_currentManualIndex];
    }

    public Transform GetProjectileSpawn()
    {
        return _projectileSpawn != null ? _projectileSpawn : transform;
    }

    // Adds weapon instance and creates behavior via factory method.
    public bool AddWeapon(WeaponData data)
    {
        if (!CanAddWeapon() || data == null)
            return false;

        WeaponInstance instance = new() { Data = data, State = WeaponState.Automatic };
        if (data.PresentationProfile != null)
            _presentationController?.RegisterProfile(data.PresentationProfile);
        IWeaponBehaviour behaviour = CreateBehaviour(data);
        behaviour.Setup(instance, transform, _stats, _heat);
        _equipped.Add(behaviour);
        _mountController?.AddWeapon(behaviour, _equipped.Count == 1);

        if (_equipped.Count == 1)
            StartManualMode(0);

        return true;
    }

    // Returns true if inventory still has a free slot.
    public bool CanAddWeapon() => _equipped.Count < MaxWeaponSlots;

    // Increases weapon level by one within level cap.
    public void UpgradeWeapon(WeaponInstance weapon)
    {
        if (weapon == null)
            return;
        weapon.Level = Mathf.Clamp(weapon.Level + 1, 1, 10);
    }

    // Returns equipped instance matching weapon data, if any.
    public bool TryGetEquippedWeapon(WeaponData data, out WeaponInstance instance)
    {
        instance = null;
        if (data == null)
            return false;

        for (int i = 0; i < _equipped.Count; i++)
        {
            WeaponInstance runtime = _equipped[i].Runtime;
            if (runtime?.Data == data)
            {
                instance = runtime;
                return true;
            }
        }

        return false;
    }

    // Adds a new weapon or upgrades an existing copy.
    public bool TryAddOrUpgradeWeapon(WeaponData data)
    {
        if (data == null)
            return false;

        if (TryGetEquippedWeapon(data, out WeaponInstance existing))
        {
            UpgradeWeapon(existing);
            return true;
        }

        return AddWeapon(data);
    }

    // Applies selected advanced path when level requirement is met (Lv6+),
    // or when advancing from Lv5 via Advanced Tinkering (caller upgrades first).
    public void ApplyUpgradePath(WeaponInstance weapon, WeaponUpgradePath path)
    {
        if (weapon == null || path == WeaponUpgradePath.None)
            return;
        if (weapon.Level < 6)
            return;
        weapon.SelectedPath = path;
    }

    // Returns current manual index for debug and UI usage.
    public int GetCurrentManualWeaponIndex() => _currentManualIndex;

    /// <summary>
    /// Maps a HUD rotation slot to equipped list index: 0 = current manual, 1 = next in cycle, etc.
    /// Returns -1 when the slot has no weapon (rotation offset beyond equipped count).
    /// </summary>
    public int GetEquippedIndexForRotationSlot(int rotationSlot)
    {
        if (_equipped.Count == 0 || rotationSlot < 0)
            return -1;
        if (rotationSlot >= _equipped.Count)
            return -1;
        return (_currentManualIndex + rotationSlot) % _equipped.Count;
    }

    // Returns manual cycle cooldown remaining for debug and UI usage.
    public float GetManualCooldownRemaining() => Mathf.Max(0f, _manualCooldownTimer);

    public float GetManualCycleCooldownDuration()
    {
        if (_equipped.Count <= 1)
            return _singleWeaponCycleCooldown;
        return _manualCycleCooldown;
    }

    public float GetManualCooldownNormalized()
    {
        float duration = _activeManualCycleDuration;
        if (duration <= 0f || _manualCooldownTimer <= 0f)
            return 1f;
        return 1f - Mathf.Clamp01(_manualCooldownTimer / duration);
    }

    public float GetAbilityCooldownNormalized()
    {
        WeaponInstance weapon = GetCurrentManualWeapon();
        if (weapon?.Data == null)
            return 1f;

        float duration = Mathf.Max(0.01f, WeaponMath.GetAbilityCooldownDuration(weapon, _stats));
        if (weapon.AbilityCooldownTimer <= 0f)
            return 1f;

        return 1f - Mathf.Clamp01(weapon.AbilityCooldownTimer / duration);
    }

    public bool CanUseAbility()
    {
        WeaponInstance weapon = GetCurrentManualWeapon();
        if (!TutorialDirector.AbilityAllowed || IsManualCycleInProgress || weapon?.Data == null || weapon.State != WeaponState.Manual)
            return false;
        if (weapon.AbilityCooldownTimer > 0f)
            return false;
        float ammoCost = WeaponMath.GetActiveAbilityAmmoCost(weapon);
        return ammoCost <= 0f || weapon.CurrentAmmo > 0f;
    }

    private void TickAbilityCooldown(WeaponInstance weapon, float deltaTime)
    {
        if (weapon == null || weapon.AbilityCooldownTimer <= 0f)
            return;
        weapon.AbilityCooldownTimer = Mathf.Max(0f, weapon.AbilityCooldownTimer - deltaTime);
        if (weapon.AbilityCooldownTimer <= 0f && CanUseAbility())
            AudioManager.Instance?.PlayAbilityReady();
    }

    // Creates starter inventory from configured weapon assets.
    // When RunStartWeaponChoice is present, the first weapon comes only from that menu.
    private void AddStartingWeapons()
    {
        if (HasRunStartWeaponChoice())
            return;

        for (int i = 0; i < _startingWeapons.Count && i < MaxWeaponSlots; i++)
            AddWeapon(_startingWeapons[i]);
    }

    private bool HasRunStartWeaponChoice()
    {
        RunStartWeaponChoice choice = GetComponent<RunStartWeaponChoice>();
        return choice != null && choice.isActiveAndEnabled;
    }

    // Removes every equipped weapon so a run can start from an empty loadout.
    public void ClearEquippedWeapons()
    {
        CancelHeldAbilities();
        foreach (IWeaponBehaviour weapon in _equipped)
            if (weapon is FlamethrowerWeapon flame) flame.ClearManualAreas();
        _equipped.Clear();
        _currentManualIndex = 0;
        _manualCooldownTimer = 0f;
        _activeManualCycleDuration = 0f;
        _pendingManualIndex = -1;
        _mountController?.ClearWeapons();
    }

    /// <summary>Full Heal power-up: refill manual ammo and clear active ability cooldown.</summary>
    public void RefillManualAmmoAndResetActiveCooldown()
    {
        for (int i = 0; i < _equipped.Count; i++)
        {
            WeaponInstance runtime = _equipped[i]?.Runtime;
            if (runtime == null)
                continue;

            runtime.CurrentAmmo = WeaponMath.GetMaxManualAmmo(runtime, _stats);
            runtime.AbilityCooldownTimer = 0f;
        }

        if (_pendingManualIndex >= 0) StartManualMode(_pendingManualIndex);
        else _manualCooldownTimer = 0f;
    }

    // Creates concrete behavior for each weapon type.
    private IWeaponBehaviour CreateBehaviour(WeaponData data)
    {
        Transform spawn = _projectileSpawn != null ? _projectileSpawn : transform;
        IWeaponPresentationSink presentationSink = _presentationController != null
            ? _presentationController
            : NullWeaponPresentationSink.Instance;
        return WeaponBehaviourFactory.Create(
            data,
            _targeting,
            _projectilePool,
            spawn,
            _movement,
            presentationSink);
    }

    // Ticks automatic mode for every non-manual equipped weapon.
    private void UpdateAutomaticWeapons(float deltaTime, Vector3 aimDirection)
    {
        for (int i = 0; i < _equipped.Count; i++)
        {
            if (_equipped[i].Runtime == null || _equipped[i].Runtime.State != WeaponState.Automatic)
                continue;

            _equipped[i].TickAutomatic(deltaTime, aimDirection);
        }
    }

    // Routes input and active ability usage to manual weapon.
    private void UpdateManualWeapon(float deltaTime, Vector3 aimDirection)
    {
        if (_equipped.Count == 0 || IsManualCycleInProgress)
            return;

        // The startup selector's held click must be released before it can
        // become manual fire. Ordinary gameplay input remains unchanged.
        bool fireInputReady = _animationDriver == null || !_animationDriver.IsEntranceInputReleasePending;
        bool fireHeld = fireInputReady && IsFireHeld();
        bool firePressed = fireInputReady && IsFirePressed();
        bool abilityPressed = IsAbilityPressed();
        bool abilityHeld = IsAbilityHeld();
        bool abilityReleased = IsAbilityReleased();

        IWeaponBehaviour manual = _equipped[_currentManualIndex];
        Vector3 abilityAim = abilityPressed && manual is RotatingBladeWeapon && _reticleAimProvider != null
            ? _reticleAimProvider.ResolveWeaponAim(transform.position, manual.Runtime, manual as BasicProjectileWeapon).Direction
            : aimDirection;
        if (manual.Runtime.State == WeaponState.Manual && (firePressed || abilityPressed))
            _movement?.RequestAimFacing(firePressed ? aimDirection : abilityAim, _aimFacingHoldTime);

        TickAbilityCooldown(manual.Runtime, deltaTime);
        manual.TickManual(deltaTime, aimDirection, fireHeld);

        if (manual is IHoldActiveAbilityBehaviour holdAbility)
        {
            if (abilityPressed && CanUseAbility())
                holdAbility.BeginActiveAbility(aimDirection);
            if (abilityHeld && holdAbility.IsActiveAbilityCharging)
                holdAbility.TickActiveAbility(deltaTime, aimDirection);
            if (abilityReleased && holdAbility.IsActiveAbilityCharging)
                holdAbility.ReleaseActiveAbility(aimDirection);
        }
        else if (abilityPressed && CanUseAbility())
        {
            manual.UseActiveAbility(abilityAim);
        }

        if (manual.Runtime.State == WeaponState.Manual && manual.Runtime.CurrentAmmo <= 0f)
            EndManualMode();
    }

    private Vector3 GetAimDirection()
    {
        Transform spawn = _projectileSpawn != null ? _projectileSpawn : transform;
        WeaponInstance manualWeapon = GetCurrentManualWeapon();
        BasicProjectileWeapon geometrySource = GetCurrentManualBehaviour() as BasicProjectileWeapon;
        Vector3 origin = WeaponAimPolicy.ResolveOrigin(manualWeapon, transform, spawn);
        CurrentAimSolution = _reticleAimProvider != null
            ? _reticleAimProvider.ResolveManualWeaponAim(origin, manualWeapon, geometrySource)
            : WeaponAimPolicy.UsesOwnerOrigin(manualWeapon)
                ? ReticleAimProvider.CreateSwordSlashAim(origin, manualWeapon, geometrySource, Camera.main, transform.forward)
                : ReticleAimProvider.CreateWeaponFallback(origin, manualWeapon, geometrySource, Camera.main, transform.forward);
        return CurrentAimSolution.Direction;
    }


    // Reads primary fire state from active input backend.
    private bool IsFireHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.isPressed;
#else
        return Input.GetMouseButton(0);
#endif
    }

    private bool IsFirePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }

    // Reads ability press state from active input backend.
    private bool IsAbilityPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Q);
#endif
    }

    private bool IsAbilityHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.qKey.isPressed;
#else
        return Input.GetKey(KeyCode.Q);
#endif
    }

    private bool IsAbilityReleased()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.qKey.wasReleasedThisFrame;
#else
        return Input.GetKeyUp(KeyCode.Q);
#endif
    }

    // Moves manual index after cooldown expires.
    private void UpdateManualCycle(float deltaTime)
    {
        if (_manualCooldownTimer <= 0f)
            return;

        _manualCooldownTimer = Mathf.Max(0f, _manualCooldownTimer - Mathf.Max(0f, deltaTime));
        if (_manualCooldownTimer > 0f)
            return;

        int next = _pendingManualIndex;
        if (next >= 0 && next < _equipped.Count) StartManualMode(next);
    }

    // Completes reload/switch: restore manual ammo and make the selected weapon's Q ready.
    private void StartManualMode(int index)
    {
        if (_equipped.Count == 0)
            return;

        CancelHeldAbilities();
        _currentManualIndex = Mathf.Clamp(index, 0, _equipped.Count - 1);
        _manualCooldownTimer = 0f;
        _activeManualCycleDuration = 0f;
        _pendingManualIndex = -1;

        for (int i = 0; i < _equipped.Count; i++)
        {
            WeaponInstance equippedRuntime = _equipped[i].Runtime;
            if (equippedRuntime != null)
                equippedRuntime.State = i == _currentManualIndex ? WeaponState.Manual : WeaponState.Automatic;
        }

        _mountController?.SetManualWeapon(_equipped[_currentManualIndex]);

        WeaponInstance runtime = _equipped[_currentManualIndex].Runtime;
        if (runtime != null)
        {
            runtime.CurrentAmmo = WeaponMath.GetMaxManualAmmo(runtime, _stats);
            runtime.AbilityCooldownTimer = 0f;
        }
        GetAimDirection();
    }

    // Holds the outgoing weapon in cooldown until the incoming manual weapon is ready.
    private void EndManualMode()
    {
        if (_equipped.Count == 0 || IsManualCycleInProgress)
            return;

        WeaponInstance runtime = _equipped[_currentManualIndex].Runtime;
        if (runtime == null || runtime.State != WeaponState.Manual)
            return;

        CancelHeldAbilities();
        runtime.State = WeaponState.Cooldown;
        _pendingManualIndex = (_currentManualIndex + 1) % _equipped.Count;
        _activeManualCycleDuration = Mathf.Max(0f, GetManualCycleCooldownDuration());
        _manualCooldownTimer = _activeManualCycleDuration;
        _mountController?.RefreshWeaponModes();
        if (_manualCooldownTimer <= 0f) StartManualMode(_pendingManualIndex);
    }

    private void CancelHeldAbilities()
    {
        for (int i = 0; i < _equipped.Count; i++)
        {
            if (_equipped[i] is IHoldActiveAbilityBehaviour holdAbility)
                holdAbility.CancelActiveAbility();
        }
    }
}
