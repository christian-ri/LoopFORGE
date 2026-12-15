namespace LoopForge.Core;

public sealed record Observation(string Component, DateTimeOffset RecordedAt, double FlowM3S, string? Setting,
    string? InstalledProduct = null,double? InletK = null,double? OutletK = null,string? EvidenceSha256 = null,
    string? Inspector = null,string? ObservationNote = null);
public sealed record Measurements(int SchemaVersion, string DesignSha256, bool Balanced, string Origin,
    double Tolerance, Observation[] Readings);
public sealed record Comparison(Observation Measured, double CalculatedM3S, string? CalculatedSetting,
    double RelativeError, bool WithinTolerance, bool? SettingMatches);
public sealed record Inspection(Status Status, Measurements Input, Comparison[] Comparisons);

public static class Commissioning
{
    // Comparing readings never changes the design or marks an inspection as complete.
    public static Inspection Compare(Measurements data, string digest, Study study)
    {
        if (data.SchemaVersion != 2 || string.IsNullOrWhiteSpace(data.Origin) ||
            !string.Equals(data.DesignSha256, digest, StringComparison.OrdinalIgnoreCase) ||
            data.Balanced != (study.Candidates > 0) || !double.IsFinite(data.Tolerance) || data.Tolerance is < 0 or >= 1 ||
            data.Readings is not { Length: > 0 } || data.Readings.Any(r => r == null ||
                !Validation.Key(r.Component) || r.RecordedAt == default || !double.IsFinite(r.FlowM3S) ||
                r.InletK is double inlet && !Validation.Positive(inlet) || r.OutletK is double outlet && !Validation.Positive(outlet) ||
                r.EvidenceSha256 is string digestValue && (digestValue.Length!=64 || !digestValue.All(Uri.IsHexDigit) ||
                    string.IsNullOrWhiteSpace(r.Inspector))))
            throw new EngineeringException(Status.INVALID_INPUT, "field.revision",
                "Check design digest, calculation mode, timestamp, tolerance and reading values.");

        var results = study.Result.Links.ToDictionary(f => f.Id);
        var comparisons = new List<Comparison>();
        foreach (var r in data.Readings)
        {
            if (!results.TryGetValue(r.Component, out var f) || Math.Abs(f.FlowM3S) < 1e-12 ||
                (r.Setting != null && f.Setting == null))
                throw new EngineeringException(Status.INVALID_INPUT, "field.component",
                    "Expected a known component with a nonzero reference flow and applicable setting.", r.Component);
            double difference = (r.FlowM3S - f.FlowM3S) / Math.Abs(f.FlowM3S);
            if (!double.IsFinite(difference))
                throw new EngineeringException(Status.INVALID_INPUT, "field.range", "Reading outside numerical range.", r.Component);
            comparisons.Add(new(r, f.FlowM3S, f.Setting, difference, Math.Abs(difference) <= data.Tolerance,
                r.Setting == null ? null : r.Setting == f.Setting));
        }
        return new(Status.REVIEW_REQUIRED, data, [.. comparisons]);
    }
}
