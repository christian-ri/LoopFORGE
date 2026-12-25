using System.Text.Json.Serialization;

namespace LoopForge.Core;

// PRD-05. A published conversion grid is not a continuous manufacturer operating envelope.
public sealed record PanelAudit(string Status,string Article)
{
    [JsonIgnore] public string Note=>Status switch
    {
        "VDI"=>"VDI geprüft · KERMI Technik S. 162–163",
        "match"=>"VDI + ETIM geprüft · Purmo Technik S. 62–63",
        "dimensions"=>"abweichende Maße",
        "exponent"=>"abweichender Exponent",
        "output"=>"Abweichung bei 55/45/20",
        "rated"=>"abweichende Bezugsleistung",
        "ambiguous"=>"mehrdeutige Artikelzuordnung",
        _=>"Abgleich fehlt"
    };
}

public static class PanelConversion
{
    public const string Kermi="Kermi-X2-LMTD-v1";
    public const string Purmo="Purmo-Compact-LMTD-v1";
    public static string? Grid(PanelSource panel)=>panel switch
    {
        {Brand:"KERMI",Revision:"20260127",Audit.Status:"VDI",
            SourceSha256:"48e59913e2e24f656d8c611a491ed4e90b55300b1d6ad4335597bc4386cb5a81"}
            when panel.Series.StartsWith("therm-x2 ",StringComparison.Ordinal)=>Kermi,
        {Brand:"Purmo",Revision:"20260623",Audit.Status:"match",
            SourceSha256:"c8ddc2be80615746c612be7ef340c8ce9a65d4dbeb09422e2bf4303a88792bb4"}
            when panel.Series.Contains("Compact",StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(panel.Audit.Article)=>Purmo,
        _=>null
    };

    // RAD-001. Subset of explicit temperature triples in both conversion tables.
    // No interpolation across unlisted supply, return or room temperatures.
    public static bool Covers(string grid,double supply,double ret,double room)
    {
        if(grid is not (Kermi or Purmo))return false;
        if(supply==75 && ret==65 && room==20)return true;
        return room is 12 or 15 or 18 or 20 or 22 or 24 &&
            (supply is 40 or 45 or 50 or 55 or 60 || grid==Purmo && supply==35) &&
            ret is 30 or 35 or 40 or 45 or 50 or 55 && ret<supply;
    }

    internal static bool Matches(PanelSource c,string? model,double? watts,double? excess,double? exponent,
        double? width,double? height,double? depth)=>c.Model==model && c.RatedWatts==watts &&
        excess==50 && c.RatedExcessK==50 && c.Exponent==exponent &&
        c.WidthM==width && c.HeightM==height && c.DepthM==depth;
}
