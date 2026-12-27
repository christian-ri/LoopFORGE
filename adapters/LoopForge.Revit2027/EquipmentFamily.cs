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
    internal record Equipment(string Key,XYZ Origin,EquipmentSymbol Symbol,Branch? Branch=null)
    {
        public XYZ Face(SymbolPort port)=>Origin+new XYZ(Feet(port.X),Feet(port.Y),
            Feet(port.Z+(port.Down?-1:1)*EquipmentSymbol.PadM));
        public SymbolPort Up(string key,bool supply)=>Symbol.Ports.Single(p=>p.Key==key&&p.Supply==supply&&!p.Down);
    }
    internal static double Feet(double metres)=>UnitUtils.ConvertToInternalUnits(metres,UnitTypeId.Meters);
    internal static double Metres(double feet)=>UnitUtils.ConvertFromInternalUnits(feet,UnitTypeId.Meters);
    internal static XYZ Plan(Point p,double z)=>new(Feet(p.X),-Feet(p.Y),z);
    internal static readonly string[] Fields=["ID","Raum","Modell","Leistung_W","Laenge_m","Volumenstrom_l_h","Druckverlust_Pa",
        "Einstellung","Vorlauf_C","Ruecklauf_C","Revision","Status"];

    internal static Equipment FloorUnit(Branch branch,double elevation,double bore)
    {
        var segments=branch.Circuit!.Coil.Segments;
        return new(branch.Id,Plan(segments[0].Start,elevation),GenericEquipment.Circuit(branch.Id,segments,bore),branch);
    }

    static CurveLoop Centreline(Equipment item)
    {
        var path=new CurveLoop();
        foreach(var segment in item.Symbol.Loop!)
        {
            XYZ Local(Point point)=>Plan(point,0);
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
        foreach(var part in item.Symbol.Parts)
        {
            var centre=new XYZ(Feet(part.X),Feet(part.Y),Feet(part.Z));
            var plane=Plane.CreateByNormalAndOrigin(XYZ.BasisZ,centre);
            var loop=new CurveArray();
            double w=Feet(part.WidthM)/2,d=Feet(part.DepthM)/2;
            if(part.Round)
            {
                loop.Append(Arc.Create(plane,w,0,Math.PI));
                loop.Append(Arc.Create(plane,w,Math.PI,2*Math.PI));
            }
            else
            {
                var corners=new XYZ[]{new(-w,-d,0),new(w,-d,0),new(w,d,0),new(-w,d,0)};
                for(int i=0;i<4;i++)loop.Append(Line.CreateBound(centre+corners[i],centre+corners[(i+1)%4]));
            }
            var shape=new CurveArrArray();shape.Append(loop);
            family.FamilyCreate.NewExtrusion(true,shape,SketchPlane.Create(family,plane),Feet(part.HeightM));
        }
    }

    static void Port(Document family,SymbolPort port)
    {
        var point=new XYZ(Feet(port.X),Feet(port.Y),Feet(port.Z));
        var plane=Plane.CreateByNormalAndOrigin(port.Down?-XYZ.BasisZ:XYZ.BasisZ,point);
        var loop=new CurveArray();
        double radius=Feet(port.BoreM)/2;
        loop.Append(Arc.Create(plane,radius,0,Math.PI));loop.Append(Arc.Create(plane,radius,Math.PI,2*Math.PI));
        var profile=new CurveArrArray();profile.Append(loop);
        var pad=family.FamilyCreate.NewExtrusion(true,profile,SketchPlane.Create(family,plane),Feet(EquipmentSymbol.PadM));
        family.Regenerate();
        var face=pad.get_Geometry(new Options{ComputeReferences=true}).OfType<Solid>()
            .SelectMany(s=>s.Faces.Cast<Face>()).OfType<PlanarFace>().Single(f=>f.FaceNormal.Z*(port.Down?-1:1)>.999);
        var connector=ConnectorElement.CreatePipeConnector(family,port.Supply?PipeSystemType.SupplyHydronic:PipeSystemType.ReturnHydronic,face.Reference);
        var size=connector.get_Parameter(BuiltInParameter.CONNECTOR_RADIUS);
        if(size is { IsReadOnly:false })size.Set(radius);
        family.Regenerate();
        if(Math.Abs(connector.Radius-radius)>1e-7)throw new InvalidDataException("Anschlussradius konnte nicht gesetzt werden.");
    }

    internal static string Generate(RApp app,Equipment item,string folder,string template)
    {
        var path=Path.Combine(folder,"LoopFORGE_"+item.Symbol.TypeId+"_"+Guid.NewGuid().ToString("N")[..8]+".rfa");
        var family=app.NewFamilyDocument(template)??throw new InvalidDataException("Familienvorlage konnte nicht geöffnet werden.");
        try
        {
            using var tx=new Transaction(family,"LoopFORGE · Bauteil erstellen");
            tx.Start();
            if(family.FamilyManager.CurrentType==null)family.FamilyManager.NewType(item.Symbol.TypeId);
            foreach(string name in Fields)
                family.FamilyManager.AddParameter("LF_"+name,GroupTypeId.Data,SpecTypeId.String.Text,true);
            Body(family,item);
            foreach(var port in item.Symbol.Ports)Port(family,port);
            if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidDataException("Familienerstellung abgebrochen.");
            family.SaveAs(path);return path;
        }
        finally {family.Close(false);}
    }
}
