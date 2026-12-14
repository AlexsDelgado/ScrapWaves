using System.Collections.Generic;
using System.Globalization;

/// <summary>On-demand, observation-only diagnostics. Implementations must not simulate combat.</summary>
public interface IWeaponDiagnostics
{
    WeaponDiagnosticsSnapshot CaptureDiagnostics();
}

public readonly struct WeaponDiagnosticValue
{
    public string Label { get; }
    public string Value { get; }
    public float? Number { get; }
    public string Unit { get; }
    public WeaponDiagnosticValue(string label, string value, float? number = null, string unit = "")
    {
        Label = label;
        Value = value;
        Number = number;
        Unit = unit;
    }
}

public sealed class WeaponDiagnosticSection
{
    private readonly List<WeaponDiagnosticValue> _values = new();
    public string Name { get; }
    public IReadOnlyList<WeaponDiagnosticValue> Values => _values.AsReadOnly();
    internal WeaponDiagnosticSection(string name) { Name = name; }
    internal WeaponDiagnosticSection Add(string label, string value)
    {
        _values.Add(new WeaponDiagnosticValue(label, value));
        return this;
    }
    internal WeaponDiagnosticSection Add(string label, float value, string unit = "") =>
        AddNumber(label, value, unit);

    private WeaponDiagnosticSection AddNumber(string label, float value, string unit)
    {
        _values.Add(new WeaponDiagnosticValue(label, value.ToString("0.###", CultureInfo.InvariantCulture) + unit, value, unit));
        return this;
    }
}

public sealed class WeaponDiagnosticsSnapshot
{
    public IReadOnlyList<WeaponDiagnosticSection> Sections { get; }
    internal WeaponDiagnosticsSnapshot(List<WeaponDiagnosticSection> sections) { Sections = sections.AsReadOnly(); }
}
