using System;
using UnityEngine;

[CreateAssetMenu(fileName = "ScrapBalanceProfile", menuName = "ScrapWaves/Balance/Scrap Balance Profile")]
public sealed class ScrapBalanceProfile : ScriptableObject
{
    [Serializable]
    public struct Tuning
    {
        [Header("Enemy pickups")]
        [Min(0)] public int ScrapPerPickup;
        [Range(0f, 100f)] public float EnemyDropPercent;
        [Min(1f)] public float ScavengingReference;

        [Header("Immediate boss reward (inclusive)")]
        [Min(0)] public int BossRewardMin;
        [Min(0)] public int BossRewardMax;

        [Header("End-of-run payout")]
        [Min(0)] public int ScrapPerBossAtRunEnd;
        [Min(0f), Tooltip("Seconds survived per Scrap. Zero disables this reward.")]
        public float SurvivalSecondsPerScrap;
        [Min(0)] public int ScrapPerCommonMaterial;
        [Min(0)] public int ScrapPerRareMaterial;

        public int PickupValue => Mathf.Max(0, ScrapPerPickup);

        public float DropChance(float scavenging) =>
            Mathf.Clamp01(EnemyDropPercent / 100f * (scavenging / Mathf.Max(1f, ScavengingReference)));

        public int RollBossReward()
        {
            int min = Mathf.Clamp(BossRewardMin, 0, int.MaxValue - 1);
            int max = Mathf.Clamp(BossRewardMax, min, int.MaxValue - 1);
            return UnityEngine.Random.Range(min, max + 1);
        }

        public int RunPayout(float survivalSeconds, int bosses, MaterialInventory inventory)
        {
            long scrap = (long)Mathf.Max(0, bosses) * Mathf.Max(0, ScrapPerBossAtRunEnd);
            if (SurvivalSecondsPerScrap > 0f)
                scrap += (long)Math.Min(int.MaxValue, Math.Round(Mathf.Max(0f, survivalSeconds) / SurvivalSecondsPerScrap));

            if (inventory != null)
            {
                foreach (MaterialType type in (MaterialType[])Enum.GetValues(typeof(MaterialType)))
                {
                    bool rare = type is MaterialType.JellifiedFuel or MaterialType.PlasticExplosive or MaterialType.Wiring;
                    int value = Mathf.Max(0, rare ? ScrapPerRareMaterial : ScrapPerCommonMaterial);
                    scrap += (long)inventory.GetAmount(type) * value;
                    if (scrap >= int.MaxValue) return int.MaxValue;
                }
            }

            return (int)Math.Min(scrap, int.MaxValue);
        }
    }

    [SerializeField] private Tuning _settings = Default;
    public Tuning Settings => _settings;

    public static Tuning Default => new()
    {
        ScrapPerPickup = 1,
        EnemyDropPercent = .1f,
        ScavengingReference = 50f,
        BossRewardMin = 5,
        BossRewardMax = 10,
        ScrapPerBossAtRunEnd = 25,
        SurvivalSecondsPerScrap = 10f,
        ScrapPerCommonMaterial = 1,
        ScrapPerRareMaterial = 5
    };
}
