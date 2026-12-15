namespace LoopForge.Core;

// The tree is only a coordinate system. Every non-tree link contributes an independent cycle.
internal sealed class Topology
{
    internal record Step(int Parent, int Node, int Edge, int Sign);
    public List<Step> Tree { get; } = [];
    public List<int[]> Cycles { get; } = [];
    public int[] From { get; }
    public int[] To { get; }
    public int Root { get; }

    public Topology(Network network)
    {
        var index = network.Nodes.Select((v, i) => (v.Id, i)).ToDictionary(x => x.Id, x => x.i);
        Root = index[network.ReferenceNode];
        From = network.Links.Select(e => index[e.From]).ToArray();
        To = network.Links.Select(e => index[e.To]).ToArray();
        var adjacent = network.Nodes.Select(_ => new List<Step>()).ToArray();
        for (int i = 0; i < From.Length; i++)
        {
            adjacent[From[i]].Add(new(From[i], To[i], i, 1));
            adjacent[To[i]].Add(new(To[i], From[i], i, -1));
        }

        var treeEdges = new bool[From.Length];
        var parents = new Step?[index.Count];
        var queue = new Queue<int>();
        queue.Enqueue(Root);
        while (queue.TryDequeue(out int v))
        {
            foreach (var s in adjacent[v])
            {
                if (s.Node == Root || parents[s.Node] != null) continue;
                parents[s.Node] = s;
                treeEdges[s.Edge] = true;
                Tree.Add(s);
                queue.Enqueue(s.Node);
            }
        }
        if (Tree.Count != index.Count - 1)
        {
            var missing = network.Nodes.Where((_, i) => i != Root && parents[i] == null);
            throw new EngineeringException(Status.INVALID_INPUT, "graph.disconnected",
                $"No path to reference from {string.Join(", ", missing.Select(v => v.Id))}. Split separate domains.");
        }

        for (int i = 0; i < From.Length; i++)
        {
            if (treeEdges[i]) continue;
            var cycle = new int[From.Length];
            cycle[i] = 1;
            // Add root → from and to → root. Shared segments cancel exactly.
            for (var s = parents[From[i]]; s != null; s = parents[s.Parent]) cycle[s.Edge] += s.Sign;
            for (var s = parents[To[i]]; s != null; s = parents[s.Parent]) cycle[s.Edge] -= s.Sign;
            Cycles.Add(cycle);
        }
        if (Cycles.Count == 0 || Cycles.Count > 64)
            throw new EngineeringException(Status.INVALID_INPUT, "graph.cycles", "The closed-loop prototype requires 1–64 independent cycles.");
        for (int i = 0; i < From.Length; i++)
            if (!Cycles.Any(c => c[i] != 0))
                throw new EngineeringException(Status.INVALID_INPUT, "graph.bridge", "This path has no return route. Check the connections.", network.Links[i].Id);
    }
}
