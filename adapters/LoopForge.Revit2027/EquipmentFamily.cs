using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using LoopForge.Core;
using System.IO;
using Branch=LoopForge.Core.DistributionBranch;
using Point = LoopForge.Core.Point;
using RApp = Autodesk.Revit.ApplicationServices.Application;

namespace LoopForge.Revit2027;

// One generated family per distinct assembly. Never modify a user's source family.
internal static class EquipmentFamily
{
    internal record Pair(string Key,XYZ Supply,XYZ Return,double BoreM);
    internal record Equipment(string Key,XYZ Origin,List<Pair> Ports,Branch? Branch=null);
    internal static double Feet(double metres)=>UnitUtils.ConvertToInternalUnits(metres,UnitTypeId.Meters);
    internal static double Metres(double feet)=>UnitUtils.ConvertFromInternalUnits(feet,UnitTypeId.Meters);
    internal static XYZ Plan(Point p,double z)=>new(Feet(p.X),-Feet(p.Y),z);
    internal static readonly string[] Fields=["ID","Raum","Modell","Leistung_W","Laenge_m","Volumenstrom_l_h","Druckverlust_Pa",
        "Einstellung","Vorlauf_C","Ruecklauf_C","Revision","Status"];

    // Schematic header and plant envelopes are display geometry only, not product dimensions.
    internal static Equipment Box(string key,XYZ origin,IEnumerable<(string Key,double BoreM)> ports,Branch? item=null)
    {
        var specs=ports.ToArray();
        double width=item?.Layout?.WidthM??Math.Max(.4,specs.Length*.16);
        double height=item?.Layout?.HeightM??.3;
        var pairs=new List<Pair>();
        for(int i=0;i<specs.Length;i++)
        {
            var spec=specs[i];
            double step=width/specs.Length;
            if(spec.BoreM<=0 || spec.BoreM>=step/2 || spec.BoreM>=(item?.Layout?.DepthM??.12))
                throw new InvalidDataException("Anschlussdurchmesser passt nicht zum Gehäuse · "+key);
            XYZ Port(double side)=>new(Feet(-width/2+step*(i+side)),0,Feet(height));
            pairs.Add(new(spec.Key,Port(.25),Port(.75),spec.BoreM));
        }
        return new(key,origin,pairs,item);
    }

    internal static Equipment FloorUnit(Branch branch,double elevation,double bore)
    {
        var segments=branch.Circuit!.Coil.Segments;
        var origin=Plan(segments[0].Start,elevation);
        return new(branch.Id,origin,[new(branch.Id,XYZ.Zero,Plan(segments[^1].End,elevation)-origin,bore)],branch);
    }

    static CurveLoop Centreline(Equipment item)
    {
        var path=new CurveLoop();
        foreach(var segment in item.Branch!.Circuit!.Coil.Segments)
        {
            XYZ Local(Point point)=>Plan(point,item.Origin.Z)-item.Origin;
            var a=Local(segment.Start);var b=Local(segment.End);
            if(segment.RadiusM==0)path.Append(Line.CreateBound(a,b));
            else
            {
                // GEO-004/006: mirror plan Y into Revit. Each panel bend is a semicircle.
                var offset=XYZ.BasisZ.CrossProduct(b-a).Normalize()*Feet(segment.RadiusM)*(segment.Clockwise?1:-1);
                path.Append(Arc.Create(a,b,(a+b)*.5+offset));
            }
        }
        return path;
    }

    static void Body(Document family,Equipment item)
    {
        if(item.Branch?.Circuit is {} run)
        {
            var path=Centreline(item);
            var first=path.First();
            if(Math.Abs(Metres(path.GetExactLength())-run.Coil.LengthM)>1e-6)
                throw new InvalidDataException("Abweichende Bogenlänge · "+item.Key);
            var tangent=first.ComputeDerivatives(0,true).BasisX.Normalize();
            var plane=Plane.CreateByNormalAndOrigin(tangent,first.GetEndPoint(0));
            var radius=Feet(BuildingFloor.PanelOuterDiameterM)/2;
            var profile=CurveLoop.Create([Arc.Create(plane,radius,0,Math.PI),Arc.Create(plane,radius,Math.PI,2*Math.PI)]);
            var solid=GeometryCreationUtilities.CreateSweptGeometry(path,0,first.GetEndParameter(0),[profile]);
            FreeFormElement.Create(family,solid);
            return;
        }
        var layout=item.Branch?.Layout;
        var w=Feet(layout?.WidthM??Math.Max(.4,item.Ports.Count*.16))/2;
        var d=Feet(layout?.DepthM??.12)/2;
        var corners=new XYZ[]{new(-w,-d,0),new(w,-d,0),new(w,d,0),new(-w,d,0)};
        var loop=new CurveArray();
        for(int i=0;i<4;i++)loop.Append(Line.CreateBound(corners[i],corners[(i+1)%4]));
        var shape=new CurveArrArray();shape.Append(loop);
        family.FamilyCreate.NewExtrusion(true,shape,SketchPlane.Create(family,Plane.CreateByNormalAndOrigin(XYZ.BasisZ,XYZ.Zero)),Feet(layout?.HeightM??.3));
    }

    // Small connection pads locate independent supply and return faces on the generic symbol.
    internal static readonly double Pad=Feet(.01);
    static void Port(Document family,XYZ point,double bore,bool supply)
    {
        var plane=Plane.CreateByNormalAndOrigin(XYZ.BasisZ,point);
        var loop=new CurveArray();
        double radius=Feet(bore)/2;
        loop.Append(Arc.Create(plane,radius,0,Math.PI));loop.Append(Arc.Create(plane,radius,Math.PI,2*Math.PI));
        var profile=new CurveArrArray();profile.Append(loop);
        var pad=family.FamilyCreate.NewExtrusion(true,profile,SketchPlane.Create(family,plane),Pad);
        family.Regenerate();
        var face=pad.get_Geometry(new Options{ComputeReferences=true}).OfType<Solid>()
            .SelectMany(s=>s.Faces.Cast<Face>()).OfType<PlanarFace>().Single(f=>f.FaceNormal.Z>.999);
        var connector=ConnectorElement.CreatePipeConnector(family,supply?PipeSystemType.SupplyHydronic:PipeSystemType.ReturnHydronic,face.Reference);
        var size=connector.get_Parameter(BuiltInParameter.CONNECTOR_RADIUS);
        if(size is { IsReadOnly:false })size.Set(radius);
        family.Regenerate();
        if(Math.Abs(connector.Radius-radius)>1e-7)throw new InvalidDataException("Anschlussradius konnte nicht gesetzt werden.");
    }

    internal static string Generate(RApp app,Equipment item,string folder,string template)
    {
        var path=Path.Combine(folder,"LoopFORGE_"+item.Key+"_"+Guid.NewGuid().ToString("N")[..8]+".rfa");
        var family=app.NewFamilyDocument(template)??throw new InvalidDataException("Familienvorlage konnte nicht geöffnet werden.");
        try
        {
            using var tx=new Transaction(family,"LoopFORGE · Bauteil erstellen");
            tx.Start();
            if(family.FamilyManager.CurrentType==null)family.FamilyManager.NewType("LoopFORGE");
            foreach(string name in Fields)
                family.FamilyManager.AddParameter("LF_"+name,GroupTypeId.Data,SpecTypeId.String.Text,true);
            Body(family,item);
            foreach(var pair in item.Ports)
            {
                Port(family,pair.Supply,pair.BoreM,true);
                Port(family,pair.Return,pair.BoreM,false);
            }
            if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidDataException("Familienerstellung abgebrochen.");
            family.SaveAs(path);return path;
        }
        finally {family.Close(false);}
    }
}
