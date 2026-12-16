using System.Globalization;
using LoopForge.Core;

namespace LoopForge.Application;

public static class LocalClimate
{
    public const string Version = "1-64bcc3f1";
    public const string Reference = "mepbau-Klimadaten · CC BY 4.0 · abgeleiteter Auslegungswert";
    static readonly Lazy<Dictionary<string, ClimateLocation>> Catalog = new(ReadCatalog);

    public static ClimateLocation? Find(string postalCode) => GermanClimate.IsPostalCode(postalCode)
        ? Catalog.Value.GetValueOrDefault(postalCode) : null;

    static Dictionary<string, ClimateLocation> ReadCatalog()
    {
        using var resource = typeof(LocalClimate).Assembly.GetManifestResourceStream("LoopForge.Climate.tsv")
            ?? throw new InvalidDataException("Bundled German climate catalog is missing.");
        using var reader = new StreamReader(resource);
        const string header = "postal_code\tdesign_c_tenths\tannual_mean_c_tenths\taltitude_m\tmethod\tlocality";
        if (reader.ReadLine() != header) throw new InvalidDataException("Unexpected climate catalog version.");
        var catalog = new Dictionary<string, ClimateLocation>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            double Temperature(int field) => int.Parse(fields[field], CultureInfo.InvariantCulture) / 10.0;
            var evidence = new LocalClimateSnapshot(fields[0], Temperature(1), Temperature(2),
                int.Parse(fields[3], CultureInfo.InvariantCulture), Version, fields[4]);
            catalog.Add(fields[0], new(fields[5], fields[0], "Deutschland", Reference, true) { Local = evidence });
        }
        return catalog;
    }
}
