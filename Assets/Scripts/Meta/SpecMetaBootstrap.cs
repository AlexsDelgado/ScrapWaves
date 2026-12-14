using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Registra challenges Spec (página 23), Path B unlockables, y asegura power-up / meta en el player.
/// </summary>
public static class SpecMetaBootstrap
{
    private static bool s_Registered;

    // Este hook corre UNA sola vez, al abrir el juego. Si se entra desde el menú, esa vez es la de TitleScreen (sin player),
    // y al cargar GameplayScene ya no vuelve a correr: el player quedaba sin TemporaryPowerupController ni
    // MetaProgressionApplier, y los VFX de powerups se quedaban siempre encendidos. Por eso también se engancha cada carga de escena.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void OnSceneLoaded()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        EnsurePlayerComponents();
        EnsureRegistered();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsurePlayerComponents();
        EnsureRegistered();
    }

    public static void EnsureRegistered()
    {
        if (s_Registered || SaveManager.Instance == null)
            return;

        var list = new List<AchievementDefinition>
        {
            AchievementDefinition.CreateRuntime(
                "first_kill", "First kill", "Defeat your first enemy.",
                AchievementConditionType.Custom, 1f, true, null, "first_kill",
                null, 10),
            AchievementDefinition.CreateRuntime(
                "first_death", "First death", "Die for the first time.",
                AchievementConditionType.Custom, 1f, true, null, "first_death",
                null, 10),
            AchievementDefinition.CreateRuntime(
                "first_extraction", "First extraction", "Escape through the exit door once.",
                AchievementConditionType.RunsCompletedTotal, 1f, true, null, null,
                null, 10),
            AchievementDefinition.CreateRuntime(
                "thaw_them_out", "Thaw them out", "Melt 2500 enemies with your flamethrower.",
                AchievementConditionType.WeaponKillsTotal, 2500f, true, "Flamethrower", null,
                null, 50),
            AchievementDefinition.CreateRuntime(
                "to_little_pieces", "To little pieces", "Explode 2500 enemies with your rocket launcher.",
                AchievementConditionType.WeaponKillsTotal, 2500f, true, "RocketLauncher", null,
                null, 50),
            AchievementDefinition.CreateRuntime(
                "make_it_rain", "Make it rain", "Kill 2500 enemies with your mortar.",
                AchievementConditionType.WeaponKillsTotal, 2500f, true, "Mortar", null,
                null, 50),
            AchievementDefinition.CreateRuntime(
                "go_for_the_head", "Go for the head", "Kill 2500 enemies with your automatic cannon.",
                AchievementConditionType.WeaponKillsTotal, 2500f, true, "AutomaticCannon", null,
                null, 50),
            AchievementDefinition.CreateRuntime(
                "studied_the_blade", "Studied the blade", "Kill 2500 enemies with your rotating blade.",
                AchievementConditionType.WeaponKillsTotal, 2500f, true, "RotatingBlade", null,
                null, 50),
            AchievementDefinition.CreateRuntime(
                "high_value_targets", "High-value targets", "Kill 250 variant, elite or boss enemies.",
                AchievementConditionType.EliteOrBossKillsTotal, 250f, true, null, null,
                "Shop_Head_BountyHunterModule", 40),
            AchievementDefinition.CreateRuntime(
                "resourcefulness", "Resourcefulness is a virtue", "Loot 10000 drops.",
                AchievementConditionType.DropsLootedTotal, 10000f, true, null, null,
                "Shop_Head_ScavengerModule", 40),
            AchievementDefinition.CreateRuntime(
                "not_how_you_heal", "Not how you heal yourself", "Go from 100% to 0% HP in under 5 seconds.",
                AchievementConditionType.RunChallenge, 1f, false, null, "not_how_you_heal",
                "Shop_Core_ScrapReassembly", 30),
            AchievementDefinition.CreateRuntime(
                "survival_adept", "Survival adept", "Spend 2 minutes without taking damage.",
                AchievementConditionType.RunChallenge, 120f, false, null, "survival_adept",
                "Shop_Core_ElectromagneticShield", 30),
            AchievementDefinition.CreateRuntime(
                "one_shot_one_kill", "One shot, one kill", "Deal 1000 damage in a single shot.",
                AchievementConditionType.RunChallenge, 1000f, false, null, "one_shot_one_kill",
                "Shop_Arm_AdvancedTargetingModule", 30),
        };

        AchievementUiIcons.ApplyToAll(list);
        SaveManager.Instance.RegisterRuntimeAchievements(list);
        RegisterPathUnlockCards(SaveManager.Instance.AchievementCatalog);
        s_Registered = true;
    }

    private static void EnsurePlayerComponents()
    {
        PlayerMovement player = Object.FindAnyObjectByType<PlayerMovement>();
        if (player == null)
            return;

        if (player.GetComponent<TemporaryPowerupController>() == null)
            player.gameObject.AddComponent<TemporaryPowerupController>();
        if (player.GetComponent<MetaProgressionApplier>() == null)
            player.gameObject.AddComponent<MetaProgressionApplier>();
    }

    private static void RegisterPathUnlockCards(IReadOnlyList<AchievementDefinition> achievements)
    {
        UnlockCatalog catalog = Resources.Load<UnlockCatalog>("Meta/UnlockCatalog");
        if (catalog == null)
            return;

        for (int i = 0; i < catalog.Weapons.Count; i++)
        {
            WeaponData weapon = catalog.Weapons[i];
            if (weapon == null || string.IsNullOrEmpty(weapon.WeaponId))
                continue;
            string achievementId = PathAchievementId(weapon.WeaponId);
            if (achievementId == null)
                continue;
            AchievementDefinition requirement = null;
            foreach (var achievement in achievements)
            {
                if (achievement?.AchievementId != achievementId) continue;
                requirement = achievement;
                break;
            }
            catalog.RegisterRuntimePathUnlock(WeaponPathUnlockData.CreateRuntime(weapon, WeaponUpgradePath.PathB, requirement, 50));
        }
    }

    private static string PathAchievementId(string weaponId) => weaponId switch
    {
        "Flamethrower" => "thaw_them_out",
        "RocketLauncher" => "to_little_pieces",
        "Mortar" => "make_it_rain",
        "AutomaticCannon" => "go_for_the_head",
        "RotatingBlade" => "studied_the_blade",
        _ => null
    };
}
