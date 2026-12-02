using UnityEngine;

/// <summary>Escape-based difficulty is captured once at the start of a run.</summary>
public readonly struct VictoryTier
{
    public const int Max = 9;
    public const int StalkerEnrageTier = 3;
    public readonly int Level;
    public VictoryTier(int escapes) => Level = Mathf.Clamp(escapes, 0, Max);
    public float Hp => 1f + Level * .1f;
    public float Damage => 1f + ((Level + 2) / 3) * .1f;
    public float Speed => 1f + ((Level + 1) / 3) * .1f;
    public bool CanRotateBenches => Level >= 3;
    public bool Endless => Level >= 9;
    public bool BossEnrages(bool stalker) => Level >= (stalker ? StalkerEnrageTier : 6);
    public static VictoryTier Current => GameManager.Instance != null && !TutorialDirector.IsActive
        ? GameManager.Instance.RunTier : default;

    public static float ApplyFinal(float inRunValue, float multiplier) => inRunValue * multiplier;

    public static string Describe(int level)
    {
        const string health = "10% extra health on all enemies";
        const string damage = "\n10% extra damage on all enemies";
        const string speed = "\n10% extra speed on all enemies";
        return level switch
        {
            1 => health + "." + damage,
            2 or 5 or 8 => health + speed,
            StalkerEnrageTier => health + "\nTinkering Benches now have a growing chance to break after each use\nThe Stalker just got harder!",
            4 or 7 => health + damage,
            6 => health + "\nThe Destroyer just got harder!",
            9 => health + "\nEndless Mode unlocked!\nSomething rumbles underneath the Scrapyard…",
            _ => string.Empty
        };
    }
}
