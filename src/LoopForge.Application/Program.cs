using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LoopForge.Core;

namespace LoopForge.Application;

public record DeviceFile(LiquidTable Liquid,DeviceRange[] Devices,SpeedFit[] Curves,ValveStages[] Valves);
public record Project(Network Network, bool Balance, DesignInput? Catalog = null, FloorInput? Panel = null,
    WorkPlan? Plan = null, Scenario? Scenario = null, double? AcceptedDiameterM = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Schematic? Layout { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public EvidenceMark[]? Evidence {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? StartingValues { get; init; }
}
public record Run(string Version, string InputSha256, string DesignSha256, Project Original, Network Input, Study Hydraulic,
    HeatBalance? BaselineHeat, HeatBalance Heat, DesignInput? Catalog, DesignResult? Design,
    FloorInput? Panel, FloorResult? Floor, WorkPlan? Plan, WorkSchedule? Work, Inspection? Inspection,
    Coverage[] Coverage, PlantReview Review,int Passes,Status Status,string[] Blockers)
{
    public Status EngineeringApproval => Status.NOT_VERIFIED;
    public string StandardsProfile => Original.Scenario?.Rules?.Id ?? "none";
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

public static partial class Engine
{
    private const string Usage = """
        LoopFORGE  |  Flow Optimization, Routing and Graph Engineering
        loopforge ports <snapshot.json>
        loopforge compile <snapshot.json> <enrichment.json> <new-network.json>
        loopforge products <radiators.csv|xml> <evidence.json> <YYYY-MM-DD> <new-batch.json>
        loopforge field <building.lpfg> <storey> <circuit> <local.surface.json> <new-study.json>
        loopforge library [building.lpfg] <new-gallery.html|new-library.json> [--storey ID]
        loopforge plant <network.json|building.lpfg> <local-duty.json> <new-study.json>
        loopforge transfer <domains.json> <new-study.json>
        loopforge manifold <zones.json> <new-network.json>
        loopforge slab <assembly.json> <new-study.json>
        loopforge surface <circuit-case.json> <new-study.json>
        loopforge building <building.lpfg|building.floor.json> <new-directory> [--storey ID]
        loopforge heatload <building.lpfg|building.floor.json> <new-directory>
        loopforge temperatures <building.lpfg> <local.heatpump.json> <new-report.json>
        loopforge scope <network.json> <scope.json> <new-work.json>
        loopforge length <project.lpfg> <drawing.ifc|dxf> <curve-index> <pipe-id> <new-directory>
        loopforge route <drawing.ifc|dxf> <route.json> <new.ifc|dxf|json>
        loopforge ifc-building <model.ifc> <new.lpfg>
        loopforge cad <drawing.ifc|dxf> <new.json|ifc|dxf> [unitless-metres-per-unit]
        loopforge <network.json> <new-directory> [--balance] [--lang en|de]
                  [--design products.json] [--floor panel.json] [--work tasks.json] [--readings field.json]
                  [--scenario conditions.json] [--accept-mm diameter]
        """;

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new LocalPanelAuditConverter(), new TimestampConverter(), new JsonStringEnumConverter(allowIntegerValues: false) },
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

    public static byte[] Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 4_194_304) throw new InvalidDataException("Input exceeds the prototype limit of 4 MiB.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    public static FieldCheck Field(BuildingFloorResult design,FloorRun run,FieldAssembly data)
    {
        var room=design.Rooms.Single(r=>r.Runs.Contains(run));
        double? solved=design.DistributionStudy?.Balance.Result.Links.Single(l=>l.Id==run.Id+"-load").FlowM3S;
        double flow=solved??run.DesignFlowM3S;
        return SurfaceField.Evaluate(run,data,room.Input.SurfaceLimitC+273.15,flow) with
            {SolvedFlow=solved.HasValue,FlowM3S=flow,Assembly=data};
    }

    public static PlantResult LocalPlant(Network network,string path)
    {
        var request=Parse<PlantRequest>(Read(path));
        if(!path.EndsWith(".plant.json",StringComparison.OrdinalIgnoreCase))return PlantDuty.Evaluate(network,request);
        string prefix=path[..^".plant.json".Length];
        var bytes=Read(prefix+".devices.json");
        var qualification=Parse<Qualification>(Read(prefix+".qualification.json"));
        if(!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),qualification.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Device file digest differs from its qualification.");
        var data=Parse<DeviceFile>(bytes);
        var controls=new LocalControls(qualification,data.Liquid,data.Devices,data.Curves,data.Valves);
        return PlantDuty.Evaluate(network,request,controls) with {Evidence=qualification};
    }

    public static Network PlantNetwork(FloorBuilding snapshot)
    {
        var loads=BuildingCalculation.Calculate(snapshot);
        var design=loads.Storeys.Length>1?BuildingDistribution.Parallel(loads):BuildingCalculation.Design(loads,null);
        return design.DistributionStudy?.Network??throw new InvalidDataException(design.DistributionIssue??"Missing distribution data.");
    }

    public static int Execute(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is ["--help"] or ["-h"]) { Console.WriteLine(Usage); return 0; }
        try
        {
            if(args is ["field",var fieldModel,var fieldLevel,var fieldId,var fieldProfile,var fieldOutput])
            {
                var design=BuildingCalculation.Design(BuildingCalculation.Calculate(Parse<FloorBuilding>(Read(fieldModel))),fieldLevel);
                var fieldRun=design.Rooms.SelectMany(r=>r.Runs).SingleOrDefault(r=>r.Id==fieldId)??
                    throw new InvalidDataException("Unknown circuit.");
                var data=Parse<FieldAssembly>(Read(fieldProfile));
                var check=Field(design,fieldRun,data);
                WriteNew(fieldOutput,JsonSerializer.Serialize(check,Json));
                Console.WriteLine($"{check.Status} · {check.Fine.PeakK-273.15:F2} °C peak · {check.PeakChangeK:F3} K mesh change");
                return 0;
            }
            if(args is ["library",_] or ["library",_,_] or ["library",_,_,"--storey",_])
            {
                var libraryPath=args.Length==2?args[1]:args[2];
                bool html=Path.GetExtension(libraryPath).Equals(".html",StringComparison.OrdinalIgnoreCase);
                if(!html&&!Path.GetExtension(libraryPath).Equals(".json",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Choose .html or .json for the generic equipment library.");
                var study=args.Length==2?null:BuildingCalculation.Design(
                    BuildingCalculation.Calculate(Parse<FloorBuilding>(Read(args[1]))),args.Length==5?args[4]:null);
                WriteNew(libraryPath,EquipmentLibrary.Render(html,study));
                return 0;
            }
            if(args is ["plant",var modelPath,var dutyPath,var studyPath])
            {
                var bytes=Read(modelPath);
                var dutyNetwork=ProjectFormat.IsCurrent(modelPath)
                    ?PlantNetwork(Parse<FloorBuilding>(bytes)):Parse<Network>(bytes);
                var report=LocalPlant(dutyNetwork,dutyPath);
                WriteNew(studyPath,JsonSerializer.Serialize(report,Json));
                Console.WriteLine($"{report.Status} · {report.Partial.Length} part-load trials · imposed duty, no approval");
                return 0;
            }
            if (args is ["surface", var surfaceInput, var surfaceOutput])
            {
                var circuit = Parse<SurfaceCircuitCase>(Read(surfaceInput));
                var point = SurfaceCircuit.Solve(circuit.Input, circuit.Mode, circuit.Value);
                WriteNew(surfaceOutput, JsonSerializer.Serialize(new SurfaceCircuitReport(circuit, point), Json));
                Console.WriteLine($"{point.Water.UsefulW:F2} W up · {point.Water.DownwardW:F2} W down · {point.TotalDropPa / 1000:F2} kPa");
                return 0;
            }
            if(args is ["ifc-building",var sourceIfc,var newBuilding])
            {
                if(!ProjectFormat.IsCurrent(newBuilding))throw new InvalidDataException("Use a new .lpfg project.");
                var imported=IfcBuildingImport.Read(sourceIfc);
                WriteNew(newBuilding,JsonSerializer.Serialize(imported,Json));
                Console.WriteLine($"IFC · {imported.Layout!.Levels.Length} storeys · review required in Desktop.");
                foreach(var warning in imported.IfcSource!.Warnings)Console.Error.WriteLine(warning);
                return 0;
            }
            if(args is ["temperatures",var buildingPath,var requestPath,var outputPath])
            {
                var comparison=TemperatureSearch.Compare(Parse<FloorBuilding>(Read(buildingPath)),Parse<TemperatureRequest>(Read(requestPath)));
                WriteNew(outputPath,JsonSerializer.Serialize(comparison,Json));
                Console.WriteLine($"{comparison.Trials.Count(t=>t.Eligible)} of {comparison.Trials.Length} candidates within checked limits. No site approval.");
                return 0;
            }
            if (args is ["heatload",var heatInput,var heatOutput])
            {
                var study=BuildingCalculation.Calculate(Parse<FloorBuilding>(Read(heatInput)));
                PrintEnvelopeWarnings(study);
                BuildingExport.WriteHeatLoad(study,Path.GetFullPath(heatOutput));
                Console.WriteLine($"{study.Storeys.Length} storeys · room targets {study.RoomTargetsW:N0} W · screening");
                Console.WriteLine(study.Balance is {} buildingBalance
                    ? $"Internal building balance {buildingBalance.TotalW:N0} W including pickup {buildingBalance.PickupW:N0} W"
                    : "Building balance unavailable: incomplete envelope.");
                return 0;
            }
            if (args is ["building", var buildingInput, var buildingOutput, ..] && (args.Length==3 || args is [_,_,_,"--storey",_]))
            {
                var loads = BuildingCalculation.Calculate(Parse<FloorBuilding>(Read(buildingInput)));
                PrintEnvelopeWarnings(loads);
                var study = BuildingCalculation.Design(loads,args.Length==5?args[4]:null);
                BuildingExport.Write(study,Path.GetFullPath(buildingOutput),loads.Input);
                Console.WriteLine($"{study.Rooms.Length} rooms · {study.Rooms.Sum(r=>r.Runs.Length)} circuits");
                return 0;
            }
            if (args is ["compile", var source, var bindings, var target])
            {
                var compiled = Mapping.Compile(Parse<Snapshot>(Read(source)),Parse<Enrichment>(Read(bindings)));
                if (compiled.Network == null)
                {
                    Console.Error.WriteLine(JsonSerializer.Serialize(compiled.Issues,Json));
                    return 2;
                }
                WriteNew(target,JsonSerializer.Serialize(compiled.Network,Json));
                return 0;
            }
            if (args is ["products",var file,var evidence,var asOf,var productFile])
            {
                var batch=CatalogImport.Stage(file,Parse<ProductEvidence>(Read(evidence)),
                    DateOnly.ParseExact(asOf,"yyyy-MM-dd",CultureInfo.InvariantCulture));
                WriteNew(productFile,JsonSerializer.Serialize(batch,Json));
                Console.WriteLine($"{batch.Products.Length} admitted for review · {batch.Rejected.Length} quarantined");
                return batch.Rejected.Length==0?0:2;
            }
            if (args is ["transfer",var domains,var exchangeFile])
            {
                var boundary=Parse<TransferCase>(Read(domains));
                var outcome=Transfer.Solve(boundary);
                WriteNew(exchangeFile,JsonSerializer.Serialize(new{boundary,outcome},Json));
                Console.WriteLine($"{outcome.Status} · {outcome.TransferW:F2} W · {outcome.RequiredConductanceWK:F2} W/K");
                return outcome.Status==Status.INFEASIBLE?2:0;
            }
            if (args is ["manifold",var zones,var manifoldFile])
            {
                WriteNew(manifoldFile,JsonSerializer.Serialize(Headers.Compile(Parse<Manifold>(Read(zones))),Json));
                return 0;
            }
            if (args is ["scope",var casePath,var scopePath,var workPath])
            {
                var system=Parse<Network>(Read(casePath));
                var tasks=AssemblyPlanning.Derive(system,Parse<SiteScope>(Read(scopePath)));
                _=Planning.Schedule(tasks,NetworkSolver.Solve(system));
                WriteNew(workPath,JsonSerializer.Serialize(tasks,Json));
                return 0;
            }
            if (args is ["slab",var assembly,var results])
            {
                var inputCase=Parse<SlabInput>(Read(assembly));
                var study=Slab.Evaluate(inputCase);
                WriteNew(results,JsonSerializer.Serialize(new{inputCase,study},Json));
                Console.WriteLine($"{study.Status} · {study.Fine.UpW:F2} W up · {study.Fine.DownW:F2} W down · {study.Fine.PeakK:F2} K peak");
                return study.Status==Status.INFEASIBLE?2:0;
            }
            if (args is ["length",var projectFile,var drawingFile,var number,var pipeId,var resultFolder])
            {
                var original = Parse<Project>(Read(projectFile));
                var revised = AdoptLength(original, Exchange.Drawing.Open(drawingFile), int.Parse(number, CultureInfo.InvariantCulture), pipeId);
                var checkedRun = Calculate(revised);
                Export(checkedRun, resultFolder, false);
                Console.WriteLine($"{checkedRun.Status} · {pipeId} · {checkedRun.DesignSha256}");
                return checkedRun.Status is Status.FEASIBLE or Status.REVIEW_REQUIRED ? 0 : 2;
            }
            if (args is ["route",var planFile,var spec,var destination])
            {
                var job = Exchange.Routing.Find(Exchange.Drawing.Open(planFile),Parse<Exchange.RouteSpec>(Read(spec)));
                ExportDrawing(job.Drawing,destination);
                Console.WriteLine($"{job.Status} · {job.Route.LengthM:F3} m · {job.Bends} bends · {job.MinDistanceM:F3} m minimum separation");
                return 0;
            }
            if (args.Length is 3 or 4 && args[0] == "cad")
            {
                var drawing = Exchange.Drawing.Open(args[1],args.Length == 4 ? double.Parse(args[3],CultureInfo.InvariantCulture) : null);
                ExportDrawing(drawing,args[2]);
                Console.WriteLine($"{drawing.Lines.Length} curves, {drawing.Assets.Length} products.");
                foreach (var warning in drawing.Warnings) Console.Error.WriteLine(warning);
                return 0;
            }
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
                else if (key is "--design" or "--floor" or "--work" or "--readings" or "--scenario" or "--accept-mm" or "--lang" && i + 1 < args.Length)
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
            if (ProjectFormat.IsBuildingFile(args[0]))
            {
                using var document = ProjectFormat.ReadObject(input);
                if (ProjectFormat.ContainsBuilding(document.RootElement))
                {
                    if (options.Count != 0) throw new ArgumentException("Reopen a building project without analysis options.");
                    var loads=BuildingCalculation.Calculate(Parse<FloorBuilding>(input));
                    PrintEnvelopeWarnings(loads);
                    BuildingExport.Write(BuildingCalculation.Design(loads,null),output,loads.Input);
                    return 0;
                }
            }
            if (ProjectFormat.IsHydraulicProject(args[0]))
            {
                if (options.Keys.Any(key=>key is not ("--lang" or "--readings"))) throw new ArgumentException("Reopen a project with --lang and --readings only.");
                var replay = Calculate(Parse<Project>(input),Load<Measurements>("--readings"));
                Export(replay,output,language=="de");
                Console.WriteLine($"{replay.Status} · {replay.DesignSha256}");
                return replay.Status is Status.FEASIBLE or Status.REVIEW_REQUIRED ? 0 : 2;
            }
            var network = Parse<Network>(input);
            var catalog = Load<DesignInput>("--design");
            var panel = Load<FloorInput>("--floor");
            var plan = Load<WorkPlan>("--work");
            var readings = Load<Measurements>("--readings");
            double? selected = options.TryGetValue("--accept-mm",out string? mm) ? double.Parse(mm,CultureInfo.InvariantCulture)/1000 : null;
            var run = Calculate(new(network,balance,catalog,panel,plan,Load<Scenario>("--scenario"),selected),readings,
                Convert.ToHexString(SHA256.HashData(input)));
            var hydraulic = run.Hydraulic;
            Export(run,output,language == "de");
            Console.WriteLine($"{run.Status}  {network.Name}  |  {hydraulic.Result.CycleCount} cycles  |  {hydraulic.Result.MaxLoopResidualPa:G4} Pa");
            if (balance)
                Console.WriteLine($"Flow deviation {hydraulic.Baseline?.MaxRelativeError:P4} → {hydraulic.Result.MaxRelativeError:P4} ({hydraulic.Candidates} combinations)");
            Console.WriteLine(Path.Combine(output, "report.html"));
            return run.Status is Status.FEASIBLE or Status.REVIEW_REQUIRED ? 0 : 2;
        }
        catch (EngineeringException e) { return Error(e.Issue); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException or NotSupportedException or FormatException or OverflowException or System.Xml.XmlException or Microsoft.VisualBasic.FileIO.MalformedLineException)
        {
            return Error(new(Status.INVALID_INPUT, "cli.input", e.Message));
        }
    }

    private static void PrintEnvelopeWarnings(BuildingHeatLoadResult loads)
    {
        if(loads.RoomsWithOpenAllowances>0)
            Console.Error.WriteLine($"Missing thermal bridge or heating-up data in {loads.RoomsWithOpenAllowances} rooms. Unspecified allowances excluded from internal estimates.");
        foreach (var room in loads.Storeys.SelectMany(l=>l.Study.Rooms).Where(r=>r.EnvelopeWarning!=null))
            Console.Error.WriteLine($"Incomplete envelope · {room.EnvelopeWarning}");
    }

    private static int Error(Diagnostic issue)
    {
        Console.Error.WriteLine(JsonSerializer.Serialize(issue, Json));
        return 1;
    }
}
