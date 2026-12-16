namespace LoopForge.Core;

/// <summary>A portable drawing reference in plan coordinates. It does not define the thermal envelope.</summary>
public record PlanUnderlay(string FileName, int? Page, string Sha256, Point Origin,
    double Width, double Height, double Scale, bool Calibrated)
{
    public byte[]? Image { get; init; }
    public Point[][]? Curves { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public PlanBox Bounds => new(Origin.X, Origin.Y, Width * Scale, Height * Scale);

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(FileName) || Sha256 is not { Length: 64 } ||
            !Sha256.All(char.IsAsciiHexDigit) || Page is <= 0 ||
            !double.IsFinite(Origin.X) || !double.IsFinite(Origin.Y) ||
            !Validation.Positive(Scale) || !Validation.Positive(Bounds.Width) || !Validation.Positive(Bounds.Height) ||
            (Image == null) == (Curves == null) || Image is { Length: < 1 or > 1_500_000 } ||
            Curves is { } curves && (curves.Length == 0 || curves.Sum(line => (long)line.Length) > 25000 ||
                curves.Any(line => line.Length < 2 || line.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))))
            throw new InvalidDataException("Ungültige oder zu große Grundrissunterlage.");
    }
}
