namespace LoopForge.Core;

// HYD-001..006, HYD-008..010, PLANT-001/004. All resistances exclude separately modelled pipes and valves.
public record DistributionProfile(string Evidence, double ShutoffPa, double PumpCurvePaS2M6,
    double SourceResistancePaS2M6, double CapacityW, double Tolerance,
    double FeedBoreM, double FeedRoughnessM, double FeedLocalK, double HeaderLocalK,
    double FloorPortResistancePaS2M6, Setting[] RadiatorSettings, Setting[] FloorSettings);
public record DistributionBranch(string Id, string RoomId, string? Header, double Watts, FloorRun? Circuit,
    RadiatorSelection? Radiator, RadiatorLayout? Layout)
{
    public double? ReturnC {get;init;}
}
public record LeadPair(double SupplyM,double ReturnM);
public record DistributionResult(Network Network,Study Balance,HeatBalance Heat,bool Exhaustive);

public static class TwoPipe
{
    // UFH-004/009, RAD-003, THM-002. Design loads are targets, not verified delivery.
    public static DistributionBranch[] Branches(BuildingFloorResult design)
    {
        if(!design.DesignAttempted)throw new InvalidDataException("Zuerst Heizflächen auslegen.");
        var items=new List<DistributionBranch>();
        foreach(var room in design.Rooms)
        {
            foreach(var run in room.Runs)
                items.Add(new(run.Id,room.Input.Id,room.Header("FBH"),run.UsefulW+run.DownW,run,null,null)
                    {ReturnC=run.SurfaceCalculation?.Point.Water.ReturnK-273.15});
            if(room.RadiatorTargetW<=0)continue;
            foreach(var group in room.Input.Heating?.Groups()??[])
            {
                var duty=room.HeatingResult?.Duties.SingleOrDefault(d=>d.Id==group.Id);
                if(duty?.CapacityW==null || duty.LoadW is not double watts)
                    throw new InvalidDataException(room.Input.Name+" · "+(duty?.Issue??"Heizkörperleistung fehlt."));
                var heating=group.Input.Resolve(room.Input.Heating!.FloorShare);
                var layout=heating.Layout??throw new InvalidDataException(room.Input.Name+" · Heizkörpermaße fehlen.");
                for(int i=1;i<=layout.Count;i++)
                    items.Add(new(room.RadiatorKey(FormattableString.Invariant($"{group.Id}{i:D2}")),room.Input.Id,layout.ViaHeader?room.Header("HK"):null,
                        watts/layout.Count,null,heating.Radiator,layout){ReturnC=duty.ReturnC});
            }
        }
        if(items.Count==0)throw new InvalidDataException("Keine ausgelegten Verbraucher vorhanden.");
        return [..items];
    }

    public static Network Compile(BuildingFloorResult design,IReadOnlyDictionary<string,LeadPair> lengths)
    {
        var b=design.Input;
        var p=b.Distribution??throw new InvalidDataException("Pumpen-, Rohr- und Ventildaten fehlen.");
        if(string.IsNullOrWhiteSpace(p.Evidence) || p.HeaderLocalK<0 || !double.IsFinite(p.HeaderLocalK) ||
            !Validation.Positive(p.FeedBoreM) || !double.IsFinite(p.FeedRoughnessM) || p.FeedRoughnessM<0 ||
            p.FeedRoughnessM/p.FeedBoreM>.05 || p.FloorPortResistancePaS2M6<0 || !double.IsFinite(p.FloorPortResistancePaS2M6))
            throw new InvalidDataException("Quelle und Verteilerverluste prüfen.");
        var branches=Branches(design);
        foreach(var group in branches.Where(x=>x.Header!=null).GroupBy(x=>x.Header))
        {
            var limit=group.First().Circuit==null?b.Equipment?.RadiatorHeader.Outlets:b.Equipment?.FloorHeader.Outlets;
            if(group.Count()>limit)throw new InvalidDataException("Verteiler hat zu wenige Abgänge · "+group.Key);
        }
        if(branches.Any(x=>x.Circuit!=null) && p.FloorPortResistancePaS2M6<=0)
            throw new InvalidDataException("FBH-Anschlusswiderstand je Kreis ergänzen.");
        var nodes=new List<Node>{new("return",0),new("feed",0),new("supply",0)};
        var links=new List<Link>{new Source("plant","return","feed",p.SourceResistancePaS2M6,b.FlowC+273.15,p.CapacityW),
            new Pump("pump","feed","supply",p.ShutoffPa,p.PumpCurvePaS2M6)};
        void Node(string id)=>nodes.Add(new(id,0));
        LeadPair Length(string key)=>lengths.TryGetValue(key,out var value)?value:
            throw new InvalidDataException($"Vor- und Rücklauflängen fehlen · {key}");
        Pipe Feed(string id,string from,string to,double length,double extraK=0)=>
            new(id,from,to,length,p.FeedBoreM,p.FeedRoughnessM,p.FeedLocalK+extraK);
        if(!double.IsFinite(p.FeedLocalK)||p.FeedLocalK<0)throw new InvalidDataException("Einzelverluste prüfen.");
        foreach(string header in branches.Select(x=>x.Header).OfType<string>().Distinct())
        {
            var pair=Length(header);
            Node(header+"-s");Node(header+"-r");
            links.Add(Feed(header+"-in","supply",header+"-s",pair.SupplyM,p.HeaderLocalK));
            links.Add(Feed(header+"-out",header+"-r","return",pair.ReturnM,p.HeaderLocalK));
        }
        foreach(var item in branches)
        {
            string id=item.Id;
            var pair=Length(id);
            var supply=item.Header==null?"supply":item.Header+"-s";
            var ret=item.Header==null?"return":item.Header+"-r";
            var settings=item.Circuit==null?p.RadiatorSettings:p.FloorSettings;
            if(settings is not {Length:>0} || settings.Any(s=>s==null))
                throw new InvalidDataException("Ventilkennlinie fehlt · "+id);
            string a=id+"-a",c=id+"-c",d=id+"-d";
            Node(a);Node(c);Node(d);
            links.Add(new Valve(id+"-valve",supply,a,settings[0].Name,settings));
            if(item.Circuit is {} circuit)
            {
                Node(id+"-b");
                links.Add(BuildingFloor.BranchPipe(circuit,"-in",a,id+"-b",pair.SupplyM));
                links.Add(BuildingFloor.BranchPipe(circuit,"-coil",id+"-b",c,circuit.Coil.LengthM));
                links.Add(BuildingFloor.BranchPipe(circuit,"-out",d,ret,pair.ReturnM));
                if(pair.SupplyM+pair.ReturnM+circuit.Coil.LengthM>b.MaxLengthM)
                    throw new InvalidDataException("Maximale Kreislänge überschritten · "+circuit.Id);
            }
            else
            {
                links.Add(Feed(id+"-in",a,c,pair.SupplyM));
                links.Add(Feed(id+"-out",d,ret,pair.ReturnM));
            }
            double resistance=item.Circuit!=null?p.FloorPortResistancePaS2M6:
                item.Radiator?.ResistancePaS2M6??throw new InvalidDataException("Heizkörperwiderstand fehlt · "+id);
            links.Add(new Emitter(id+"-load",c,d,resistance,new(item.Watts,b.FlowC-(item.ReturnC??b.ReturnC))));
        }
        var result=new Network(1,b.Name,p.Evidence,b.Fluid,"return",[..nodes],[..links],p.Tolerance);
        Validation.Check(result);
        return result;
    }

    public static DistributionResult Solve(Network network)
    {
        Validation.Check(network);
        var valves=network.Links.OfType<Valve>().ToArray();
        int combinations=1;
        foreach(var valve in valves)combinations=Math.Min(4097,combinations*valve.Settings.Length);
        bool exhaustive=combinations<=4096;
        var study=exhaustive?Balancing.Run(network,true):Search(network,valves);
        // BAL-01. The last coordinate trial is not the original system.
        if(!exhaustive)
        {
            Solution? baseline=null;
            try {baseline=NetworkSolver.Solve(network);}
            catch(EngineeringException ex) when(ex.Issue.Status is Status.NON_CONVERGED or Status.INFEASIBLE)
            {
                study=study with {Diagnostics=[..study.Diagnostics,ex.Issue with {Code="baseline."+ex.Issue.Code}]};
            }
            study=study with {Baseline=baseline};
        }
        var flows=study.Result.Links.ToDictionary(f=>f.Id);
        var selected=network with {Links=network.Links.Select(l=>l is Valve v?v with {Selected=flows[l.Id].Setting!}:l).ToArray()};
        if(!exhaustive)study=study with {Result=NetworkSolver.Solve(selected)};
        if(study.Result.Links.Any(x=>x.FlowM3S<=0))
            throw new InvalidDataException("Umgekehrte oder unterbrochene Strömung im Zweirohrnetz.");
        return new(selected,study,Thermal.Evaluate(selected,study.Result),exhaustive);
    }

    // HYD-010: discrete coordinate search. A miss cannot establish global infeasibility.
    static Study Search(Network n,Valve[] valves)
    {
        var choices=valves.ToDictionary(v=>v.Id,v=>v.Selected);
        Study? best=null;
        int tried=0;
        // Moving one port can worsen the other port's error on a shared header.
        // Seed the search with simultaneous settings before changing one valve at a time.
        for(int i=0;i<valves.Max(v=>v.Settings.Length);i++)
        {
            Link Seed(Link edge)
            {
                if(edge is not Valve v)return edge;
                var s=v.Settings[Math.Min(i,v.Settings.Length-1)];
                return v with {Selected=s.Name,Settings=[s]};
            }
            tried++;
            Study candidate;
            try {candidate=Balancing.Run(n with {Links=n.Links.Select(Seed).ToArray()},true);}
            catch(EngineeringException ex) when(ex.Issue.Code=="balance.exhausted"){continue;}
            if(best!=null && candidate.Result.MaxRelativeError>=best.Result.MaxRelativeError)continue;
            best=candidate;
            foreach(var flow in candidate.Result.Links.Where(f=>f.Setting!=null))choices[flow.Id]=flow.Setting!;
        }
        for(int pass=0;pass<3;pass++)
        {
            bool changed=false;
            foreach(var active in valves)
            {
                if(tried+active.Settings.Length>4096)break;
                Link Pin(Link link)
                {
                    if(link is not Valve v)return link;
                    var name=choices[v.Id];
                    return v with {Selected=name,Settings=v.Id==active.Id?v.Settings:[v.Settings.Single(x=>x.Name==name)]};
                }
                Study trial;
                try {trial=Balancing.Run(n with {Links=n.Links.Select(Pin).ToArray()},true);}
                catch(EngineeringException ex) when(ex.Issue.Code=="balance.exhausted")
                {tried+=active.Settings.Length;continue;}
                tried+=trial.Candidates;
                if(best!=null && trial.Result.MaxRelativeError>=best.Result.MaxRelativeError)continue;
                best=trial;
                choices[active.Id]=trial.Result.Links.Single(l=>l.Id==active.Id).Setting!;
                changed=true;
            }
            if(!changed || best?.Status==Status.FEASIBLE)break;
        }
        if(best==null)throw new InvalidDataException("Keine Ventilkombination geprüft.");
        return best with { Candidates=tried,Status=best.Status==Status.FEASIBLE?Status.FEASIBLE:Status.NO_SOLUTION_FOUND,
            Diagnostics=[new(Status.REVIEW_REQUIRED,"balance.local","Local search only. No global optimum or infeasibility proof.")] };
    }
}
