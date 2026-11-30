using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Read-only index of material drops from the current level's spawn rules.</summary>
public sealed class CraftingMaterialSources
{
    public readonly struct Source
    {
        public readonly string Name;
        public readonly string PrefabName;
        public readonly Color32 SilhouetteTint;
        internal readonly bool IsVariant;
        internal Source(string name, string prefabName, Color32 tint, bool isVariant)
        {
            Name = name;
            PrefabName = prefabName;
            SilhouetteTint = tint;
            IsVariant = isVariant;
        }
    }

    private readonly Dictionary<MaterialType, List<Source>> _byMaterial = new();
    private static readonly Regex Words = new(@"(?<=[a-z0-9])(?=[A-Z])");

    public IReadOnlyList<Source> Get(MaterialType material) =>
        _byMaterial.TryGetValue(material, out var names) ? names : Array.Empty<Source>();

    public static CraftingMaterialSources Build(Scene scene, Action<string> warn = null)
    {
        var result = new CraftingMaterialSources();
        if (!scene.IsValid() || !scene.isLoaded) return result;

        var roots = scene.GetRootGameObjects();
        var namesByPrefab = new Dictionary<GameObject, string>();
        var activePrefabs = new HashSet<GameObject>();
        var variants = new HashSet<GameObject>();
        var elitePrefabs = new List<GameObject>();
        var bossPrefabs = new List<GameObject>();
        foreach (var root in roots)
        {
            foreach (var orbital in root.GetComponentsInChildren<OrbitalSpawner>())
            {
                if (!orbital.gameObject.activeInHierarchy || !TutorialDirector.IsEnabledForNormalRun(orbital) || orbital.SpawnConfig?.Entries == null) continue;
                foreach (var entry in orbital.SpawnConfig.Entries)
                {
                    if (entry?.Prefab == null) continue;
                    namesByPrefab[entry.Prefab] = Words.Replace(entry.Kind.ToString(), " ");
                    if (entry.IsVariant) variants.Add(entry.Prefab);
                    if (entry.BaseWeight > 0) activePrefabs.Add(entry.Prefab);
                }
            }
            foreach (var zone in root.GetComponentsInChildren<ZoneSpawner>())
                if (zone.gameObject.activeInHierarchy && TutorialDirector.IsEnabledForNormalRun(zone) && zone.ConfiguredEnemyPrefab != null)
                    activePrefabs.Add(zone.ConfiguredEnemyPrefab);
            foreach (var elite in root.GetComponentsInChildren<OverheatEliteWaveSpawner>())
                if (elite.isActiveAndEnabled) elite.CollectElitePrefabs(elitePrefabs, positiveCountsOnly: true);
            foreach (var boss in root.GetComponentsInChildren<BossManager>())
                if (boss.isActiveAndEnabled) boss.CollectBossPrefabs(bossPrefabs);
        }

        var elites = new HashSet<GameObject>(elitePrefabs);
        activePrefabs.UnionWith(elitePrefabs);
        activePrefabs.UnionWith(bossPrefabs);
        // Several prefabs share one drop table; validate and resolve each table only once.
        var tableMaterials = new Dictionary<MaterialDropConfig, HashSet<MaterialType>>();
        foreach (var prefab in activePrefabs)
        {
            var drop = prefab.GetComponent<EnemyMaterialDrop>();
            if (drop == null || !drop.enabled || drop.DropAmount <= 0 || drop.DropConfig == null) continue;
            if (!tableMaterials.TryGetValue(drop.DropConfig, out var materials))
            {
                materials = CollectRollableMaterials(drop.DropConfig, warn);
                tableMaterials.Add(drop.DropConfig, materials);
            }
            bool isElite = elites.Contains(prefab);
            bool isBoss = bossPrefabs.Contains(prefab);
            string name = !isElite && namesByPrefab.TryGetValue(prefab, out string label)
                ? label : GetPrefabLabel(prefab.name, isElite);
            foreach (var material in materials)
            {
                if (!result._byMaterial.TryGetValue(material, out var sources))
                    result._byMaterial.Add(material, sources = new List<Source>());
                string sourceName = !isElite && !isBoss && MaterialCatalog.GetCategory(material) == MaterialCategory.Rare
                    ? name + " (Rare)" : name;
                if (!sources.Exists(source => source.Name == sourceName))
                    sources.Add(new Source(sourceName, prefab.name, GetSilhouetteTint(prefab.name, isElite), isElite || variants.Contains(prefab)));
            }
        }
        foreach (var sources in result._byMaterial.Values) sources.Sort(CompareSources);
        return result;
    }

    /// <summary>Mirrors the reachable choices in TryRoll without rolling RNG or changing drop balance.</summary>
    public static HashSet<MaterialType> CollectRollableMaterials(MaterialDropConfig config, Action<string> warn = null)
    {
        var materials = new HashSet<MaterialType>();
        var pool = config != null ? config.Pool : null;
        if (pool == null || pool.Count == 0 || !(config.DropChance > 0f)) return materials;

        float cumulative = 0f;
        bool malformed = false;
        foreach (var entry in pool)
        {
            if (entry == null || float.IsNaN(entry.WeightPercent) || float.IsInfinity(entry.WeightPercent) || entry.WeightPercent < 0f)
            {
                malformed = true;
                continue;
            }
            if (entry.WeightPercent == 0f) continue;
            if (cumulative < 100f && Enum.IsDefined(typeof(MaterialType), entry.Material))
                materials.Add(entry.Material);
            if (!Enum.IsDefined(typeof(MaterialType), entry.Material)) malformed = true;
            cumulative += entry.WeightPercent;
        }

        // TryRoll uses the actual final entry for the unallocated portion, even at zero weight.
        var last = pool[pool.Count - 1];
        if (cumulative < 100f && last != null && Enum.IsDefined(typeof(MaterialType), last.Material))
            materials.Add(last.Material);

        if (malformed || !Mathf.Approximately(cumulative, 100f))
            warn?.Invoke($"Material drop table '{config.name}' has invalid entries or weights totaling {cumulative:0.##}%. Check its authored weights and TryRoll fallback.");
        return materials;
    }

    private static int CompareSources(Source a, Source b)
    {
        int family = FamilyOrder(a.PrefabName).CompareTo(FamilyOrder(b.PrefabName));
        if (family != 0) return family;
        int variant = a.IsVariant.CompareTo(b.IsVariant);
        return variant != 0 ? variant : StringComparer.Ordinal.Compare(a.Name, b.Name);
    }

    private static int FamilyOrder(string prefab) => prefab switch
    {
        "EnemyPro" or "Slime (variant)" or "Slime_Elite" => 0,
        "Drone" or "Drone (variant)" or "Drone_Elite" => 1,
        "Chaser" or "Chaser (variant)" or "Chaser_Elite" => 2,
        _ => 3
    };

    private static Color32 GetSilhouetteTint(string prefab, bool elite)
    {
        var grey = new Color32(165, 171, 168, 255);
        if (!elite) return grey;
        return prefab switch
        {
            "Slime_Elite" => new Color32(118, 220, 122, 255),
            "Drone_Elite" => new Color32(245, 211, 90, 255),
            "Chaser_Elite" => new Color32(105, 172, 255, 255),
            _ => grey
        };
    }

    private static string GetPrefabLabel(string name, bool elite)
    {
        // Stable player-facing labels for the current authored elite prefabs, not a drop map.
        if (elite)
            return name switch
            {
                "Slime_Elite" => "Hellfire Slime",
                "Drone_Elite" => "Bomber Drone",
                "Chaser_Elite" => "Shocker Bot",
                _ => Words.Replace(name.Replace("_Elite", "").Replace('_', ' '), " ") + " (Elite)"
            };
        return Words.Replace(name.Replace('_', ' '), " ");
    }
}
