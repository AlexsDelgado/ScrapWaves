using System;
using System.Globalization;
using UnityEngine;

[CreateAssetMenu(fileName = "AdvancementBalanceProfile", menuName = "ScrapWaves/Balance/Advancement Balance Profile")]
public sealed class AdvancementBalanceProfile : ScriptableObject
{
    [Serializable]
    public struct Bonus
    {
        [Min(0f)] public float HealthPercent;
        [Min(0f)] public float DamagePercent;
        [Min(0f)] public float SpeedPercent;

        [Min(0f)] public float ScrapGainPercent;

        public Bonus(float health, float damage, float speed, float scrapGain = 0f)
        {
            HealthPercent = health;
            DamagePercent = damage;
            SpeedPercent = speed;
            ScrapGainPercent = scrapGain;
        }
    }

    [Header("Bonuses added per victory")]
    [SerializeField] private Bonus _victory1 = DefaultBonus(1);
    [SerializeField] private Bonus _victory2 = DefaultBonus(2);
    [SerializeField] private Bonus _victory3 = DefaultBonus(3);
    [SerializeField] private Bonus _victory4 = DefaultBonus(4);
    [SerializeField] private Bonus _victory5 = DefaultBonus(5);
    [SerializeField] private Bonus _victory6 = DefaultBonus(6);
    [SerializeField] private Bonus _victory7 = DefaultBonus(7);
    [SerializeField] private Bonus _victory8 = DefaultBonus(8);
    [SerializeField] private Bonus _victory9 = DefaultBonus(9);

    public Bonus GetBonus(int level) => level switch
    {
        1 => _victory1,
        2 => _victory2,
        3 => _victory3,
        4 => _victory4,
        5 => _victory5,
        6 => _victory6,
        7 => _victory7,
        8 => _victory8,
        9 => _victory9,
        _ => default
    };

    public static Bonus DefaultBonus(int level) => level is > 0 and <= VictoryTier.Max
        ? new Bonus(10f, level % 3 == 1 ? 10f : 0f, level % 3 == 2 ? 10f : 0f, 5f)
        : default;

    public static string FormatPercent(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "%";
}
