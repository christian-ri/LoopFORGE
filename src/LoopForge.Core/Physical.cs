namespace LoopForge.Core;

public sealed record Port(string Key, string Element, string Category, double XMetres, double YMetres, double ZMetres, string[] References);
public sealed record Position(double X,double Y,double Z);
public sealed record ModelObject(string Id,string Version,string Category,string Name,Position[] Bounds,string? Link = null);
public sealed record Snapshot(int SchemaVersion, string Document, Port[] Ports,ModelObject[]? Context = null);
public sealed record Highlight(string Document,string Element,string Version);
public sealed record Connection(string A, string B);
public sealed record PhysicalGraph(Status Status, Snapshot Input, Connection[] Connections,
    Diagnostic[] Diagnostics);

public static class Physical
{
    // Keep multi-port elements intact. Connections within a family require separate technical data.
    public static PhysicalGraph Compile(Snapshot snapshot)
    {
        if (snapshot.SchemaVersion != 1 || string.IsNullOrWhiteSpace(snapshot.Document) ||
            snapshot.Ports is not { Length: > 0 } ||
            snapshot.Context != null && (snapshot.Context.Any(o=>o==null || string.IsNullOrWhiteSpace(o.Id) ||
                string.IsNullOrWhiteSpace(o.Version) || o.Bounds is not {Length:0 or 8} ||
                o.Bounds.Any(p=>p==null || !double.IsFinite(p.X+p.Y+p.Z))) ||
                snapshot.Context.DistinctBy(o=>(o.Link,o.Id)).Count()!=snapshot.Context.Length) ||
            snapshot.Ports.Any(p => p == null || string.IsNullOrWhiteSpace(p.Element) ||
                string.IsNullOrWhiteSpace(p.Key) || p.References == null ||
                p.References.Any(string.IsNullOrWhiteSpace) || !double.IsFinite(p.XMetres + p.YMetres + p.ZMetres)) ||
            snapshot.Ports.DistinctBy(p => p.Key).Count() != snapshot.Ports.Length)
            throw new EngineeringException(Status.INVALID_INPUT, "bim.snapshot", "Check unique ports, document key and coordinates.");
        var ports = snapshot.Ports.ToDictionary(p => p.Key);
        var connections = new HashSet<Connection>();
        var diagnostics = new List<Diagnostic>();
        foreach (var p in ports.Values)
        {
            if (p.References.Length == 0)
                diagnostics.Add(new(Status.REVIEW_REQUIRED, "bim.open", "Check unconnected port or missing equipment.", p.Key));
            foreach (var other in p.References)
            {
                if (!ports.TryGetValue(other, out var peer) || peer.Element == p.Element || !peer.References.Contains(p.Key))
                    diagnostics.Add(new(Status.INSUFFICIENT_DATA, "bim.reference", "Reference is external, internal or not reciprocal.", p.Key));
                else if (string.CompareOrdinal(p.Key, other) < 0)
                    connections.Add(new(p.Key, other));
            }
        }
        diagnostics.Add(new(Status.REVIEW_REQUIRED, "bim.enrichment",
            "Map internal paths, boundaries, design loads and characteristics before hydraulic analysis."));
        return new(Status.REVIEW_REQUIRED, snapshot, [.. connections.OrderBy(c => c.A, StringComparer.Ordinal)
            .ThenBy(c => c.B, StringComparer.Ordinal)], [.. diagnostics]);
    }
}
