namespace LoopForge.Core;

// HYD-008..010. Applies only to the single-pump, parallel two-pipe compiler.
public sealed record DistributionPath(string BranchId,string RoomId,string[] Edges,double TargetM3S,double RequiredPa);
public sealed record DesignSegment(string Id,double FlowM3S,double DropPa,string? Setting);
public sealed record DistributionPaths(DistributionPath[] Paths,DesignSegment[] Segments,double PumpGainPa)
{
    public DistributionPath Critical=>Paths.OrderByDescending(x=>x.RequiredPa)
        .ThenBy(x=>x.BranchId,StringComparer.Ordinal).First();

    public static DistributionPaths Analyze(BuildingFloorResult design)
    {
        var n=design.DistributionStudy?.Network??throw new InvalidDataException("Zuerst das Zweirohrnetz berechnen.");
        var edges=n.Links.ToDictionary(e=>e.Id);
        var flow=n.Links.ToDictionary(e=>e.Id,_=>0d);
        var paths=new List<DistributionPath>();
        foreach(var branch in TwoPipe.Branches(design))
        {
            string id=branch.Id;
            var ids=new List<string>{"pump"};
            if(branch.Header!=null)ids.Add(branch.Header+"-in");
            ids.Add(id+"-valve");
            ids.Add(id+"-in");
            if(branch.Circuit!=null)ids.Add(id+"-coil");
            ids.Add(id+"-load");
            ids.Add(id+"-out");
            if(branch.Header!=null)ids.Add(branch.Header+"-out");
            ids.Add("plant");
            var target=Hydraulics.DesignFlow(n.Fluid,((Emitter)edges[id+"-load"]).Design!);
            string start=edges["pump"].From;
            foreach(string key in ids)
            {
                if(edges[key].From!=start)throw new InvalidDataException("Unterbrochener Zweirohrpfad · "+key);
                start=edges[key].To;
                flow[key]+=target;
            }
            if(start!=edges["pump"].From)throw new InvalidDataException("Offener Rücklauf · "+id);
            paths.Add(new(id,branch.RoomId,[..ids],target,0));
        }
        // Minimum documented valve loss at design demand, no assumed regulating reserve.
        DesignSegment Budget(Link edge)
        {
            var q=flow[edge.Id];
            if(!(q>0))throw new InvalidDataException("Kein Zielpfad · "+edge.Id);
            if(edge is Valve valve)edge=valve with {Selected=valve.Settings.MaxBy(s=>s.KvM3H)!.Name};
            double loss=Hydraulics.Drop(n.Fluid,edge,q);
            if(!double.IsFinite(loss))throw new InvalidDataException("Druckbedarf außerhalb des Wertebereichs.");
            return new(edge.Id,q,loss,(edge as Valve)?.Selected);
        }
        var segments=n.Links.Select(Budget).ToArray();
        var drops=segments.ToDictionary(s=>s.Id,s=>s.DropPa);
        return new(paths.Select(x=>x with {RequiredPa=x.Edges.Skip(1).Sum(id=>drops[id])}).ToArray(),
            segments,-drops["pump"]);
    }
}
