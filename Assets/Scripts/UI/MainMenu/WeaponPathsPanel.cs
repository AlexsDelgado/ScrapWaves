using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Scene-authored Overview/Paths presentation for the selected Arsenal weapon.</summary>
[DisallowMultipleComponent]
public sealed class WeaponPathsPanel : MonoBehaviour
{
    [Serializable]
    private sealed class PathCard
    {
        [SerializeField] private TMP_Text _name;
        [SerializeField] private TMP_Text _description;
        [SerializeField] private TMP_Text _status;
        [SerializeField] private Button _unlock;
        [SerializeField] private TMP_Text _unlockLabel;

        public Button Unlock => _unlock;

        public void Bind(string name, string description, string status, string action, bool canUnlock)
        {
            _name.text = string.IsNullOrWhiteSpace(name) ? "Not configured" : name;
            _description.text = string.IsNullOrWhiteSpace(name) ? string.Empty : description;
            _status.text = status;
            _unlockLabel.text = action ?? string.Empty;
            _unlock.interactable = canUnlock;
            _unlock.gameObject.SetActive(action != null);
        }
    }

    [SerializeField] private GameObject _tabs;
    [SerializeField] private Button _overviewTab;
    [SerializeField] private Button _pathsTab;
    [SerializeField] private GameObject _overviewSelected;
    [SerializeField] private GameObject _pathsSelected;
    [SerializeField] private RectTransform _overview;
    [SerializeField] private GameObject _paths;
    [SerializeField] private TMP_Text _hint;
    [SerializeField] private PathCard _pathA;
    [SerializeField] private PathCard _pathB;

    public event Action<bool> TabRequested;
    public event Action<WeaponUpgradePath> UnlockRequested;

    private void Awake()
    {
        _overviewTab.onClick.AddListener(ShowOverview);
        _pathsTab.onClick.AddListener(ShowPaths);
        _pathA.Unlock.onClick.AddListener(UnlockA);
        _pathB.Unlock.onClick.AddListener(UnlockB);
    }

    private void OnDestroy()
    {
        _overviewTab.onClick.RemoveListener(ShowOverview);
        _pathsTab.onClick.RemoveListener(ShowPaths);
        _pathA.Unlock.onClick.RemoveListener(UnlockA);
        _pathB.Unlock.onClick.RemoveListener(UnlockB);
    }

    public void Show(bool weapon, bool paths)
    {
        paths &= weapon;
        _tabs.SetActive(weapon);
        _overviewSelected.SetActive(!paths);
        _pathsSelected.SetActive(paths);
        _overview.anchorMax = new Vector2(1f, weapon ? .85f : 1f);
        _overview.gameObject.SetActive(!paths);
        _paths.SetActive(paths);
    }

    public void Bind(WeaponUpgradePath path, string name, string description, string status, string action, bool canUnlock)
        => (path == WeaponUpgradePath.PathA ? _pathA : _pathB).Bind(name, description, status, action, canUnlock);

    public void SetHint(string hint) => _hint.text = hint;
    public void FocusPathsTab() => _pathsTab.Select();

    private void ShowOverview() => TabRequested?.Invoke(false);
    private void ShowPaths() => TabRequested?.Invoke(true);
    private void UnlockA() => UnlockRequested?.Invoke(WeaponUpgradePath.PathA);
    private void UnlockB() => UnlockRequested?.Invoke(WeaponUpgradePath.PathB);

    public static string Describe(WeaponType weapon, WeaponUpgradePath path) => (weapon, path) switch
    {
        (WeaponType.Flamethrower, WeaponUpgradePath.PathA) => "Burn lasts longer and leaves pools of fire.",
        (WeaponType.Flamethrower, WeaponUpgradePath.PathB) => "Slows instead of burning. The ability freezes enemies.",
        (WeaponType.AutomaticCannon, WeaponUpgradePath.PathA) => "Fires faster and gains a sustained burst ability.",
        (WeaponType.AutomaticCannon, WeaponUpgradePath.PathB) => "Pierces targets. Manual fire hits elites and bosses harder.",
        (WeaponType.RocketLauncher, WeaponUpgradePath.PathA) => "Wider blasts knock enemies back and make them take more damage.",
        (WeaponType.RocketLauncher, WeaponUpgradePath.PathB) => "Smaller blasts scatter fragments. The ability releases a cluster.",
        (WeaponType.Mortar, WeaponUpgradePath.PathA) => "Shells burst midair into fragments. The ability rains down shells.",
        (WeaponType.Mortar, WeaponUpgradePath.PathB) => "Shells explode repeatedly in the same spot.",
        (WeaponType.RotatingBlade, WeaponUpgradePath.PathA) => "Adds more blades to each attack.",
        (WeaponType.RotatingBlade, WeaponUpgradePath.PathB) => "Hits harder and replaces the thrust ability with a dash.",
        _ => string.Empty
    };
}
