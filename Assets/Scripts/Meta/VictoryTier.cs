using System.Collections.Generic;
using UnityEngine;

/// <summary>Escape-based difficulty is captured once at the start of a run.</summary>
public readonly struct VictoryTier
{
    public const int Max = 9;
    public const int StalkerEnrageTier = 3;
    public const int ScrapUnitsPerWhole = 10000;
    public readonly int Level;
    public readonly int ScrapBonusUnits;
    public readonly AdvancementBalanceProfile.Bonus Bonuses;

    public VictoryTier(int escapes, AdvancementBalanceProfile profile = null)
    {
        Level = Mathf.Clamp(escapes, 0, Max);
        ScrapBonusUnits = 0;
        var total = new AdvancementBalanceProfile.Bonus();
        for (int level = 1; level <= Level; level++)
        {
            var bonus = GetBonus(profile, level);
            total.HealthPercent += bonus.HealthPercent;
            total.DamagePercent += bonus.DamagePercent;
            total.SpeedPercent += bonus.SpeedPercent;
            ScrapBonusUnits += ScrapPercentToUnits(bonus.ScrapGainPercent);
        }
        total.ScrapGainPercent = ScrapBonusUnits / 100f;
        Bonuses = total;
    }

    public float Hp => 1f + Bonuses.HealthPercent / 100f;
    public float Damage => 1f + Bonuses.DamagePercent / 100f;
    public float Speed => 1f + Bonuses.SpeedPercent / 100f;
    public bool CanRotateBenches => Level >= 3;
    public bool Endless => Level >= 9;
    public bool BossEnrages(bool stalker) => Level >= (stalker ? StalkerEnrageTier : 6);
    public static VictoryTier Current => GameManager.Instance != null && !TutorialDirector.IsActive
        ? GameManager.Instance.RunTier : default;
    public static float ApplyFinal(float inRunValue, float multiplier) => inRunValue * multiplier;

    public static string Describe(int level, AdvancementBalanceProfile profile = null)
    {
        if (level is < 1 or > Max)
            return string.Empty;

        var lines = new List<string>(5);
        var bonus = GetBonus(profile, level);
        if (bonus.HealthPercent > 0f)
        {
            string health = AdvancementBalanceProfile.FormatPercent(bonus.HealthPercent);
            lines.Add($"{health} extra health on all enemies" + (level == 1 && bonus.DamagePercent > 0f ? "." : ""));
        }
        if (bonus.DamagePercent > 0f)
            lines.Add($"{AdvancementBalanceProfile.FormatPercent(bonus.DamagePercent)} extra damage on all enemies");
        if (bonus.SpeedPercent > 0f)
            lines.Add($"{AdvancementBalanceProfile.FormatPercent(bonus.SpeedPercent)} extra speed on all enemies");

        switch (level)
        {
            case StalkerEnrageTier:
                lines.Add("Tinkering Benches now have a growing chance to break after each use");
                lines.Add("The Stalker just got harder!");
                break;
            case 6:
                lines.Add("The Destroyer just got harder!");
                break;
            case 9:
                lines.Add("Endless Mode unlocked!");
                lines.Add("Something rumbles underneath the Scrapyard…");
                break;
        }

        int scrapUnits = ScrapPercentToUnits(bonus.ScrapGainPercent);
        if (scrapUnits > 0)
            lines.Add($"+{AdvancementBalanceProfile.FormatPercent(scrapUnits / 100f)} Scrap gained");

        return lines.Count > 0 ? string.Join("\n", lines) : "No bonuses at this advancement.";
    }

    private static int ScrapPercentToUnits(float percent) =>
        float.IsNaN(percent) ? 0 : Mathf.RoundToInt(Mathf.Clamp(percent, 0f, 10000f) * 100f);

    private static AdvancementBalanceProfile.Bonus GetBonus(AdvancementBalanceProfile profile, int level) =>
        profile != null ? profile.GetBonus(level) : AdvancementBalanceProfile.DefaultBonus(level);
}
