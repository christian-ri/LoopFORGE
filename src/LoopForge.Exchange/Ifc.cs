using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LoopForge.Core;
using Xbim.Ifc;
using Xbim.Ifc4.Interfaces;
using Xbim.IO;

namespace LoopForge.Exchange;

public static partial class Ifc
{
    private readonly record struct Frame(Vertex O, Vertex X, Vertex Y, Vertex Z)
    {
        public static Frame Identity => new(new(),new(1,0),new(0,1),new(0,0,1));
        public Vertex Apply(Vertex p) => O + X*p.X + Y*p.Y + Z*p.Z;
        private Vertex Vector(Vertex v) => X*v.X + Y*v.Y + Z*v.Z;
        public Frame Place(IIfcAxis2Placement? axis)
        {
            if (axis == null) return this;
            var z = axis is IIfcAxis2Placement3D a && a.Axis != null ? Dir(a.Axis) : new Vertex(0,0,1);
            var x = axis switch
            {
                IIfcAxis2Placement3D b when b.RefDirection != null => Dir(b.RefDirection),
                IIfcAxis2Placement2D b when b.RefDirection != null => Dir(b.RefDirection),
                _ => new Vertex(1,0)
            };
            var y = z.Cross(x).Unit();
            return new(Apply(Coordinate(((IIfcPlacement)axis).Location)),Vector(y.Cross(z)),Vector(y),Vector(z));
        }
        private static Vertex Dir(IIfcDirection d) => new Vertex(d.X,d.Y,d.DirectionRatios.Count > 2 ? d.Z : 0).Unit();
    }
    private static Vertex Coordinate(IIfcCartesianPoint p) => new(p.X,p.Y,p.Coordinates.Count > 2 ? p.Z : 0);
    private static Frame Placement(IIfcObjectPlacement? p, int depth = 0)
    {
        if (depth > 64) throw new InvalidDataException("Cyclic or deeply nested IFC placement.");
        if (p == null) return Frame.Identity;
        if (p is not IIfcLocalPlacement local) throw new NotSupportedException("Non-local placement");
        return Placement(local.PlacementRelTo,depth+1).Place(local.RelativePlacement);
    }

    public static Drawing Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var model = IfcStore.Open(stream,StorageType.Ifc,XbimModelType.MemoryModel);
        if (!model.Instances.OfType<IIfcProject>().Any(p => p.UnitsInContext?.Units.OfType<IIfcNamedUnit>()
                .Any(u => u.UnitType == IfcUnitEnum.LENGTHUNIT) == true))
            throw new InvalidDataException("IFC project length unit missing.");
        double unit = 1 / model.ModelFactors.OneMetre;
        if (!(unit > 0) || !double.IsFinite(unit)) throw new InvalidDataException("IFC scale is invalid.");
        var lines = new List<Trace>();
        var assets = new List<Asset>();
        var warnings = new HashSet<string>();
        var ports = new List<Port>();
        var owners = new Dictionary<int, IIfcObjectDefinition>();
        foreach (var r in model.Instances.OfType<IIfcRelConnectsPortToElement>()) owners[r.RelatingPort.EntityLabel] = r.RelatedElement;
        foreach (var r in model.Instances.OfType<IIfcRelNests>())
            foreach (var port in r.RelatedObjects.OfType<IIfcPort>()) owners[port.EntityLabel] = r.RelatingObject;
        var peers = model.Instances.OfType<IIfcRelConnectsPorts>()
            .SelectMany(r => new[] { (r.RelatingPort,r.RelatedPort),(r.RelatedPort,r.RelatingPort) })
            .ToLookup(pair => pair.Item1.EntityLabel,pair => pair.Item2.GlobalId.ToString());

        foreach (var obj in model.Instances.OfType<IIfcProduct>())
        {
            var id = obj.GlobalId.ToString();
            var kind = obj.GetType().Name;
            Frame frame;
            try { frame = Placement(obj.ObjectPlacement); }
            catch (NotSupportedException) { warnings.Add($"Skipped non-local placement of {kind}."); continue; }
            var origin = frame.O*unit;
            assets.Add(new(id,kind,obj.Name?.ToString() ?? "",obj.ObjectPlacement == null ? null : origin));
            if (obj is IIfcPort port)
            {
                if (obj.ObjectPlacement != null && owners.TryGetValue(port.EntityLabel,out var owner))
                    ports.Add(new(id,owner.GlobalId.ToString(),owner.GetType().Name,origin.X,origin.Y,origin.Z,[.. peers[port.EntityLabel].Distinct()]));
                else warnings.Add("Ports without locations or owners were omitted from the port graph.");
            }
            if (obj.Representation == null) continue;
            foreach (var representation in obj.Representation.Representations)
                foreach (var item in representation.Items) Visit(item,frame,0);

            void Add(IEnumerable<Vertex> points, Frame basis)
            {
                var world = points.Select(p => basis.Apply(p)*unit).ToArray();
                string layer=obj is IIfcAnnotation annotation ? annotation.ObjectType?.ToString()??kind : kind;
                if (world.Length > 1) lines.Add(new(id,layer,world));
            }
            void Visit(IIfcRepresentationItem item, Frame basis, int depth)
            {
                if (depth > 20 || lines.Count > 200000) throw new InvalidDataException("IFC representation exceeds preview limits.");
                switch (item)
                {
                    case IIfcPolyline poly:
                        Add(poly.Points.Select(Coordinate),basis);
                        break;
                    case IIfcIndexedPolyCurve indexed when indexed.Segments.Count == 0:
                        if (indexed.Points is IIfcCartesianPointList3D xyz)
                            Add(xyz.CoordList.Select(p => new Vertex(p[0],p[1],p[2])),basis);
                        else if (indexed.Points is IIfcCartesianPointList2D xy)
                            Add(xy.CoordList.Select(p => new Vertex(p[0],p[1])),basis);
                        break;
                    case IIfcGeometricSet set:
                        foreach (var child in set.Elements.OfType<IIfcRepresentationItem>()) Visit(child,basis,depth+1);
                        break;
                    case IIfcSweptDiskSolid disk when disk.StartParam == null && disk.EndParam == null:
                        Visit(disk.Directrix,basis,depth+1);
                        break;
                    case IIfcExtrudedAreaSolid solid:
                        var local = basis.Place(solid.Position);
                        if (solid.SweptArea is IIfcRectangleProfileDef rect)
                        {
                            double x = rect.XDim/2.0, y = rect.YDim/2.0;
                            Add([new(-x,-y),new(x,-y),new(x,y),new(-x,y),new(-x,-y)],local.Place(rect.Position));
                        }
                        else if (solid.SweptArea is IIfcArbitraryClosedProfileDef shape)
                        {
                            Visit(shape.OuterCurve,local,depth+1);
                            if (shape is IIfcArbitraryProfileDefWithVoids holes)
                                foreach (var h in holes.InnerCurves) Visit(h,local,depth+1);
                        }
                        else if (solid.SweptArea is IIfcCircleProfileDef circle)
                        {
                            var v = solid.ExtrudedDirection;
                            Add([new(),new Vertex(v.X,v.Y,v.Z).Unit()*(double)solid.Depth],local.Place(circle.Position));
                        }
                        else warnings.Add("Unsupported IFC swept profile.");
                        break;
                    default: warnings.Add($"Geometry omitted: {item.GetType().Name}."); break;
                }
            }
        }
        if (assets.Count == 0) throw new InvalidDataException("No IFC products found.");
        string name = model.Instances.OfType<IIfcProject>().First().GlobalId.ToString();
        return new(Path.GetFileNameWithoutExtension(path),[.. lines],[.. assets],[.. warnings],
            ports.Count == 0 ? null : new(1,name,[.. ports]));
    }

    // Neutral IFC4 reference geometry. Do not invent pipe fittings or equipment from drawing lines.
    public static void Write(Drawing drawing, string path)
    {
        if (drawing.Lines.Length == 0) throw new InvalidDataException("No geometry to export.");
        using var file = new StreamWriter(File.Open(path,FileMode.CreateNew),Encoding.ASCII);
        file.WriteLine("ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION(('Reference curves only'),'2;1');");
        file.WriteLine("FILE_NAME('reference.ifc','1970-01-01T00:00:00',('LoopFORGE'),('LoopFORGE'),'LoopFORGE','LoopFORGE','');");
        file.WriteLine("FILE_SCHEMA(('IFC4'));\nENDSEC;\nDATA;");
        int count = 0;
        string Entity(string body)
        {
            var key = $"#{++count}";
            file.WriteLine($"{key}={body};");
            return key;
        }
        string Id(string key)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(drawing.Name + "/" + key));
            var number = new System.Numerics.BigInteger(bytes.AsSpan(0,16),true,true);
            string id = "";
            for (int i = 0; i < 22; i++)
            {
                id = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_$"[(int)(number%64)] + id;
                number >>= 6;
            }
            return $"'{id}'";
        }
        string Text(string s) => "'\\X2\\" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(s)) + "\\X0\\'";
        string Real(double value) => value.ToString("0.0###########",CultureInfo.InvariantCulture);
        string Pt(Vertex p) => Entity($"IFCCARTESIANPOINT(({Real(p.X)},{Real(p.Y)},{Real(p.Z)}))");
        var axis = Entity($"IFCAXIS2PLACEMENT3D({Pt(new())},$,$)");
        var origin = Entity($"IFCLOCALPLACEMENT($,{axis})");
        var context = Entity($"IFCGEOMETRICREPRESENTATIONCONTEXT($,'Model',3,1.E-7,{axis},$)");
        var metre = Entity("IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.)");
        var units = Entity($"IFCUNITASSIGNMENT(({metre}))");
        var project = Entity($"IFCPROJECT({Id("project")},$,{Text(drawing.Name)},$,$,$,$,({context}),{units})");
        var building = Entity($"IFCBUILDING({Id("building")},$,'Reference',$,$,{origin},$,$,.ELEMENT.,$,$,$)");
        Entity($"IFCRELAGGREGATES({Id("aggregation")},$,$,$,{project},({building}))");
        var refs = new List<string>();
        foreach (var line in drawing.Lines)
        {
            var keys = string.Join(",",line.Points.Select(Pt));
            var curve = Entity($"IFCPOLYLINE(({keys}))");
            var set = Entity($"IFCGEOMETRICCURVESET(({curve}))");
            var rep = Entity($"IFCSHAPEREPRESENTATION({context},'FootPrint','GeometricCurveSet',({set}))");
            var shape = Entity($"IFCPRODUCTDEFINITIONSHAPE($,$,({rep}))");
            refs.Add(Entity($"IFCANNOTATION({Id(line.Id + "/" + refs.Count)},$,{Text(line.Id)},$,{Text(line.Layer)},{origin},{shape})"));
        }
        Entity($"IFCRELCONTAINEDINSPATIALSTRUCTURE({Id("contents")},$,$,$,({string.Join(",",refs)}),{building})");
        file.WriteLine("ENDSEC;\nEND-ISO-10303-21;");
    }
}
