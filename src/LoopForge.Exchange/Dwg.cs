using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using CSMath;

namespace LoopForge.Exchange;

public static class Dwg
{
    internal static Drawing Read(string path, double? unitlessScale)
    {
        var document = DwgReader.Read(path);
        double scale = document.Header.InsUnits switch
        {
            UnitsType.Inches => .0254, UnitsType.Feet => .3048, UnitsType.Millimeters => .001,
            UnitsType.Centimeters => .01, UnitsType.Meters => 1, UnitsType.Decimeters => .1,
            UnitsType.Unitless when unitlessScale is > 0 => unitlessScale.Value,
            _ => throw new InvalidDataException("Unsupported or missing DWG units. Set $INSUNITS or specify the unitless scale.")
        };
        Vertex P(XYZ point) => new(point.X * scale, point.Y * scale, point.Z * scale);
        bool Top(XYZ normal) => normal.X == 0 && normal.Y == 0 && normal.Z >= 0;
        var traces = new List<Trace>();
        var warnings = new HashSet<string>();
        int points = 0;
        foreach (var e in document.ModelSpace.Entities)
        {
            Vertex[] vertices = e switch
            {
                Line l => [P(l.StartPoint), P(l.EndPoint)],
                Arc a when Top(a.Normal) => Dxf.Arc(P(a.Center), a.Radius * scale, a.StartAngle, a.Sweep),
                Circle c when Top(c.Normal) => Dxf.Arc(P(c.Center), c.Radius * scale, 0, 2 * Math.PI),
                LwPolyline l when Top(l.Normal) => Dxf.Poly(l.Vertices.Select(v =>
                    (new Vertex(v.Location.X * scale, v.Location.Y * scale, l.Elevation * scale), v.Bulge)).ToArray(), l.IsClosed),
                Polyline2D l when Top(l.Normal) => Dxf.Poly(l.Vertices.Select(v =>
                    (P(v.Location), v.Bulge)).ToArray(), l.IsClosed),
                _ => []
            };
            points += vertices.Length;
            if (points > 2000000) throw new InvalidDataException("Drawing exceeds point budget.");
            if (vertices.Length < 2) warnings.Add($"Skipped DWG {e.ObjectName} or unsupported orientation.");
            else traces.Add(new($"DWG-{e.Handle:X}", e.Layer.Name, vertices));
        }
        if (traces.Count == 0) throw new InvalidDataException("No supported model-space curves. Explode block references before import.");
        return new(Path.GetFileNameWithoutExtension(path), [.. traces], [], [.. warnings]);
    }
}
