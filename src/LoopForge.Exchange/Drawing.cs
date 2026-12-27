using LoopForge.Core;
using IxMilia.Dxf;
using IxMilia.Dxf.Entities;

namespace LoopForge.Exchange;

public readonly record struct Vertex(double X, double Y, double Z = 0)
{
    public static Vertex operator +(Vertex a, Vertex b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vertex operator -(Vertex a, Vertex b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vertex operator *(Vertex a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public Vertex Unit() => Length > 1e-12 ? this * (1 / Length) : throw new InvalidDataException("Invalid placement axis.");
    public Vertex Cross(Vertex b) => new(Y*b.Z-Z*b.Y, Z*b.X-X*b.Z, X*b.Y-Y*b.X);
}
public record Trace(string Id, string Layer, Vertex[] Points)
{
    public double LengthM => Points.Zip(Points.Skip(1), (a, b) => (b - a).Length).Sum();
}
public record Asset(string Id, string Type, string Name, Vertex? Origin);
public record Drawing(string Name, Trace[] Lines, Asset[] Assets, string[] Warnings, Snapshot? Ports = null)
{
    public static Drawing Open(string path, double? unitlessScale = null)
    {
        if (new FileInfo(path).Length > 128 * 1024 * 1024) throw new InvalidDataException("File exceeds 128 MiB.");
        try { return Read(path,unitlessScale); }
        catch(Exception ex) when (ex is not (IOException or InvalidDataException or OutOfMemoryException or UnauthorizedAccessException))
        {
            throw new InvalidDataException("Cannot decode drawing. "+ex.Message,ex);
        }
    }

    private static Drawing Read(string path,double? unitlessScale)
    {
        var doc = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".ifc" => Ifc.Read(path),
            ".dxf" => Dxf.Read(path, unitlessScale),
            ".dwg" => Dwg.Read(path, unitlessScale),
            _ => throw new InvalidDataException("Use an IFC STEP, DXF or DWG file.")
        };
        if (doc.Lines.Sum(t=>(long)t.Points.Length)>2000000) throw new InvalidDataException("Drawing exceeds point budget.");
        if (doc.Lines.SelectMany(t => t.Points).Any(p => !double.IsFinite(p.Length)))
            throw new InvalidDataException("Non-finite geometry.");
        return doc;
    }

    public static Drawing Panel(FloorInput input, Circuit circuit)
    {
        var points = new List<Vertex>();
        Vertex Map(Point p) => new(p.X, input.HeightM - p.Y);
        points.Add(Map(circuit.Segments[0].Start));
        foreach (var s in circuit.Segments)
        {
            if (s.RadiusM > 0)
            {
                var a = Map(s.Start);
                var center = s.Centre is {} c?Map(c):(a + Map(s.End)) * .5;
                points.AddRange(Dxf.Arc(center, s.RadiusM, Math.Atan2(a.Y-center.Y,a.X-center.X),
                    s.Clockwise ? -s.Sweep() : s.Sweep()).Skip(1).SkipLast(1));
            }
            points.Add(Map(s.End));
        }
        return new(input.Room, [
            new("Panel", "LF_BOUNDARY", [new(0,0), new(input.WidthM,0), new(input.WidthM,input.HeightM),
                new(0,input.HeightM),new(0,0)]),
            new("Circuit", "LF_PIPE", [.. points])], [], ["Panel only. Connections and installation approval pending."]);
    }
}

public static class Dxf
{
    // Tessellate in metres with a maximum nominal chord error of 0.25 mm.
    internal static Vertex[] Arc(Vertex center, double r, double start, double span)
    {
        if (!double.IsFinite(r + start + span) || r <= 0 || Math.Abs(span) > 2 * Math.PI + 1e-8)
            throw new InvalidDataException("Invalid circular arc.");
        double count = Math.Ceiling(Math.Abs(span) / (2 * Math.Acos(1 - Math.Min(.00025 / r, .01))));
        if (count > 100000) throw new InvalidDataException("Arc exceeds tessellation budget.");
        int n = Math.Max(2, (int)count);
        return Enumerable.Range(0,n+1).Select(i =>
        {
            double t = start + i * span / n;
            return center + new Vertex(r * Math.Cos(t), r * Math.Sin(t));
        }).ToArray();
    }

    internal static Vertex[] Poly((Vertex P, double Bulge)[] list, bool close)
    {
        if (list.Length < 2) return [];
        var result = new List<Vertex> { list[0].P };
        for (int i = 0; i < list.Length - (close ? 0 : 1); i++)
        {
            var (a,b) = list[i];
            var end = list[(i+1)%list.Length].P;
            if (Math.Abs(b) > 1e-10)
            {
                var d = end - a;
                var center = (a + end)*.5 + new Vertex(-d.Y,d.X) * ((1-b*b)/(4*b));
                result.AddRange(Arc(center, (a-center).Length, Math.Atan2(a.Y-center.Y,a.X-center.X),
                    4*Math.Atan(b)).Skip(1).SkipLast(1));
            }
            result.Add(end);
            if (result.Count > 1000000) throw new InvalidDataException("Polyline exceeds point budget.");
        }
        return [.. result];
    }

    public static Drawing Read(string path, double? unitlessScale)
    {
        var file = DxfFile.Load(path);
        double scale = file.Header.DefaultDrawingUnits switch
        {
            DxfUnits.Millimeters => .001, DxfUnits.Centimeters => .01, DxfUnits.Meters => 1,
            DxfUnits.Decimeters => .1, DxfUnits.Feet => .3048, DxfUnits.Inches => .0254,
            DxfUnits.Unitless when unitlessScale is > 0 => unitlessScale.Value,
            _ => throw new InvalidDataException("Unsupported or missing DXF units. Set $INSUNITS or specify the unitless scale.")
        };
        var lines = new List<Trace>();
        var warnings = new HashSet<string>();
        Vertex P(DxfPoint p) => new Vertex(p.X,p.Y,p.Z)*scale;
        bool Top(DxfVector normal) => normal.X == 0 && normal.Y == 0 && normal.Z >= 0;
        int index = 0, points = 0;
        foreach (var e in file.Entities.Where(e => !e.IsInPaperSpace))
        {
            index++;
            Vertex[] vertices = e switch
            {
                DxfLine l => [P(l.P1),P(l.P2)],
                DxfArc a when Top(a.Normal) => Arc(P(a.Center), a.Radius*scale, a.StartAngle*Math.PI/180,
                    ((a.EndAngle-a.StartAngle+360)%360)*Math.PI/180),
                DxfCircle c when Top(c.Normal) => Arc(P(c.Center),c.Radius*scale,0,Math.PI*2),
                DxfLwPolyline l when Top(l.ExtrusionDirection) => Poly(l.Vertices.Select(v =>
                    (new Vertex(v.X,v.Y,l.Elevation)*scale,v.Bulge)).ToArray(),l.IsClosed),
                DxfPolyline l when !l.IsPolyfaceMesh && !l.Is3DPolygonMesh && Top(l.Normal) =>
                    Poly(l.Vertices.Select(v => (P(v.Location),v.Bulge)).ToArray(),l.IsClosed),
                _ => []
            };
            points += vertices.Length;
            if (points > 2000000) throw new InvalidDataException("Drawing exceeds point budget.");
            if (vertices.Length < 2) warnings.Add($"Skipped DXF {e.EntityTypeString} or unsupported orientation.");
            else lines.Add(new($"DXF-{index}",e.Layer,vertices));
        }
        if (lines.Count == 0) throw new InvalidDataException("No supported model-space curves. Explode block references before import.");
        return new(Path.GetFileNameWithoutExtension(path),[.. lines],[],[.. warnings]);
    }

    public static void Write(Drawing drawing, string path)
    {
        if (drawing.Lines.Length == 0) throw new InvalidDataException("No geometry to export.");
        // A small ASCII section stream avoids library defaults for transparency and object ownership.
        using var output = new StreamWriter(File.Open(path,FileMode.CreateNew),System.Text.Encoding.ASCII);
        void Pair(int group,object value)
        {
            output.WriteLine(group);
            output.WriteLine(Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture));
        }
        Pair(0,"SECTION"); Pair(2,"HEADER"); Pair(9,"$ACADVER"); Pair(1,"AC1024");
        Pair(9,"$INSUNITS"); Pair(70,6); Pair(9,"$MEASUREMENT"); Pair(70,1);
        Pair(0,"ENDSEC"); Pair(0,"SECTION"); Pair(2,"ENTITIES");
        int handle = 256;
        foreach (var trace in drawing.Lines)
        {
            var layer = new string(trace.Layer.Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_').Take(120).ToArray());
            string Entity(string name,string type,string? parent = null)
            {
                string key = (++handle).ToString("X");
                Pair(0,name); Pair(5,key);
                if (parent != null) Pair(330,parent);
                Pair(100,"AcDbEntity"); Pair(8,layer.Length == 0 ? "0" : layer);
                if (type.Length > 0) Pair(100,type);
                return key;
            }
            var owner = Entity("POLYLINE","AcDb3dPolyline");
            Pair(66,1); Pair(10,0); Pair(20,0); Pair(30,0); Pair(70,8);
            foreach (var point in trace.Points)
            {
                Entity("VERTEX","AcDbVertex",owner); Pair(100,"AcDb3dPolylineVertex");
                Pair(10,point.X); Pair(20,point.Y); Pair(30,point.Z); Pair(70,32);
            }
            Entity("SEQEND","",owner);
        }
        Pair(0,"ENDSEC"); Pair(0,"EOF");
    }
}
