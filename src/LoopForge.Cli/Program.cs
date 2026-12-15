using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LoopForge.Core;

namespace LoopForge.Cli;

public record Run(string Version, string InputSha256, Network Input, Study Hydraulic,
    HeatBalance BaselineHeat, HeatBalance Heat, DesignInput? Catalog, DesignResult? Design,
    FloorInput? Panel, FloorResult? Floor, WorkPlan? Plan, WorkSchedule? Work, Inspection? Inspection)
{
    public Status EngineeringApproval => Status.NOT_VERIFIED;
    public string StandardsProfile => "none";
    public Status Status
    {
        get
        {
            Status[] states = [Hydraulic.Status, Heat.Status, Design?.Status ?? Status.FEASIBLE,
                Floor?.Status ?? Status.FEASIBLE, Work?.Status ?? Status.FEASIBLE, Inspection?.Status ?? Status.FEASIBLE];
            return states.FirstOrDefault(s => s is not (Status.FEASIBLE or Status.REVIEW_REQUIRED),
                states.Contains(Status.REVIEW_REQUIRED) ? Status.REVIEW_REQUIRED : Status.FEASIBLE);
        }
    }
}

internal sealed class TimestampConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.GetString() is { } text &&
            (text.EndsWith('Z') || text.Length >= 6 && text[^6] is '+' or '-' && text[^3] == ':') &&
            reader.TryGetDateTimeOffset(out var value)) return value;
        throw new JsonException("Include Z or an explicit offset on the measurement timestamp.");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

public static class Program
{
    private const string Usage = """
        LoopFORGE  |  Flow Optimization, Routing and Graph Engineering
        loopforge ports <snapshot.json>
        loopforge <network.json> <new-directory> [--balance] [--lang en|de]
                  [--design products.json] [--floor panel.json] [--work tasks.json] [--readings field.json]
        """;

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new TimestampConverter(), new JsonStringEnumConverter(allowIntegerValues: false) },
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        AllowOutOfOrderMetadataProperties = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static T Parse<T>(byte[] bytes) where T : class =>
        JsonSerializer.Deserialize<T>(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? bytes.AsSpan(3) : bytes, Json)
        ?? throw new JsonException("Expected a JSON object.");

    private static byte[] Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 4_194_304) throw new InvalidDataException("Input exceeds the prototype limit of 4 MiB.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is ["--help"] or ["-h"]) { Console.WriteLine(Usage); return 0; }
        try
        {
            if (args is ["ports", var snapshot])
            {
                var physical = Physical.Compile(Parse<Snapshot>(Read(snapshot)));
                Console.WriteLine(JsonSerializer.Serialize(physical, Json));
                return 0;
            }
            if (args.Length < 2) throw new ArgumentException(Usage);
            var options = new Dictionary<string, string>();
            for (int i = 2; i < args.Length; i++)
            {
                string key = args[i];
                if (key == "--balance") options.Add(key, "yes");
                else if (key is "--design" or "--floor" or "--work" or "--readings" or "--lang" && i + 1 < args.Length)
                    options.Add(key, args[++i]);
                else throw new ArgumentException(Usage);
            }
            string language = options.GetValueOrDefault("--lang", "en");
            if (language is not ("en" or "de")) throw new ArgumentException(Usage);
            bool balance = options.ContainsKey("--balance");
            if (options.ContainsKey("--design") && !balance) throw new ArgumentException("--design requires --balance.");
            T? Load<T>(string option) where T : class =>
                options.TryGetValue(option, out string? path) ? Parse<T>(Read(path)) : null;

            string output = Path.GetFullPath(args[1]);
            if (Directory.Exists(output) || File.Exists(output))
                throw new IOException("Choose a new output directory. Existing files are preserved.");
            byte[] input = Read(args[0]);
            var network = Parse<Network>(input);
            var catalog = Load<DesignInput>("--design");
            var panel = Load<FloorInput>("--floor");
            var plan = Load<WorkPlan>("--work");
            var readings = Load<Measurements>("--readings");
            var digest = Convert.ToHexString(SHA256.HashData(input));
            var hydraulic = Balancing.Run(network, balance);
            var run = new Run(Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion,
                digest, network, hydraulic,
                Thermal.Evaluate(network, hydraulic.Baseline), Thermal.Evaluate(network, hydraulic.Result),
                catalog, catalog == null ? null : Design.Explore(network, catalog),
                panel, panel == null ? null : Floor.Route(panel),
                plan, plan == null ? null : Planning.Schedule(plan, hydraulic.Result),
                readings == null ? null : Commissioning.Compare(readings, digest, hydraulic));
            var files = new Dictionary<string, string>
            {
                ["results.json"] = JsonSerializer.Serialize(run, Json),
                ["network.svg"] = Graphics.Network(network, hydraulic.Result, language == "de"),
                ["report.html"] = Report.Render(run, language == "de")
            };
            if (balance) files["initial.svg"] = Graphics.Network(network, hydraulic.Baseline, language == "de");
            if (run.Floor?.Preview is { } preview) files["panel.svg"] = Graphics.Floor(panel!, preview);
            Directory.CreateDirectory(output);
            foreach (var (name, data) in files)
            {
                using var writer = new StreamWriter(File.Open(Path.Combine(output, name), FileMode.CreateNew, FileAccess.Write));
                writer.Write(data);
            }
            Console.WriteLine($"{run.Status}  {network.Name}  |  {hydraulic.Result.CycleCount} cycles  |  {hydraulic.Result.MaxLoopResidualPa:G4} Pa");
            if (balance)
                Console.WriteLine($"Flow deviation {hydraulic.Baseline.MaxRelativeError:P4} → {hydraulic.Result.MaxRelativeError:P4} ({hydraulic.Candidates} combinations)");
            Console.WriteLine(Path.Combine(output, "report.html"));
            return run.Status is Status.FEASIBLE or Status.REVIEW_REQUIRED ? 0 : 2;
        }
        catch (EngineeringException e) { return Error(e.Issue); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException or NotSupportedException)
        {
            return Error(new(Status.INVALID_INPUT, "cli.input", e.Message));
        }
    }

    private static int Error(Diagnostic issue)
    {
        Console.Error.WriteLine(JsonSerializer.Serialize(issue, Json));
        return 1;
    }
}
