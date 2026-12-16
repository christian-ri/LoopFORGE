using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using LoopForge.Core;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

[Transaction(TransactionMode.ReadOnly)]
public sealed class BuildingCommand : IExternalCommand
{
    private static double Metres(double value) => UnitUtils.ConvertFromInternalUnits(value, UnitTypeId.Meters);
    private static LoopForge.Core.Point PlanPoint(XYZ p) => new(Metres(p.X),-Metres(p.Y));

    internal static FloorBuilding Capture(UIDocument ui)
    {
        var picked=ui.Selection.GetElementIds().Select(id=>ui.Document.GetElement(id)).OfType<SpatialElement>()
            .Where(e=>e is Autodesk.Revit.DB.Architecture.Room or Autodesk.Revit.DB.Mechanical.Space).ToArray();
        if(picked.Length==0)
        {
            throw new InvalidDataException("Räume oder MEP-Räume eines Geschosses auswählen.");
        }
        if(picked.Select(e=>e.LevelId).Distinct().Count()!=1 || picked.Length>30)
            throw new InvalidDataException("Select at most 30 rooms of one level.");
        using var options=new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish };
        var rooms=new List<FloorRoom>();
        foreach(var room in picked.OrderBy(r=>r.UniqueId,StringComparer.Ordinal))
        {
            var perimeter=room.GetBoundarySegments(options);
            if(perimeter==null || perimeter.Count==0)throw new InvalidDataException("Room has no enclosure: "+room.Name);
            var loops=perimeter.Select(loop=>loop.Select(edge=>
            {
                if(edge.GetCurve() is not Line line)throw new InvalidDataException("Curved wall in "+room.Name);
                return PlanPoint(line.GetEndPoint(0));
            }).ToArray()).ToArray();
            var boxes=RoomGeometry.OrthogonalPanels(loops);
            var clear=boxes.Where(b=>b.Width>.5 && b.Height>.5).ToArray();
            var height=room is Autodesk.Revit.DB.Architecture.Room r ? r.UnboundedHeight :
                ((Autodesk.Revit.DB.Mechanical.Space)room).UnboundedHeight;
            var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(room.UniqueId)))[..16];
            rooms.Add(new FloorRoom("R-"+hash,room.Name,boxes,clear,[],20,Metres(height),.5,
                "Unknown finish · review",.05,29,boxes.OrderByDescending(b=>b.Area).First().Center)
                { ModelElement=room.UniqueId,ModelRevision=room.VersionGuid.ToString() });
        }
        var input=BuildingFloor.Empty(ui.Document.Title) with {
            Origin="Revit room boundaries and heights. Review all thermal inputs, exposed walls, windows and heating areas in LoopFORGE.",
            Rooms=[..rooms],Manifold=rooms[0].Access,SourceDocument=ui.Document.ProjectInformation.UniqueId };
        BuildingFloor.Calculate(input,false);
        return input;
    }

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var ui=commandData.Application.ActiveUIDocument;
        if(ui==null || ui.Document.IsFamilyDocument)return Result.Cancelled;
        try
        {
            var input=Capture(ui);
            var save=new SaveFileDialog { Filter="LoopFORGE building|*.lpfg",FileName="rooms.lpfg",
                DefaultExt=".lpfg",AddExtension=true };
            if(save.ShowDialog()!=true)return Result.Cancelled;
            using var output=File.Open(save.FileName,FileMode.CreateNew,FileAccess.Write);
            JsonSerializer.Serialize(output,input,new JsonSerializerOptions {
                PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true,DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull });
            TaskDialog.Show("LoopFORGE",$"{input.Rooms.Length} room boundaries exported. Add and review thermal inputs in the standalone app.");
            return Result.Succeeded;
        }
        catch(Exception ex)
        {
            message=ex.Message;
            return Result.Failed;
        }
    }
}
