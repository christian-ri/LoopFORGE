using System.Security.Cryptography;
using System.Text.Json;

namespace LoopForge.Core;

// Immutable capture, separate from the editable room contours and assumed construction inputs.
// Positions use the same local XY frame as the plan, with heights relative to the selected datum.
public record RoofEdge(Position Start,Position End);
public record IfcShell(double VolumeM3,double AreaM2,double UpperM2,Position[][] Faces,RoofEdge[] Eaves);
public record IfcElement(string GlobalId,string Kind,string Name,string? StoreyId,string? HostId,
    string[] SpaceIds,Point[] Footprint,double? BaseM,double? HeightM,string? ThermalDeclaration)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IfcShell? Shell {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? DeclaredUWM2K {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IfcLayerEvidence[]? Layers {get;init;}
}
public record IfcLayerEvidence(string? Material,double ThicknessM);
public record IfcLink(string GlobalId,string Level,string Target);
public record IfcSnapshot(string ProjectId,string Revision,string Schema,double MetresPerUnit,Point OffsetM,
    double DatumM,IfcElement[] Elements,IfcLink[] Links,string[] Warnings);

public static class IfcReview
{
    public const string Message="IFC-Import unter Standort & Klima prüfen. Raumgrenzen, Bauteile, Öffnungen und Annahmen bestätigen.";

    // Re-check the actual envelope on replay, including edits made outside Desktop.
    // Hydronic settings are deliberately excluded so RAD-07 can evaluate the same envelope.
    public static string Revision(FloorBuilding p)
    {
        var source=p.IfcSource??throw new InvalidDataException("IFC-Quelle fehlt.");
        var layout=p.Layout??BuildingLayout.Default();
        var levels=layout.Levels.Select(level=>{
            var b=layout.Project(p,level.Id);
            return new {level.Id,level.BaseM,level.HeightM,level.Kind,
                Rooms=b.Rooms.Select(r=>new {r.Id,r.Contour,r.Outline,r.HeightM,r.Exterior,r.Above,r.Below}),
                b.Partitions,Walls=b.Plan?.Walls,Types=b.Plan?.WallTypes,Openings=b.Plan?.Openings};
        });
        var capture=new {source,levels,Shape=layout.Roof,p.Wall,p.Ground,p.Roof,p.OpeningUw,p.PartitionU,p.InterstoreyU,p.ExposedFloorU};
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(capture)));
    }

    public static bool Current(FloorBuilding p)=>p.IfcSource==null ||
        p.IfcReviewRevision!=null && p.IfcReviewRevision==Revision(p);
}
