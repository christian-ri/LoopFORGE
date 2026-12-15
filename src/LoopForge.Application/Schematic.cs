using LoopForge.Core;

namespace LoopForge.Application;

// Drawing coordinates are unitless. No operation on this type changes physical length or elevation.
public readonly record struct Spot(double X, double Y)
{
    public static Spot Mid(Spot a, Spot b) => new((a.X+b.X)/2, (a.Y+b.Y)/2);
    public bool InBounds() => Math.Abs(X) <= 1e6 && Math.Abs(Y) <= 1e6;
}

public enum Branch { Supply, Return, Boundary, Mixed, Unknown }

public sealed record Schematic(Dictionary<string,Spot> Nodes, Dictionary<string,Spot> Symbols)
{
    // Trace actual flow between thermal boundaries in both directions. A shared bypass
    // or a stagnant edge must not receive an unambiguous supply/return label.
    public static Dictionary<string,Branch> Branches(Network n,Solution solved)
    {
        var q=solved.Links.ToDictionary(f=>f.Id,f=>f.FlowM3S);
        var active=n.Links.Where(e=>Math.Abs(q[e.Id])>1e-12).ToArray();
        HashSet<string> Walk(bool downstream)
        {
            string Start(Link e)=>(q[e.Id]>0)==downstream?e.From:e.To;
            string End(Link e)=>(q[e.Id]>0)==downstream?e.To:e.From;
            var adjacent=active.Where(e=>e is not (Source or Emitter)).ToLookup(Start);
            var queue=new Queue<string>(active.OfType<Source>().Select(End));
            var reached=new HashSet<string>();
            while(queue.TryDequeue(out var node))
                foreach(var e in adjacent[node])
                    if(reached.Add(e.Id))queue.Enqueue(End(e));
            return reached;
        }
        var hot=Walk(true);var cold=Walk(false);
        return n.Links.ToDictionary(e=>e.Id,e=>e is Source or Emitter?Branch.Boundary:
            (hot.Contains(e.Id),cold.Contains(e.Id)) switch
            {
                (true,true)=>Branch.Mixed,(true,false)=>Branch.Supply,(false,true)=>Branch.Return,_=>Branch.Unknown
            });
    }

    public Spot Center(Link link) => Symbols.TryGetValue(link.Id, out var c) ? c : Spot.Mid(Nodes[link.From],Nodes[link.To]);

    public void Check(Network n)
    {
        if (Nodes == null || Symbols == null || Nodes.Count != n.Nodes.Length ||
            n.Nodes.Any(node => !Nodes.ContainsKey(node.Id)) ||
            Symbols.Keys.Except(n.Links.Select(l => l.Id)).Any() ||
            Nodes.Values.Concat(Symbols.Values).Any(p => !p.InBounds()))
            throw new InvalidDataException("Invalid schematic coordinates or references.");
    }

    public Schematic Move(string id, Spot p)
    {
        if (!p.InBounds()) throw new ArgumentOutOfRangeException(nameof(p));
        if (Nodes.ContainsKey(id)) return this with { Nodes = new(Nodes) { [id] = p } };
        return this with { Symbols = new(Symbols) { [id] = p } };
    }

    public static Schematic Arrange(Network n)
    {
        var result = new Schematic([],[]);
        if (n.Nodes.Length == 0) return result;
        var deg = n.Nodes.ToDictionary(v => v.Id, v => n.Links.Where(e => e.From==v.Id || e.To==v.Id).ToArray());
        var rows = deg.Values.All(es => es.Length>=2) ? Graphics.Rows(n,out _,out _) : null;
        static string Start(Graphics.Part p) => p.Forward ? p.Edge.From : p.Edge.To;
        static string End(Graphics.Part p) => p.Forward ? p.Edge.To : p.Edge.From;

        // A single closed circuit has no headers. Fold its ordered path onto two rails.
        if (deg.Values.All(es => es.Length==2))
        {
            var edge = n.Links.FirstOrDefault(e=>e is Source) ?? n.Links[0];
            var ordered = new List<Graphics.Part>();
            string at = edge.From;
            do
            {
                ordered.Add(new(edge,edge.From==at));
                at = End(ordered[^1]);
                edge = deg[at].Single(next => next.Id != edge.Id);
            } while (at != Start(ordered[0]));
            if (ordered.Count==n.Links.Length)
            {
                int half = (ordered.Count+1)/2;
                rows = [ordered.Take(half).ToList(),ordered.Skip(half).Reverse().Select(p=>new Graphics.Part(p.Edge,!p.Forward)).ToList()];
            }
        }
        if (rows != null)
        {
            double w = Math.Max(3,rows.Max(r=>r.Count))*168;
            double mid = (rows.Count-1)*80;
            result.Nodes[Start(rows[0][0])] = new(0,mid);
            result.Nodes[End(rows[0][^1])] = new(w,mid);
            for (int j=0;j<rows.Count;j++)
            {
                double step=w/rows[j].Count, y=j*160;
                for (int i=0;i<rows[j].Count;i++)
                {
                    var p=rows[j][i];
                    if (i>0) result.Nodes[Start(p)] = new(i*step,y);
                    if (i==0 || i==rows[j].Count-1) result.Symbols[p.Edge.Id]=new((i+.5)*step,y);
                }
            }
        }
        else
        {
            // Deterministic breadth layers also cover open and disconnected drafts.
            var seen = new HashSet<string>();
            int top=0;
            foreach (var root in n.Nodes.OrderByDescending(v=>v.Id==n.ReferenceNode))
            {
                if (!seen.Add(root.Id)) continue;
                List<string> layer = [root.Id];
                int column=0, height=0;
                while (layer.Count>0)
                {
                    var next = new List<string>();
                    for (int i=0;i<layer.Count;i++)
                    {
                        string id=layer[i];
                        result.Nodes[id]=new(column*200,top+i*160);
                        foreach(var e in deg[id])
                        {
                            var other = id==e.From ? e.To : e.From;
                            if (seen.Add(other)) next.Add(other);
                        }
                    }
                    height=Math.Max(height,layer.Count*160);
                    layer=next; column++;
                }
                top+=height+160;
            }
        }
        // Never hide parallel edges behind each other or coincident crossing labels.
        var centers = new List<Spot>();
        foreach(var e in n.Links)
        {
            var pos=result.Center(e);
            while (centers.Any(c=>Math.Abs(c.X-pos.X)<120 && Math.Abs(c.Y-pos.Y)<105) ||
                   result.Nodes.Values.Any(p=>Math.Abs(p.X-pos.X)<45 && Math.Abs(p.Y-pos.Y)<48))
                pos=new(pos.X,pos.Y+120);
            if(pos!=result.Center(e)) result.Symbols[e.Id]=pos;
            centers.Add(pos);
        }
        return result;
    }
}
