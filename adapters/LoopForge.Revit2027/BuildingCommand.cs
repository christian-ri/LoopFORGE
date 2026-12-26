using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using LoopForge.Application;
using LoopForge.Core;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

[Transaction(TransactionMode.ReadOnly)]
public sealed class BuildingCommand : IExternalCommand
{
    private static double Metres(double value) => UnitUtils.ConvertFromInternalUnits(value, UnitTypeId.Meters);
    internal static LoopForge.Core.Point PlanPoint(XYZ p) => new(Math.Round(Metres(p.X),3),Math.Round(-Metres(p.Y),3));

    static ModelPart? Part(Element? element)
    {
        if(element==null || element is RevitLinkInstance)return null;
        var type=element.Document.GetElement(element.GetTypeId());
        return new(element.UniqueId,element.VersionGuid.ToString(),element is Wall?"Wall":element.Category?.Name??"Unknown",
            type?.UniqueId??element.UniqueId,type?.VersionGuid.ToString()??"",type?.Name??element.Name);
    }

    internal static FloorBuilding Capture(UIDocument ui)
    {
        var picked=ui.Selection.GetElementIds().Select(id=>ui.Document.GetElement(id)).OfType<SpatialElement>()
            .Where(e=>e is Autodesk.Revit.DB.Architecture.Room or Autodesk.Revit.DB.Mechanical.Space).ToArray();
        if(picked.Length==0)
        {
            var view=ui.Document.ActiveView;
            if(view.GenLevel is not {} level || !FilteredElementCollector.IsViewValidForElementIteration(ui.Document,view.Id))
                throw new InvalidDataException("Geschossgrundriss öffnen oder Räume bzw. MEP-Räume auswählen.");
            picked=new FilteredElementCollector(ui.Document,view.Id).WhereElementIsNotElementType()
                .OfType<SpatialElement>().Where(e=>e.LevelId==level.Id &&
                    e is Autodesk.Revit.DB.Architecture.Room {Area:>0} or Autodesk.Revit.DB.Mechanical.Space {Area:>0}).ToArray();
            if(picked.Length==0)throw new InvalidDataException("Keine sichtbaren, umschlossenen Räume im Grundriss gefunden.");
        }
        if(picked.Select(e=>e.GetType()).Distinct().Count()>1)
            throw new InvalidDataException("Räume und MEP-Räume vorhanden. Eine Raumart auswählen.");
        if(picked.Select(e=>e.LevelId).Distinct().Count()!=1 || picked.Length>30)
            throw new InvalidDataException("Höchstens 30 Räume eines Geschosses auswählen.");
        using var options=new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Center };
        using var finish=new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish };
        using var calculator=new SpatialElementGeometryCalculator(ui.Document,finish);
        var edges=new List<ModelEdge>();
        var faces=new List<ModelFace>();
        var inserts=new Dictionary<string,ModelPart>();
        var seen=new HashSet<string>();
        var rooms=new List<FloorRoom>();
        foreach(var room in picked.OrderBy(r=>r.UniqueId,StringComparer.Ordinal))
        {
            string id="R-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(room.UniqueId)))[..16];
            var perimeter=room.GetBoundarySegments(options);
            if(perimeter==null || perimeter.Count==0)throw new InvalidDataException("Raum ist nicht umschlossen · "+room.Name);
            var loops=perimeter.Select(loop=>loop.Select(edge=>
            {
                if(edge.GetCurve() is not Line line)throw new InvalidDataException("Gekrümmte Wand in "+room.Name);
                var start=PlanPoint(line.GetEndPoint(0));
                var end=PlanPoint(line.GetEndPoint(1));
                var host=ui.Document.GetElement(edge.ElementId);
                var wall=host as Wall;
                edges.Add(new(id,start,end,Part(host),wall?.WallType.Function==WallFunction.Exterior,
                    wall==null?null:Metres(wall.Width)));
                if(wall!=null && seen.Add(wall.UniqueId))
                    foreach(var insert in wall.FindInserts(true,false,false,true))
                        if(Part(ui.Document.GetElement(insert)) is {} part)inserts[part.Id]=part with { ParentWallId=wall.UniqueId };
                return start;
            }).ToArray()).ToArray();
            var boxes=RoomGeometry.OrthogonalPanels(loops);
            var inner=room.GetBoundarySegments(finish);
            if(inner==null || inner.Count==0)throw new InvalidDataException("Lichte Raumkontur fehlt · "+room.Name);
            var finishLoops=inner.Select(loop=>loop.Select(edge=>
            {
                if(edge.GetCurve() is not Line line)throw new InvalidDataException("Gekrümmte Raumkante · "+room.Name);
                return PlanPoint(line.GetEndPoint(0));
            }).ToArray()).ToArray();
            var clear=RoomGeometry.OrthogonalPanels(finishLoops);
            using var geometry=calculator.CalculateSpatialElementGeometry(room);
            foreach(Face face in geometry.GetGeometry().Faces)
            {
                var parts=geometry.GetBoundaryFaceInfo(face);
                if(parts==null || parts.Count==0)
                {
                    var normal=face is PlanarFace plane?plane.FaceNormal.Z:0;
                    string side=normal>.999?"Top":normal<-.999?"Bottom":"Side";
                    faces.Add(new(id,side,Math.Round(UnitUtils.ConvertFromInternalUnits(face.Area,UnitTypeId.SquareMeters),6),null));
                    continue;
                }
                foreach(var subface in parts)
                {
                    var boundary=subface.SpatialBoundaryElement;
                    var host=boundary==null?null:Part(ui.Document.GetElement(boundary.HostElementId));
                    double area=UnitUtils.ConvertFromInternalUnits(subface.GetSubface().Area,UnitTypeId.SquareMeters);
                    faces.Add(new(id,subface.SubfaceType.ToString(),Math.Round(area,6),host));
                }
            }
            var height=room is Autodesk.Revit.DB.Architecture.Room r ? r.UnboundedHeight :
                ((Autodesk.Revit.DB.Mechanical.Space)room).UnboundedHeight;
            rooms.Add(new FloorRoom(id,room.Name,boxes,clear,[],20,Metres(height),.5,
                "Unknown finish · review",.05,29,boxes.OrderByDescending(b=>b.Area).First().Center)
                { ModelElement=room.UniqueId,ModelRevision=room.VersionGuid.ToString() });
        }
        var input=BuildingFloor.Empty(ui.Document.Title) with {
            Origin="Revit room boundaries and heights. Review all thermal inputs, exposed walls, windows and heating areas in LoopFORGE.",
            Rooms=[..rooms],Manifold=rooms[0].Access,SourceDocument=ui.Document.ProjectInformation.UniqueId };
        var source=new ModelEnvelope(ui.Document.GetElement(picked[0].LevelId).UniqueId,
            edges.OrderBy(e=>e.RoomId,StringComparer.Ordinal).ThenBy(e=>e.Start.X).ThenBy(e=>e.Start.Y).ToArray(),
            faces.OrderBy(f=>f.RoomId,StringComparer.Ordinal).ThenBy(f=>f.Side,StringComparer.Ordinal)
                .ThenBy(f=>f.Host?.Id,StringComparer.Ordinal).ThenBy(f=>f.AreaM2).ToArray(),
            inserts.Values.OrderBy(i=>i.Id,StringComparer.Ordinal).ToArray());
        var storey=(Level)ui.Document.GetElement(picked[0].LevelId);
        var plan=ModelEnvelopeAnalysis.Attach(input,source with {Constructions=ConstructionReader.Read(ui.Document,source)});
        var bound=ModelSync.Bind(plan,storey.VersionGuid.ToString(),Metres(storey.ProjectElevation));
        ModelWatch.Track(ui.Document,bound);
        return bound;
    }

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var ui=commandData.Application.ActiveUIDocument;
        if(ui==null || ui.Document.IsFamilyDocument)return Result.Cancelled;
        try
        {
            var input=Capture(ui);
            var save=new SaveFileDialog { Filter="LoopFORGE-Gebäude|*.lpfg",FileName="rooms.lpfg",
                DefaultExt=".lpfg",AddExtension=true };
            if(save.ShowDialog()!=true)return Result.Cancelled;
            Engine.WriteNew(save.FileName,JsonSerializer.Serialize(input,Engine.Json));
            var analysis=ModelEnvelopeAnalysis.Analyze(input);
            TaskDialog.Show("LoopFORGE",$"{input.Rooms.Length} Räume · {input.Plan!.Walls.Length} Wandabschnitte · "+
                $"{analysis.Values.Sum(r=>r.UnresolvedSegments)} offene Raumkanten. Aufbauten, Öffnungen und horizontale Randbedingungen prüfen.");
            return Result.Succeeded;
        }
        catch(Exception ex)
        {
            message=ex.Message;
            return Result.Failed;
        }
    }
}
