using UnityEngine;

/// <summary>Applies permanent shop ranks to resolved in-run stats.</summary>
[DefaultExecutionOrder(-190)]
[DisallowMultipleComponent]
public class MetaProgressionApplier : MonoBehaviour
{
    private static readonly StatType[] UpgradeableStats =
    {
        StatType.DamageMultiplier, StatType.AttackSpeedMultiplier, StatType.ProjectileAreaSize,
        StatType.CriticalChance, StatType.CriticalDamage, StatType.MaxHealth,
        StatType.HealthRegeneration, StatType.PickupRange
    };

    private void Start() => Apply();

    public void Apply()
    {
        if (!TryGetComponent(out PlayerStats stats) || SaveManager.Instance == null) return;
        bool tutorial = TutorialDirector.IsActive;
        foreach (StatType stat in UpgradeableStats)
            stats.SetFinalMetaMultiplier(stat, tutorial ? 1f : SaveManager.Instance.GetMetaStatFinalMultiplier(stat));

        if (stats.GetDefinition(StatType.MaxHealth) != null && TryGetComponent(out PlayerHealth health))
            health.ApplyMaxHealthDelta(stats.GetMaxHealthTotal() - health.MaxHealth);
    }
}
