using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using LoopForge.Core;
using LoopForge.Exchange;

namespace LoopForge.Application;

public static partial class Engine
{
    private static string Digest<T>(T value) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(value,new JsonSerializerOptions(Json) { WriteIndented = false })));

    // Geometry never creates graph connections. Only the explicitly selected pipe changes.
    public static Project AdoptLength(Project project, Drawing drawing, int index, string pipe)
    {
        if (index < 1 || index > drawing.Lines.Length || !project.Network.Links.OfType<Pipe>().Any(p => p.Id == pipe))
            throw new InvalidDataException("Choose a curve and an existing pipe.");
        var line = drawing.Lines[index - 1];
        if (line.Points.Length is < 2 or > 10000 || (line.Points[0] - line.Points[^1]).Length < 1e-8)
            throw new InvalidDataException("Select an open centreline of up to 10000 points.");
        var geometry = new Centreline(drawing.Name,line.Layer,line.Id,index,
            [..line.Points.Select(v => new Position(v.X,v.Y,v.Z))]);
        var network = project.Network;
        var updated = network.Links.Select(l => l is Pipe p && p.Id == pipe
            ? p with { LengthM = line.LengthM, Geometry = geometry } : l).ToArray();
        var result = project with { Network = network with { Links = updated }, AcceptedDiameterM = null };
        if (JsonSerializer.SerializeToUtf8Bytes(result,Json).Length > 4194304)
            throw new InvalidDataException("Project would exceed 4 MiB. Simplify the centreline.");
        return result;
    }

    public static Run Calculate(Project project,Measurements? readings = null,string? originalSha256 = null)
    {
        // Freeze mutable arrays at the use-case boundary. Never update the caller's network.
        project = Parse<Project>(JsonSerializer.SerializeToUtf8Bytes(project,Json));
        var n = Review.Prepare(project.Network,project.Scenario);
        var catalog = project.Catalog;
        if (catalog!=null && project.Scenario is {} scenario && catalog.Products.Any(p=>p?.Evidence!=null))
            catalog=catalog with { EffectiveDate=scenario.Date };
        var grid = project.Scenario?.Properties;
        var design = catalog != null && project.Balance ? Design.Explore(n,catalog,grid) : null;
        if (project.AcceptedDiameterM is double diameter)
        {
            if (catalog == null || design == null || !design.Candidates.Any(c =>
                    c.DiameterM == diameter && c.Rejections.Length == 0))
                throw new EngineeringException(Status.INFEASIBLE,"design.accept","Select a feasible evaluated diameter.");
            n = Design.Resize(n,catalog,diameter);
        }
        var op = Coupling.Solve(n,project.Balance,catalog,grid);
        var review = Review.Inspect(op,project.Scenario,catalog);
        var hydraulic = op.Study;
        var floor = project.Panel == null ? null : Floor.Route(project.Panel);
        var work = project.Plan == null ? null : Planning.Schedule(project.Plan,hydraulic.Result);
        string version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        string digest = Digest(new { version, method = "coupled-2", project = project with { Layout = null, Evidence = null }, products = op.Coverage.Select(c => c.Product),
            settings = hydraulic.Result.Links.Where(f => f.Setting != null).Select(f => new { f.Id,f.Setting }) });
        var field = readings == null ? null : Commissioning.Compare(readings,digest,hydraulic);
        var blocks = new List<string>();
        var status = Status.FEASIBLE;
        void Require(Status state,string reason)
        {
            if (state == Status.FEASIBLE) return;
            if (state == Status.NOT_VERIFIED) state = Status.REVIEW_REQUIRED;
            if (state == Status.INFEASIBLE || status is Status.FEASIBLE or Status.REVIEW_REQUIRED) status = state;
            blocks.Add(reason);
        }
        Require(hydraulic.Status,$"Hydraulics · {hydraulic.Status}");
        if(project.StartingValues is {Length:>0} starts)
            Require(Status.REVIEW_REQUIRED,"Review components created with synthetic starting data · "+string.Join(", ",starts));
        if (hydraulic.Unresolved > 0) Require(Status.REVIEW_REQUIRED,$"{hydraulic.Unresolved} unresolved candidates.");
        foreach (var issue in hydraulic.Diagnostics.Where(x => !x.Code.StartsWith("baseline.",StringComparison.Ordinal)))
            blocks.Add($"{issue.Component} {issue.Message}");
        if (catalog!=null && catalog.Products.Any(p=>p.Verification is "user" or "unverified"))
            Require(Status.REVIEW_REQUIRED,"Review imported product evidence.");
        foreach (var pipe in n.Links.OfType<Pipe>().Where(p => p.Geometry != null))
            Require(Status.REVIEW_REQUIRED,$"{pipe.Id} · Check CAD length, fittings, elevations and connectivity.");
        Require(op.Heat.Status,$"Heat transport · {op.Heat.Status}");
        blocks.AddRange(op.Heat.Diagnostics.Select(d => $"{d.Component} {d.Message}"));
        foreach (var c in op.Coverage)
            Require(c.Status,c.UnmetW is double missed ? $"{c.Emitter} · {missed:F2} W unmet." : $"{c.Emitter} · Output unverified.");
        foreach (var v in review.Violations)
            Require(Status.INFEASIBLE,$"{v.Component} · {v.Quantity} {v.Actual:G5}, limit {v.Limit:G5}, difference {v.Difference:G5}. {v.Remedy}");
        if (design != null) Require(design.Status,$"Diameter study · {design.Status}");
        if (floor != null) Require(floor.Status,$"Independent panel · {floor.Status}");
        if (field != null) Require(field.Status,"Field readings require review.");
        if (work != null)
        {
            Require(Status.REVIEW_REQUIRED,"Site inspection and approval pending.");
            work = work with { Blocked = true, Reasons = [.. blocks] };
        }
        if (project.AcceptedDiameterM != null && status is not (Status.FEASIBLE or Status.REVIEW_REQUIRED))
            throw new EngineeringException(status,"design.blocked",string.Join(" ",blocks));
        return new(version,originalSha256 ?? Digest(project.Network),digest,project,op.Effective,hydraulic,
            hydraulic.Baseline is { } initial ? Thermal.Evaluate(op.Effective,initial) : null,op.Heat,
            catalog,design,project.Panel,floor,project.Plan,work,field,op.Coverage,review,op.Passes,status,[..blocks]);
    }

    public static void WriteNew(string path,string content)
    {
        using var writer = new StreamWriter(File.Open(path,FileMode.CreateNew,FileAccess.Write));
        writer.Write(content);
    }

    public static void ExportDrawing(Drawing drawing,string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".ifc": Ifc.Write(drawing,path); break;
            case ".dxf": Dxf.Write(drawing,path); break;
            case ".json": WriteNew(path,JsonSerializer.Serialize(drawing,Json)); break;
            default: throw new InvalidDataException("Choose .ifc, .dxf or .json.");
        }
    }

    public static void Export(Run run,string output,bool de)
    {
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Choose a new report directory.");
        string staging = output.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar) + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(staging);
        string PathFor(string name) => Path.Combine(staging,name);
        void Save(string name,string content) => WriteNew(PathFor(name),content);
        try
        {
            var n = run.Input;
            var study = run.Hydraulic;
            InputEvidence.Write(staging,InputEvidence.Inspect(run.Original));
            Save("results.json",JsonSerializer.Serialize(run,Json));
            Save("project."+ProjectFormat.Extension,JsonSerializer.Serialize(run.Original,Json));
            Save("network.svg",Graphics.Network(n,study.Result,de,run.Status));
            if (study.Candidates > 0 && study.Baseline != null)
                Save("initial.svg",Graphics.Network(n,study.Baseline,de,run.Status));
            Save("report.html",Report.Render(run,de));
            if (run.Floor?.Preview is { } circuit)
            {
                var drawing = Drawing.Panel(run.Panel!,circuit);
                Save("panel.svg",Graphics.Floor(run.Panel!,circuit));
                ExportDrawing(drawing,PathFor("panel.dxf"));
                ExportDrawing(drawing,PathFor("panel.ifc"));
            }
            var traces = n.Links.OfType<Pipe>().Where(p => p.Geometry != null)
                .Select(p => new Trace(p.Id,p.Geometry!.Layer,[..p.Geometry.Points.Select(v => new Vertex(v.X,v.Y,v.Z))])).ToArray();
            if (traces.Length > 0)
            {
                var layout = new Drawing(n.Name,traces,[],["Reviewed length references only. Verify common coordinates."]);
                ExportDrawing(layout,PathFor("pipes.ifc"));
                ExportDrawing(layout,PathFor("pipes.dxf"));
            }
            Save("network.graphml",Graph(n,study.Result));
            var csv = new StringBuilder("Revision,Status,Approval,ID,From,To,Flow_m3_s,Drop_Pa,Setting,Length_m,Bore_m\n");
            string Cell(string? s) => s != null && s.StartsWith('-') ? "'" + s : s ?? "";
            foreach (var f in study.Result.Links)
            {
                var e = n.Links.Single(l => l.Id == f.Id);
                var p = e as Pipe;
                csv.AppendLine(FormattableString.Invariant($"{run.DesignSha256},{run.Status},NOT_VERIFIED,{Cell(f.Id)},{Cell(e.From)},{Cell(e.To)},{f.FlowM3S:R},{f.DropPa:R},{Cell(f.Setting)},{p?.LengthM:R},{p?.DiameterM:R}"));
            }
            Workbook.Write(run,PathFor("schedule.xlsx"));
            Save("schedule.csv",csv.ToString());
            LocalFiles.PublishDirectory(staging,output);
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging,true); }
    }

    private static string Graph(Network n,Solution solved)
    {
        XNamespace g = "http://graphml.graphdrawing.org/xmlns";
        var root = new XElement(g+"graphml",new XElement(g+"key",new XAttribute("id","q"),new XAttribute("for","edge"),
            new XAttribute("attr.name","flowM3S"),new XAttribute("attr.type","double")));
        var graph = new XElement(g+"graph",new XAttribute("edgedefault","directed"));
        root.Add(graph);
        foreach (var node in n.Nodes) graph.Add(new XElement(g+"node",new XAttribute("id",node.Id)));
        foreach (var e in n.Links) graph.Add(new XElement(g+"edge",new XAttribute("id",e.Id),
            new XAttribute("source",e.From),new XAttribute("target",e.To),
            new XElement(g+"data",new XAttribute("key","q"),solved.Links.Single(x => x.Id == e.Id).FlowM3S)));
        return root.ToString();
    }
}
