using System;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "MetaProgressionBalanceProfile", menuName = "ScrapWaves/Balance/Meta Progression")]
public sealed class MetaProgressionBalanceProfile : ScriptableObject
{
    [Serializable]
    private struct StatBonus
    {
        public StatType Stat;
        [Min(0f)] public float PercentPerRank;
    }

    [Serializable]
    private struct ItemBonus
    {
        public PassiveItemData Item;
        [Min(0f)] public float PercentPerRank;
    }

    public const float DefaultStatPercentPerRank = 5f;
    public const float DefaultItemPercentPerRank = 10f;

    [Header("Stats: percentage added per rank")]
    [SerializeField, FormerlySerializedAs("_statOverrides")] private StatBonus[] _stats = Array.Empty<StatBonus>();

    [Header("Items: percentage compounded per rank")]
    [SerializeField, FormerlySerializedAs("_itemOverrides")] private ItemBonus[] _items = Array.Empty<ItemBonus>();

    public float GetStatPercentPerRank(StatType stat)
    {
        foreach (var entry in _stats)
            if (entry.Stat == stat)
                return Mathf.Max(0f, entry.PercentPerRank);

        return DefaultStatPercentPerRank;
    }

    public float GetItemPercentPerRank(string unlockId)
    {
        foreach (var entry in _items)
            if (entry.Item != null && entry.Item.UnlockId == unlockId)
                return Mathf.Max(0f, entry.PercentPerRank);

        return DefaultItemPercentPerRank;
    }

    public static float StatBonusPercent(float percentPerRank, int rank) => percentPerRank * rank;
    public static float ItemMultiplier(float percentPerRank, int rank) => Mathf.Pow(1f + percentPerRank / 100f, rank);
}
