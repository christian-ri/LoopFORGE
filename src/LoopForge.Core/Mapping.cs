namespace LoopForge.Core;

public record ElementMapping(string Element, string[] Connections, bool Junction);
public record Enrichment(string Document, string Name, string Origin, string ReferenceNode, Fluid Fluid,
    double TargetTolerance, Dictionary<string, string> PortNodes, ElementMapping[] Elements, Link[] Characteristics);
public record CompiledModel(Network? Network, Diagnostic[] Issues);

public static class Mapping
{
    // Review explicitly maps external connectors and component paths. A junction is an explicit zero-loss choice.
    public static CompiledModel Compile(Snapshot snapshot, Enrichment map)
    {
        var graph = Physical.Compile(snapshot);
        var issues = graph.Diagnostics.Where(i => i.Code != "bim.enrichment").ToList();
        void Missing(string component, string note) => issues.Add(new(Status.INSUFFICIENT_DATA, "bim.mapping", note, component));
        if (map.Document != snapshot.Document || map.PortNodes == null || map.Elements == null || map.Characteristics == null ||
            map.Elements.Any(e => e == null || e.Connections == null) || map.Characteristics.Any(e => e == null) ||
            map.Elements.DistinctBy(e => e.Element).Count() != map.Elements.Length ||
            map.Characteristics.DistinctBy(e => e.Id).Count() != map.Characteristics.Length)
            throw new EngineeringException(Status.INVALID_INPUT, "bim.document", "Check document, unique element bindings and path definitions.");
        var ports = snapshot.Ports.ToDictionary(p => p.Key);
        foreach (var id in map.PortNodes.Keys.Except(ports.Keys)) Missing(id, "Unrecognized port.");
        foreach (var port in ports.Values)
        {
            if (!map.PortNodes.TryGetValue(port.Key, out var id) || !Validation.Key(id)) Missing(port.Key, "Assign a hydraulic node.");
            if (port.References.Any(other => map.PortNodes.GetValueOrDefault(other) != id))
                Missing(port.Key, "Connected ports must share a hydraulic node.");
        }
        foreach (var id in map.Elements.Select(e => e.Element).Except(ports.Values.Select(p => p.Element)))
            Missing(id, "Element absent from snapshot.");
        var assigned = new HashSet<string>();
        var links = new List<Link>();
        foreach (var group in ports.Values.GroupBy(p => p.Element))
        {
            var mapping = map.Elements.SingleOrDefault(e => e.Element == group.Key);
            if (mapping == null) { Missing(group.Key, "Define component losses or explicitly review as a junction."); continue; }
            var nodes = group.Select(p => map.PortNodes.GetValueOrDefault(p.Key)).Distinct().ToArray();
            if (mapping.Junction)
            {
                if (nodes.Length != 1 || mapping.Connections.Length != 0) Missing(group.Key, "Inconsistent junction mapping.");
                continue;
            }
            var covered = new HashSet<string>();
            foreach (var path in mapping.Connections)
            {
                var link = map.Characteristics.SingleOrDefault(l => l.Id == path);
                if (link == null || !assigned.Add(path) || !nodes.Contains(link.From) || !nodes.Contains(link.To))
                { Missing(group.Key, $"Check endpoints, ownership and characteristic of {path}."); continue; }
                if (link is Emitter { Design: null } or Source { SupplyK: null } or Source { CapacityW: null })
                    Missing(group.Key, "Specify load, spread and source boundaries.");
                covered.Add(link.From);
                covered.Add(link.To);
                var host = snapshot.Context?.SingleOrDefault(o => o.Link == null && o.Id == group.Key);
                links.Add(link with { Bim = new(snapshot.Document, group.Key, Version: host?.Version) });
            }
            if (nodes.Any(node => node == null || !covered.Contains(node))) Missing(group.Key, "Not all ports have reviewed paths.");
        }
        foreach (var link in map.Characteristics.Where(l => !assigned.Contains(l.Id))) Missing(link.Id, "Unbound path.");
        if (!links.Any(e => e is Pump) || !links.Any(e => e is Source)) Missing(snapshot.Document, "Specify source and pump.");
        if (issues.Count > 0) return new(null, [.. issues]);
        var groups = ports.Values.GroupBy(p => map.PortNodes[p.Key]).ToArray();
        foreach (var g in groups)
        {
            if (g.Max(p => p.ZMetres) - g.Min(p => p.ZMetres) > 1e-5) Missing(g.Key, "Inconsistent node elevations.");
            var connected = new HashSet<string> { g.First().Key };
            int size;
            do
            {
                size = connected.Count;
                foreach (var p in g.Where(p => connected.Contains(p.Key)))
                {
                    connected.UnionWith(p.References);
                    if (map.Elements.Any(e => e.Element == p.Element && e.Junction))
                        connected.UnionWith(g.Where(x => x.Element == p.Element).Select(x => x.Key));
                }
            } while (size != connected.Count);
            if (g.Any(p => !connected.Contains(p.Key))) Missing(g.Key, "Unconnected ports cannot share a node.");
        }
        if (issues.Count > 0) return new(null, [.. issues]);
        var n = new Network(1, map.Name, map.Origin, map.Fluid, map.ReferenceNode,
            [.. groups.Select(g => new Node(g.Key, g.First().ZMetres))], [.. links], map.TargetTolerance);
        try { Validation.Check(n); _ = new Topology(n); }
        catch (EngineeringException e) { return new(null, [e.Issue]); }
        return new(n, []);
    }
}
