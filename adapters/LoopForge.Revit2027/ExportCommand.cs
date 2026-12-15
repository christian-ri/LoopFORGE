using System.IO;
using System.Text.Json;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using LoopForge.Core;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

[Transaction(TransactionMode.ReadOnly)]
public sealed class ExportCommand : IExternalCommand
{
    private static double Metres(double value) => UnitUtils.ConvertFromInternalUnits(value, UnitTypeId.Meters);
    private static string Key(Connector c) => $"{c.Owner.UniqueId}:{c.Id}";
    private static bool Piping(Connector c) => c.Domain == Domain.DomainPiping &&
        c.ConnectorType is ConnectorType.End or ConnectorType.Curve or ConnectorType.Physical;

    private static IEnumerable<Port> Read(Element element)
    {
        var manager = element switch
        {
            MEPCurve curve => curve.ConnectorManager,
            FamilyInstance instance => instance.MEPModel?.ConnectorManager,
            FabricationPart part => part.ConnectorManager,
            _ => null
        };
        if (manager == null) yield break;
        foreach (Connector c in manager.Connectors)
        {
            if (!Piping(c)) continue;
            var point = c.Origin;
            string[] peers = c.IsConnected ? c.AllRefs.Cast<Connector>()
                .Where(r => Piping(r) && r.Owner.UniqueId != element.UniqueId && c.IsConnectedTo(r))
                .Select(Key).Distinct().Order(StringComparer.Ordinal).ToArray() : [];
            yield return new(Key(c), element.UniqueId, element.Category?.Name ?? "",
                Metres(point.X), Metres(point.Y), Metres(point.Z), peers);
        }
    }

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var ui = commandData.Application.ActiveUIDocument;
        if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
        try
        {
            var ids = ui.Selection.GetElementIds();
            if (ids.Count == 0)
            {
                TaskDialog.Show("LoopFORGE", "Select the piping elements to export first.");
                return Result.Cancelled;
            }
            var doc = ui.Document;
            var ports = ids.Select(id => doc.GetElement(id)).OfType<Element>().SelectMany(Read)
                .OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
            var snapshot = new Snapshot(1, doc.ProjectInformation.UniqueId, ports);
            var graph = Physical.Compile(snapshot);
            var save = new SaveFileDialog { Filter = "LoopFORGE snapshot|*.json", FileName = "ports.json" };
            if (save.ShowDialog() != true) return Result.Cancelled;
            using (var output = File.Open(save.FileName, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(output, snapshot, new JsonSerializerOptions { WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            TaskDialog.Show("LoopFORGE", $"{ports.Length} physical piping ports, {graph.Connections.Length} connections. " +
                "Review external references and missing characteristics in the CLI.");
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return Result.Failed;
        }
    }
}
