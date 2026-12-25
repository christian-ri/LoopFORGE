using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LoopForge.Core;

namespace LoopForge.Application;

// PRD-05: index and LPFG snapshots use identical binding. The file is optional
// and pinned separately from the supplier archive and panel audit.
internal sealed class LocalPanelAuditConverter : JsonConverter<PanelAudit>
{
    sealed record Evidence(string Status,string Article);
    const string Digest="A48EB00D581D4841819A88C05AF4BCADFA4D6BE9C30B27701F52A8EB9FEF89EA";
    static readonly Lazy<Dictionary<string,PanelGrid>> grids=new(Load);
    internal static bool Available=>grids.Value.Count!=0;

    static Dictionary<string,PanelGrid> Load()
    {
        var path=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(PanelLibrary.CatalogPath))!,"panel-grids.json");
        try
        {
            if(!File.Exists(path))return [];
            var data=Engine.Read(path);
            if(Convert.ToHexString(SHA256.HashData(data))!=Digest)return [];
            return Engine.Parse<PanelGrid[]>(data).ToDictionary(grid=>grid.Status,StringComparer.Ordinal);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return [];
        }
    }

    public override PanelAudit Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
    {
        var evidence=JsonSerializer.Deserialize<Evidence>(ref reader,options) ?? throw new JsonException();
        return new(evidence.Status,evidence.Article){LocalGrid=grids.Value.GetValueOrDefault(evidence.Status)};
    }

    public override void Write(Utf8JsonWriter writer,PanelAudit value,JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer,new Evidence(value.Status,value.Article),options);
}
