using UnityEngine;

[DisallowMultipleComponent]
public sealed class WeaponPathsPanel : MonoBehaviour
{
    [SerializeField] private GameObject _tabs;
    [SerializeField] private RectTransform _overview;
    [SerializeField] private GameObject _paths;

    public void ShowOverview()
    {
        _tabs.SetActive(false);
        _paths.SetActive(false);
        _overview.anchorMax = Vector2.one;
        _overview.gameObject.SetActive(true);
    }

    public static string Describe(WeaponType weapon, WeaponUpgradePath path) => (weapon, path) switch
    {
        (WeaponType.Flamethrower, WeaponUpgradePath.None) =>
            "<b>Manual mode:</b> Sweep nearby enemies with a stream of fire.\n<b>Auto mode:</b> Launch a stream of fire in the direction of your movement.\n<b>Active ability:</b> Launch a ring of fire around you that knocks enemies back.",
        (WeaponType.Flamethrower, WeaponUpgradePath.PathA) =>
            "Leave fuel puddles at the feet of hit enemies.\n<b>Active ability:</b> Create a massive fuel puddle at your feet, along with a ring of fire.",
        (WeaponType.Flamethrower, WeaponUpgradePath.PathB) =>
            "Deal less damage, but slow down all enemies hit.\n<b>Active ability:</b> Freeze all enemies caught in the ring of frost.",
        (WeaponType.AutomaticCannon, WeaponUpgradePath.None) =>
            "<b>Manual mode:</b> Fire high-accuracy 5-round bursts. Critical damage on weakspots.\n<b>Auto mode:</b> Fire medium-accuracy 3-round bursts at the nearest target.\n<b>Active ability:</b> Fire a massive burst of bullets.",
        (WeaponType.AutomaticCannon, WeaponUpgradePath.PathA) =>
            "Replace bursts with continuous fire at a higher fire rate.\n<b>Active ability:</b> Fire a sustained burst of bullets.",
        (WeaponType.AutomaticCannon, WeaponUpgradePath.PathB) =>
            "Replace bursts with a single piercing shot that deals extra damage to variants, elites and bosses. Massive weakspot damage.\n<b>Active ability:</b> Charge for a second, then fire an infinitely piercing bullet that deals weakspot damage to all enemies hit.",
        (WeaponType.RocketLauncher, WeaponUpgradePath.None) =>
            "<b>Manual mode:</b> Fire a rocket that damages enemies in an area around the impact point.\n<b>Auto mode:</b> Fire a burst of rockets at the closest enemy.\n<b>Active ability:</b> " + RocketTargeting,
        (WeaponType.RocketLauncher, WeaponUpgradePath.PathA) =>
            "Cause bigger blasts that deal high knockback and leave enemies more vulnerable to damage.\n<b>Active ability:</b> " + RocketTargeting,
        (WeaponType.RocketLauncher, WeaponUpgradePath.PathB) =>
            "Cause smaller blasts that spray grapeshot behind the enemy hit.\n<b>Active ability:</b> Fire a single massive rocket that fires a disc of smaller projectiles around the impact point.",
        (WeaponType.Mortar, WeaponUpgradePath.None) =>
            "<b>Manual mode:</b> Fire explosive shells in a high arc at the targeted point.\n<b>Auto mode:</b> Fire a shell at a random enemy within the weapon's range.\n<b>Active ability:</b> Mark a spot to signal a barrage of explosive shells to rain around it.",
        (WeaponType.Mortar, WeaponUpgradePath.PathA) =>
            "Fire shells that burst into grapeshot before reaching the ground.\n<b>Active ability:</b> Mark a spot to signal a long-lasting barrage of shells to rain around it.",
        (WeaponType.Mortar, WeaponUpgradePath.PathB) =>
            "Fire shells that detonate multiple times at their impact point.\n<b>Active ability:</b> Mark a spot to signal a barrage of multi-charged shells to rain around it.",
        (WeaponType.RotatingBlade, WeaponUpgradePath.None) =>
            "<b>Manual mode:</b> Cut through enemies with a short-range swipe.\n<b>Auto mode:</b> The blade orbits around you, dealing damage to all enemies it hits.\n<b>Active ability:</b> Stab in a straight line, dealing damage to all enemies caught in the area.",
        (WeaponType.RotatingBlade, WeaponUpgradePath.PathA) =>
            "Add more blades to all of your attacks that swipe in succession.\n<b>Active ability:</b> Stab multiple times in a straight line.",
        (WeaponType.RotatingBlade, WeaponUpgradePath.PathB) =>
            "Swipe at enemies for higher damage, but deal no knockback.\n<b>Active ability:</b> Perform a dash in a straight line that extends through all enemies hit, then deals damage in the area you traversed.",
        _ => string.Empty
    };

    private const string RocketTargeting =
        "Hold to highlight enemies in a cone in front of you, then release to fire a rocket at each. Stronger enemies can be targeted multiple times.";
}
