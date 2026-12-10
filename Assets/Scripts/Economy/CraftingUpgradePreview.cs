using System;
using System.Collections.Generic;
using System.Linq;

public sealed class CraftingUpgradePreview
{
    public readonly struct Row
    {
        public readonly string Section, Label, Value;
        public Row(string section, string label, string value)
        {
            Section = section;
            Label = label switch
            {
                "Damage / hit (non-critical)" => "Damage / hit",
                "Damage / hit (elite, non-critical)" => "Elite damage / hit",
                "Damage / hit (boss, non-critical)" => "Boss damage / hit",
                "Damage / hit (critical)" => "Critical damage / hit",
                "Knockback (non-critical hit)" => "Knockback",
                "Burn damage / tick (non-critical)" => "Burn damage / tick",
                "Source damage before split (non-critical)" => "Source damage before split",
                _ => label
            };

            Value = value;
        }
        public override string ToString() => $"{Label}: {Value}";
    }

    public Row[] Changes { get; private set; } = Array.Empty<Row>();
    public string Notice { get; private set; }

    public static CraftingUpgradePreview Build(IWeaponBehaviour behaviour, bool maximum = false) =>
        maximum ? new CraftingUpgradePreview { Notice = "Max level." }
            : BuildForTarget(behaviour, (behaviour?.Runtime?.Level ?? 0) + 1, null);

    public static CraftingUpgradePreview BuildAdvanced(IWeaponBehaviour behaviour, WeaponUpgradePath path) =>
        path is WeaponUpgradePath.PathA or WeaponUpgradePath.PathB ? BuildForTarget(behaviour, 6, path) : Unavailable();

    private static CraftingUpgradePreview BuildForTarget(IWeaponBehaviour behaviour, int level, WeaponUpgradePath? path)
    {
        if (behaviour is not BasicProjectileWeapon weapon || weapon.Runtime?.Data == null) return Unavailable();
        var current = weapon.CaptureDiagnostics();
        var next = weapon.CaptureUpgradeDiagnostics(level, path);
        var rows = new List<Row>();
        Compare(rows, current, next, "Runtime", "Manual", label => label == "Maximum manual ammo");
        Compare(rows, current, next, "Manual", "Manual", IsGameplayStat);
        Compare(rows, current, next, "Automatic", "Auto", IsGameplayStat);
        Compare(rows, current, next, "Active Ability", "Ability", IsGameplayStat);
        return new CraftingUpgradePreview
        {
            Changes = rows.ToArray(),
            Notice = rows.Count == 0 ? "No stat changes." : "UPGRADE STATS"
        };
    }

    private static bool IsGameplayStat(string label) => !label.EndsWith(" source", StringComparison.Ordinal)
        && label is not ("Active areas" or "Visual lifetime" or "Damage" or "Critical hits");

    private static void Compare(List<Row> rows, WeaponDiagnosticsSnapshot current, WeaponDiagnosticsSnapshot next,
        string source, string section, Func<string, bool> include)
    {
        var before = Read(current, source);
        var after = Read(next, source);
        foreach (string key in before.Keys.Concat(after.Keys).Distinct().Where(include))
        {
            bool had = before.TryGetValue(key, out var first);
            bool has = after.TryGetValue(key, out var second);
            if (had && has && (first.Number.HasValue && second.Number.HasValue
                    ? first.Number == second.Number && first.Unit == second.Unit : first.Value == second.Value))
                continue;

            string oldValue = first.Value, newValue = second.Value;
            if (had && has && oldValue == newValue && first.Number.HasValue && second.Number.HasValue)
            {
                oldValue = FormattableString.Invariant($"{first.Number.Value:R}{first.Unit}");
                newValue = FormattableString.Invariant($"{second.Number.Value:R}{second.Unit}");
            }
            string value = !had ? $"Added: {newValue}" : !has ? $"Removed: {oldValue}" : $"{oldValue} → {newValue}";
            rows.Add(new Row(section, key == "Maximum manual ammo" ? "Ammo capacity" : key, value));
        }
    }

    public string Format(int column = 0, int columnCount = 1)
    {
        if (Changes.Length == 0) return column == 0 ? Notice : string.Empty;
        int start = (Changes.Length * column + columnCount - 1) / columnCount;
        int end = (Changes.Length * (column + 1) + columnCount - 1) / columnCount;
        return FormatGroups(Changes.Skip(start).Take(end - start));
    }

    public string[] FormatBySection() => Changes.GroupBy(row => row.Section).Select(FormatGroups).ToArray();

    private static string FormatGroups(IEnumerable<Row> rows) =>
        string.Join("\n", rows.GroupBy(row => row.Section).Select(group =>
            $"<color=#EDC17D><b>{group.Key}</b></color>\n" + string.Join("\n", group)));

    private static CraftingUpgradePreview Unavailable() => new() { Notice = "Gameplay preview unavailable." };

    private static Dictionary<string, WeaponDiagnosticValue> Read(WeaponDiagnosticsSnapshot snapshot, string section) =>
        (snapshot.Sections.FirstOrDefault(entry => entry.Name == section)?.Values ?? Array.Empty<WeaponDiagnosticValue>())
        .GroupBy(value => value.Label).ToDictionary(group => group.Key, group => group.First());
}
