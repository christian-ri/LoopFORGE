using System.Text;
using System.Text.Json;

namespace LoopForge.Application;

public static class ProjectFormat
{
    public const string Extension = "lpfg";
    public const string Pattern = "*." + Extension;

    public static bool IsCurrent(string path) =>
        Path.GetExtension(path).Equals("." + Extension, StringComparison.OrdinalIgnoreCase);

    public static bool IsHydraulicProject(string path) =>
        IsCurrent(path) || Path.GetExtension(path).Equals(".loopforge", StringComparison.OrdinalIgnoreCase);

    public static bool IsBuildingFile(string path) =>
        IsCurrent(path) || path.EndsWith(".floor.json", StringComparison.OrdinalIgnoreCase);

    public static JsonDocument ReadObject(byte[] bytes)
    {
        int offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        var doc = JsonDocument.Parse(bytes.AsMemory(offset));
        if (doc.RootElement.ValueKind == JsonValueKind.Object) return doc;
        doc.Dispose();
        throw new JsonException("Expected a JSON project object.");
    }

    public static bool ContainsBuilding(JsonElement root) =>
        root.TryGetProperty("rooms", out _) && root.TryGetProperty("manifold", out _);
}
