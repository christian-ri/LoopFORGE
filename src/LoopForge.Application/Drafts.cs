using LoopForge.Core;

namespace LoopForge.Application;

public enum PartKind { Pipe, Source, Pump, Valve, Emitter }
public readonly record struct Anchor(Spot Position, string? Node = null);

/// <summary>Immutable editing operations. Inputs may have open paths, never broken IDs.</summary>
public static class Drafts
{
    const string Origin = "User draft. Starting characteristics are synthetic assumptions for review.";

    public static Project Empty(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
            throw new ArgumentException("Expected a project name of 1–120 characters.");
        return new(new(1,name.Trim(),Origin,new(1000,.0005,4200),"",[],[],.01),false) { Layout=new([],[]) };
    }

    public static Project Prepare(Project p)
    {
        var n=p.Network;
        if(n.Nodes.Length==0 && n.Links.Length==0)
        {
            if(n.SchemaVersion!=1 || string.IsNullOrWhiteSpace(n.Name) || n.Name.Length>120 ||
                string.IsNullOrWhiteSpace(n.Origin) || n.ReferenceNode.Length>0 ||
                !(n.Fluid.DensityKgM3>0 && n.Fluid.HeatCapacityJKgK>0 && n.Fluid.ViscosityPaS>0))
                throw new InvalidDataException("Invalid empty project.");
        }
        else
        {
            Review.Prepare(n,null);
            if(n.Nodes.Any(v=>!n.Links.Any(e=>e.From==v.Id || e.To==v.Id)))
                throw new InvalidDataException("Isolated junction in input.");
        }
        var layout=p.Layout ?? Schematic.Arrange(n);
        if(p.StartingValues!=null && p.StartingValues.Except(n.Links.Select(l=>l.Id)).Any())
            throw new InvalidDataException("Invalid starting value reference.");
        layout.Check(n);
        return p with {Layout=layout};
    }

    public static string[] OpenEnds(Network n) => n.Nodes.Where(v=>n.Links.Count(e=>e.From==v.Id || e.To==v.Id)==1)
        .Select(v=>v.Id).ToArray();

    static string Unique(HashSet<string> ids,string prefix)
    {
        int i=1;
        while(!ids.Add($"{prefix}-{i:D2}")) i++;
        return $"{prefix}-{i:D2}";
    }

    static HashSet<string> Keys(Network n) => [..n.Nodes.Select(v=>v.Id),..n.Links.Select(l=>l.Id)];

    // Synthetic defaults match the reference case. They are never presented as catalogue values.
    static Link Create(PartKind kind,HashSet<string> ids,string a,string b) => kind switch
    {
        PartKind.Pipe => new Pipe(Unique(ids,"L"),a,b,6,.014,.00001,1),
        PartKind.Source => new Source(Unique(ids,"H"),a,b,2e11,323.15),
        PartKind.Pump => new Pump(Unique(ids,"P"),a,b,16000,8e11),
        PartKind.Valve => new Valve(Unique(ids,"V"),a,b,"II",[new("I",.19),new("II",.32925),new("III",.48)]),
        PartKind.Emitter => new Emitter(Unique(ids,"E"),a,b,2e12,new(1260,10)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    static Project Rebuild(Project p, Node[] nodes, Link[] edges, Schematic layout)
    {
        var ids=edges.SelectMany(e=>new[]{e.From,e.To}).ToHashSet();
        nodes=nodes.Where(v=>ids.Contains(v.Id)).ToArray();
        var components=edges.Select(l=>l.Id).ToHashSet();
        var network=p.Network with {Nodes=nodes,Links=edges,
            ReferenceNode=ids.Contains(p.Network.ReferenceNode)?p.Network.ReferenceNode:nodes.FirstOrDefault()?.Id??""};
        var shape=new Schematic(layout.Nodes.Where(k=>ids.Contains(k.Key)).ToDictionary(),
            layout.Symbols.Where(k=>components.Contains(k.Key)).ToDictionary());
        // Remove dependent attachments only where references can no longer be resolved.
        var catalog=p.Catalog;
        if(catalog!=null && (!catalog.Rooms.Select(r=>r.Emitter).ToHashSet().SetEquals(edges.OfType<Emitter>().Select(e=>e.Id))
            || catalog.SizePipes.Any(id=>!components.Contains(id)))) catalog=null;
        var plan=p.Plan?.Tasks.Any(t=>t.Components.Any(id=>!components.Contains(id)))==true ? null : p.Plan;
        var scenario=p.Scenario;
        if(scenario?.Loads?.Any(l=>!components.Contains(l.Emitter))==true ||
            scenario?.Rules?.Limits.Any(l=>!components.Contains(l.Component))==true) scenario=null;
        var defaults=p.StartingValues?.Where(components.Contains).ToArray();
        return Prepare(p with {Network=network,Layout=shape,AcceptedDiameterM=null,Catalog=catalog,StartingValues=defaults is {Length:>0}?defaults:null,
            Plan=plan,Scenario=scenario,Balance=false});
    }

    public static Project Connect(Project p,PartKind kind,Anchor first,Anchor last)
    {
        var n=p.Network;
        var ids=Keys(n);
        var nodes=n.Nodes.ToList();
        var shape=new Schematic(new(p.Layout!.Nodes),new(p.Layout.Symbols));
        double z=n.Nodes.FirstOrDefault(v=>v.Id==first.Node || v.Id==last.Node)?.ElevationM??0;
        string Endpoint(Anchor a)
        {
            if(a.Node!=null) return a.Node;
            var existing=shape.Nodes.FirstOrDefault(item=>item.Value==a.Position);
            if(existing.Key!=null)return existing.Key;
            string id=Unique(ids,"N");
            nodes.Add(new(id,z));
            shape.Nodes.Add(id,a.Position);
            return id;
        }
        string from=Endpoint(first),to=Endpoint(last);
        if(!shape.Nodes.ContainsKey(from)||!shape.Nodes.ContainsKey(to)||shape.Nodes[from]==shape.Nodes[to])
            throw new InvalidDataException("Choose two distinct endpoints.");
        Link added=Create(kind,ids,from,to);
        var center=shape.Center(added);
        while(n.Links.Any(l=>Math.Abs(shape.Center(l).X-center.X)<80 && Math.Abs(shape.Center(l).Y-center.Y)<78))
            center=new(center.X,center.Y+120);
        if(center!=shape.Center(added)) shape.Symbols.Add(added.Id,center);
        return Rebuild(p with {StartingValues=[..p.StartingValues??[],added.Id]},[..nodes],[..n.Links,added],shape);
    }

    public static Project Remove(Project p,string id) =>
        Rebuild(p,p.Network.Nodes,p.Network.Links.Where(e=>e.Id!=id).ToArray(),p.Layout!);

    // Merge one free end only. Never collapse a complete junction or silently change its elevation.
    public static Project Join(Project p,string end,string target)
    {
        var link=p.Network.Links.Single(l=>l.From==end || l.To==end);
        return Replace(p,link.From==end?link with {From=target}:link with {To=target});
    }

    public static Project Detach(Project p,string linkId,string end)
    {
        var n=p.Network;
        var link=n.Links.Single(l=>l.Id==linkId && (l.From==end || l.To==end));
        if(n.Links.Count(e=>e.From==end || e.To==end)<2)throw new InvalidOperationException("The end is already free.");
        var id=Unique(Keys(n),"N");
        var node=n.Nodes.Single(v=>v.Id==end);
        var pt=p.Layout!.Nodes[end];
        var loose=new Spot(pt.X,pt.Y+80);
        while(p.Layout.Nodes.Values.Contains(loose))loose=new(loose.X+80,loose.Y);
        var shape=p.Layout with {Nodes=new(p.Layout.Nodes){[id]=loose},Symbols=new(p.Layout.Symbols)};
        shape.Symbols.Remove(linkId);
        var detached=link.From==end?link with {From=id}:link with {To=id};
        return Rebuild(p,[..n.Nodes,node with {Id=id}],n.Links.Select(e=>e.Id==linkId?detached:e).ToArray(),shape);
    }

    public static Project Replace(Project p,Link updated)
    {
        var n=p.Network;
        var old=n.Links.Single(l=>l.Id==updated.Id);
        var edges=n.Links.Select(e=>e.Id==updated.Id?updated:e).ToArray();
        if(old.From==updated.From && old.To==updated.To)
            return Prepare(p with {Network=n with {Links=edges},AcceptedDiameterM=null});
        var symbols=new Dictionary<string,Spot>(p.Layout!.Symbols);
        if(old.From!=updated.To || old.To!=updated.From) symbols.Remove(old.Id);
        return Rebuild(p,n.Nodes,edges,p.Layout with {Symbols=symbols});
    }

    public static Project Split(Project p,string pipeId,PartKind? insert=null)
    {
        var n=p.Network;
        var pipe=n.Links.OfType<Pipe>().Single(l=>l.Id==pipeId);
        if(pipe.Bim!=null || pipe.Geometry!=null)
            throw new InvalidDataException("Split referenced geometry in the source model.");
        var ids=Keys(n);
        var shape=new Schematic(new(p.Layout!.Nodes),new(p.Layout.Symbols));
        var a=shape.Nodes[pipe.From]; var b=shape.Nodes[pipe.To];
        var mid=shape.Center(pipe);
        var nodes=n.Nodes.ToList();
        var z=(nodes.Single(v=>v.Id==pipe.From).ElevationM+nodes.Single(v=>v.Id==pipe.To).ElevationM)/2;
        string AddNode(Spot pt)
        {
            string id=Unique(ids,"N"); nodes.Add(new(id,z)); shape.Nodes[id]=pt; return id;
        }
        bool upright=Math.Abs(a.X-b.X)<1e-6;
        if(shape.Symbols.ContainsKey(pipe.Id))
        {
            a=upright?new(mid.X,a.Y):new(a.X,mid.Y);
            b=upright?new(mid.X,b.Y):new(b.X,mid.Y);
        }
        static Spot Third(Spot start,Spot end)=>new((2*start.X+end.X)/3,(2*start.Y+end.Y)/3);
        var x=AddNode(insert==null?mid:Third(a,b));
        var y=insert==null?x:AddNode(Third(b,a));
        var half=pipe with {LengthM=pipe.LengthM/2,LocalK=pipe.LocalK/2,
            HeatLoss=pipe.HeatLoss is {} h ? h with {UaWK=h.UaWK/2}:null};
        var tail=half with {Id=Unique(ids,"L"),From=y};
        var links=n.Links.Select(l=>l.Id==pipeId?half with {To=x}:l).ToList();
        links.Add(tail);
        if(shape.Symbols.Remove(pipeId))
        {
            shape.Symbols[pipe.Id]=Spot.Mid(a,shape.Nodes[x]);
            shape.Symbols[tail.Id]=Spot.Mid(b,shape.Nodes[y]);
        }
        var defaults=p.StartingValues?.ToList()??[];
        if(defaults.Contains(pipe.Id))defaults.Add(tail.Id);
        if(insert is {} kind)
        {
            links.Add(Create(kind,ids,x,y));
            defaults.Add(links[^1].Id);
        }
        return Rebuild(p with {StartingValues=[..defaults]},[..nodes],[..links],shape);
    }

    public static Project Circuit(string name)
    {
        var p=Empty(name);
        Spot[] points=[new(0,0),new(180,0),new(360,0),new(540,0),new(360,180),new(180,180)];
        PartKind[] parts=[PartKind.Source,PartKind.Pump,PartKind.Pipe,PartKind.Valve,PartKind.Emitter,PartKind.Pipe];
        for(int i=0;i<parts.Length;i++)
            p=Connect(p,parts[i],new(points[i],p.Network.Nodes.LastOrDefault()?.Id),
                new(points[(i+1)%points.Length],i==parts.Length-1?p.Network.Nodes[0].Id:null));
        return p with {Layout=Schematic.Arrange(p.Network)};
    }
}
