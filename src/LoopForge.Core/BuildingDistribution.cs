namespace LoopForge.Core;

// HYD-009. Store only non-routed leads. Never copy a length across storeys.
public sealed record StoreyLead(string StoreyId,string Id,double SupplyM,double ReturnM);

public static class BuildingDistribution
{
    public static string[] ManualKeys(DistributionBranch[] branches)=>
        branches.Select(x=>x.Header).OfType<string>().Distinct().Order()
            .Concat(branches.Where(x=>x.Circuit==null).Select(x=>x.Id)).ToArray();

    // HYD-009/010. Length prefix keeps composite keys injective even when keys contain dots.
    internal static string Qualified(string level,string id)=>
        FormattableString.Invariant($"{level.Length}_{level}.{id}");

    // Leave room for "-valve" in a 64-character graph key. Long IFC keys and generated
    // radiator group IDs remain unchanged in the building. Duplicate keys fail validation.
    internal static string GraphKey(string raw)=>raw.Length<=58?raw:"B-"+
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)))[..32];

    // Explicit parallel star only. Each manual feed starts at the same supply and returns
    // directly to the plant. No inferred shared risers or pressure-independent floor pumps.
    public static BuildingFloorResult Parallel(BuildingHeatLoadResult loads,CancellationToken token=default)
    {
        if(loads.Storeys.Length<2)throw new InvalidDataException("Mindestens zwei Geschosse erforderlich.");
        var routed=new Dictionary<string,BuildingFloorResult>();
        var rooms=new List<RoomFloor>();
        foreach(var level in loads.Storeys.OrderByDescending(s=>s.BaseM))
        {
            token.ThrowIfCancellationRequested();
            var design=BuildingFloor.RouteStorey(loads,level.Id,null,routed);
            string Key(string id)=>Qualified(level.Id,id);
            foreach(var r in design.Rooms)
                rooms.Add(r with {NetworkLevel=level.Id,Input=r.Input with {Id=Key(r.Input.Id)},
                    Runs=r.Runs.Select(run=>run with {Id=GraphKey(Key(run.Id)),Room=Key(run.Room)}).ToArray()});
        }
        token.ThrowIfCancellationRequested();
        return Evaluate(new(loads.Input,[..rooms],null,null){DesignAttempted=true});
    }

    public static Network Compile(BuildingFloorResult design)
    {
        var branches=TwoPipe.Branches(design);
        bool parallel=design.Rooms.Any(r=>r.NetworkLevel!=null);
        var level=design.StoreyId??BuildingLayout.GroundId;
        var pairs=new Dictionary<string,LeadPair>(StringComparer.Ordinal);
        foreach(var lead in design.Input.DistributionLeads??[])
        {
            if(lead==null || string.IsNullOrWhiteSpace(lead.StoreyId) || string.IsNullOrWhiteSpace(lead.Id) ||
                !Validation.Positive(lead.SupplyM) || !Validation.Positive(lead.ReturnM))
                throw new InvalidDataException("Leitungs-ID und positive Anbindelängen je Geschoss prüfen.");
            if(!parallel && lead.StoreyId!=level)continue;
            var key=parallel?GraphKey(Qualified(lead.StoreyId,lead.Id)):lead.Id;
            if(!pairs.TryAdd(key,new(lead.SupplyM,lead.ReturnM)))
                throw new InvalidDataException("Doppelte Anbindung · "+key);
        }
        foreach(var b in branches)
        {
            if(b.Circuit is not {} run)continue;
            double depth=design.Input.LeadDepthM;
            if(!pairs.TryAdd(b.Id,new(BuildingFloor.LeadLength(run.Supply,depth),BuildingFloor.LeadLength(run.Return,depth))))
                throw new InvalidDataException("Gezeichnete Kreislängen dürfen nicht überschrieben werden · "+b.Id);
        }
        return TwoPipe.Compile(design,pairs);
    }

    // Keep placement and demand visible on incomplete hydraulics. Never retain a previous solution.
    public static BuildingFloorResult Evaluate(BuildingFloorResult design)
    {
        var clean=design with {Network=null,Hydraulics=null,DistributionStudy=null,DistributionIssue=null};
        if(!clean.DesignAttempted)return clean;
        if(clean.Input.Distribution==null)return clean with {DistributionIssue="Anlage, Ventile und Anbindelängen ergänzen."};
        try
        {
            var solution=TwoPipe.Solve(Compile(clean));
            var heat=CheckReceivers(clean,solution.Heat);
            return clean with {Network=solution.Network,Hydraulics=solution.Balance.Result,
                DistributionStudy=solution with {Heat=heat}};
        }
        catch(InvalidDataException e){return clean with {DistributionIssue=e.Message};}
        catch(EngineeringException e){return clean with {DistributionIssue=e.Issue.Code+" · "+e.Message};}
    }

    // THM-003. The imposed load calculation is a diagnostic. Infeasible temperatures are not delivery.
    public static HeatBalance CheckReceivers(BuildingFloorResult design,HeatBalance heat)
    {
        if(heat.Links.Length==0)return heat;
        var branches=TwoPipe.Branches(design);
        var rooms=design.Rooms.ToDictionary(x=>x.Input.Id);
        var temperatures=heat.Links.ToDictionary(x=>x.Id);
        var diagnostics=new List<Diagnostic>(heat.Diagnostics);
        foreach(var branch in branches)
        {
            var t=temperatures[branch.Id+"-load"];
            double limit=rooms[branch.RoomId].Input.SetpointC+273.15;
            if(branch.Circuit?.SurfaceCalculation is {} floor)
                limit=Math.Max(limit,floor.Case.Input.BelowK);
            if(t.OutletK<=limit)
                diagnostics.Add(new(Status.INFEASIBLE,"thermal.receiver",
                    "Imposed duty would cool the return to or below the receiver temperature.",t.Id));
        }
        return diagnostics.Count==heat.Diagnostics.Length?heat:
            heat with {Status=Status.INFEASIBLE,Diagnostics=[..diagnostics]};
    }
}
