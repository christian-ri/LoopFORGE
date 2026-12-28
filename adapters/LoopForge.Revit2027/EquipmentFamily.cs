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
        public XYZ Face(SymbolPort port)=>Origin+LocalFace(port);
        public SymbolPort Outlet(string key,bool supply)=>Symbol.Kind==EquipmentKind.ControlValve
            ?Symbol.Ports[1]:Symbol.Ports.Single(p=>p.Key==key&&p.Supply==supply);
    }
    internal static XYZ LocalFace(SymbolPort port)=>new(Feet(port.FaceX),Feet(port.Y),Feet(port.FaceZ));
    internal static XYZ Normal(SymbolPort port)=>new(port.Nx,0,port.Nz);
    internal static double Feet(double metres)=>UnitUtils.ConvertToInternalUnits(metres,UnitTypeId.Meters);
    internal static double Metres(double feet)=>UnitUtils.ConvertFromInternalUnits(feet,UnitTypeId.Meters);
    internal static XYZ Plan(Point p,double z)=>new(Feet(p.X),-Feet(p.Y),z);
    internal static readonly string[] Fields=["ID","Raum","Modell","Leistung_W","Laenge_m","Volumenstrom_l_h","Druckverlust_Pa",
        "Einstellung","Vorlauf_C","Ruecklauf_C","Revision","Status"];

    internal static Equipment FloorUnit(Branch branch,double elevation,double bore,double leadDepth)
    {
        var coil=branch.Circuit!.Coil;
        var segments=coil.Segments;
        return new(branch.Id,Plan(segments[0].Start,elevation),GenericEquipment.Circuit(branch.Id,segments,bore,branch.Circuit.SurfaceCalculation!.Case.Input.Characteristic.PipeOutsideM,coil.SpacingM,leadDepth),branch);
    }

    static CurveLoop Centreline(Equipment item)
    {
        var path=new CurveLoop();
        foreach(var segment in item.Symbol.Loop!)
        {
            XYZ Local(Point point)=>Plan(point,0);
            var a=Local(segment.Start);var b=Local(segment.End);
            if(segment.RadiusM==0)path.Append(Line.CreateBound(a,b));
            else path.Append(Arc.Create(a,b,Local(segment.At(.5))));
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
            var radius=Feet(item.Symbol.OutsideM!.Value)/2;
            var profile=CurveLoop.Create([Arc.Create(plane,radius,0,Math.PI),Arc.Create(plane,radius,Math.PI,2*Math.PI)]);
            var solid=GeometryCreationUtilities.CreateSweptGeometry(path,0,first.GetEndParameter(0),[profile]);
            FreeFormElement.Create(family,solid);
            return;
        }
        var paints=new Dictionary<string,ElementId>();
        foreach(var part in item.Symbol.Parts)
        {
            var centre=new XYZ(Feet(part.X),Feet(part.Y),Feet(part.Z));
            double length=part.HeightM;
            double radius=Feet(part.WidthM)/2,d=Feet(part.DepthM)/2;
            var axis=XYZ.BasisZ;
            if(part.Axis==PartAxis.X)
            {
                axis=XYZ.BasisX;length=part.WidthM;radius=d;
                centre+=new XYZ(-Feet(length)/2,0,Feet(part.HeightM)/2);
            }
            else if(part.Axis==PartAxis.Y)
            {
                axis=XYZ.BasisY;length=part.DepthM;
                centre+=new XYZ(0,-Feet(length)/2,Feet(part.HeightM)/2);
            }
            var plane=Plane.CreateByNormalAndOrigin(axis,centre);
            var loop=new CurveArray();
            double w=radius;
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
            var solid=family.FamilyCreate.NewExtrusion(true,shape,SketchPlane.Create(family,plane),Feet(length));
            if(!paints.TryGetValue(part.Paint,out var paint))
            {
                paint=Material.Create(family,"LF-G2-"+part.Paint);
                var rgb=Convert.FromHexString(part.Paint);
                ((Material)family.GetElement(paint)).Color=new Color(rgb[0],rgb[1],rgb[2]);
                paints.Add(part.Paint,paint);
            }
            var field=solid.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
            if(field is {IsReadOnly:false})field.Set(paint);
        }
    }

    static void Port(Document family,SymbolPort port)
    {
        var point=new XYZ(Feet(port.X),Feet(port.Y),Feet(port.Z));
        var plane=Plane.CreateByNormalAndOrigin(Normal(port),point);
        var loop=new CurveArray();
        double radius=Feet(port.BoreM)/2;
        loop.Append(Arc.Create(plane,radius,0,Math.PI));loop.Append(Arc.Create(plane,radius,Math.PI,2*Math.PI));
        var profile=new CurveArrArray();profile.Append(loop);
        var pad=family.FamilyCreate.NewExtrusion(true,profile,SketchPlane.Create(family,plane),Feet(EquipmentSymbol.PadM));
        family.Regenerate();
        var face=pad.get_Geometry(new Options{ComputeReferences=true}).OfType<Solid>()
            .SelectMany(s=>s.Faces.Cast<Face>()).OfType<PlanarFace>().Single(f=>f.FaceNormal.DotProduct(Normal(port))>.999);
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
            // Typed design snapshots. Rebuild geometry in LoopFORGE, never drive it from a text override.
            var manager=family.FamilyManager;
            foreach(var (name,metres) in item.Symbol.DimensionsM)
            {
                var field=manager.AddParameter("LF_G2_"+name,GroupTypeId.Data,SpecTypeId.Length,false);
                manager.Set(field,Feet(metres));
            }
            foreach(var (name,value) in item.Symbol.Options)
            {
                var field=manager.AddParameter("LF_G2_"+name,GroupTypeId.Data,SpecTypeId.String.Text,false);
                manager.Set(field,value);
            }
            Body(family,item);
            foreach(var port in item.Symbol.Ports)Port(family,port);
            if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidDataException("Familienerstellung abgebrochen.");
            family.SaveAs(path);return path;
        }
        finally {family.Close(false);}
    }
}
