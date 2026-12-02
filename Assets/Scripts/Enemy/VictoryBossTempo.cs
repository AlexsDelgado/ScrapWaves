using UnityEngine;

public static class VictoryBossTempo
{
    public static float Resolve(VictoryTier tier, bool stalker, float healthFraction,
        float initialBonus = .1f, float maximumBonus = .5f)
    {
        if (!tier.BossEnrages(stalker) || healthFraction > .5f) return 1f;
        return 1f + Mathf.Lerp(initialBonus, Mathf.Max(initialBonus, maximumBonus),
            Mathf.InverseLerp(.5f, 0f, healthFraction));
    }

    public static float Resolve(EnemyHealth health, bool stalker, float initialBonus, float maximumBonus) =>
        health == null || health.MaxHealth <= 0 ? 1f :
        Resolve(VictoryTier.Current, stalker, (float)health.CurrentHealth / health.MaxHealth, initialBonus, maximumBonus);
}
