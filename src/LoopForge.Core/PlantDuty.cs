namespace LoopForge.Core;

public record FeedPort(string Inlet,string Outlet);
public record Booster(double ShutoffPa,double CurvePaS2M6,double Speed,double? Efficiency);
public record MixingSet(Setting[] Hot,Setting[] Bypass,string HotPreset,string BypassPreset,double TargetK,double ToleranceK);
public record Riser(string Id,FeedPort[] Feeds,double SupplyM,double ReturnM,double DiameterM,double RoughnessM,
    double SupplyKLoss,double ReturnKLoss,Booster? Pump=null,MixingSet? Mixer=null,string? Parent=null);
public record ControlSection(string ValveId,string[] Path,double AvailablePa,string Reference,double? MeasuredM3S=null);
public record DutyChange(string Name,Dictionary<string,double> LoadFractions,Dictionary<string,double> PumpSpeeds,
    Dictionary<string,string> Presets);
public record PlantRequest(string Evidence,Riser[] Risers,ControlSection[] Controls,DutyChange[] Partial,
    Scenario? Limits=null);
public record ControlBudget(string ValveId,string Emitter,string Preset,double TargetM3S,double OtherPa,
    double ValvePa,double AvailableForValvePa,double ResidualPa,double? DesignAuthority,double? MeasuredDeviationM3S);
public record MixerState(string Id,double? MixedK,double TargetK,double? HotFraction,bool WithinTolerance);
public record PlantPoint(string Name,Solution Solution,HeatBalance Heat,MixerState[] Mixing,Violation[] Violations)
{
    public Dictionary<string,double> PumpInputW {get;init;}=[];
}
public record PlantResult(Status Status,Network Network,ControlBudget[] Budgets,PlantPoint Design,PlantPoint[] Partial)
{
    public Qualification? Evidence {get;init;}
}

// HYD-007/009/010, PLANT-001..004. A side study never mutates the accepted building.
public static class PlantDuty
{
    static void Require(bool ok,string reason)
    {
        if(!ok)throw new EngineeringException(Status.INVALID_INPUT,"plant.input",reason);
    }

    // HYD-009. Removing the supply and return collectors must isolate a complete feed.
    // Moving one side of two different branches silently changes the circuit topology.
    static bool Paired(Network original,FeedPort pair)
    {
        var inlet=original.Links.Single(e=>e.Id==pair.Inlet);
        if(inlet.To is "supply" or "return")return false;
        var seen=new HashSet<string>{inlet.To};
        var pending=new Queue<string>(seen);
        var ends=new HashSet<string>();
        while(pending.TryDequeue(out var node))
        {
            foreach(var edge in original.Links.Where(e=>e.From==node||e.To==node))
            {
                var other=edge.From==node?edge.To:edge.From;
                if(other is "supply" or "return")ends.Add(edge.Id);
                else if(seen.Add(other))pending.Enqueue(other);
            }
        }
        return ends.SetEquals([pair.Inlet,pair.Outlet]);
    }

    public static Network Connect(Network original,Riser[] groups)
    {
        Validation.Check(original);
        var links=original.Links.ToDictionary(e=>e.Id);
        var nodes=original.Nodes.ToList();
        var used=new HashSet<string>();
        var parents=new HashSet<string>();
        foreach(var g in groups)
        {
            Require(Validation.Key(g.Id)&&g.Id.Length<=52&&(g.Parent==null||parents.Contains(g.Parent))&&
                parents.Add(g.Id)&&g.Feeds.Length>0,"Use distinct risers in parent-first order.");
            string s=g.Id+"-s",r=g.Id+"-r",inlet=g.Parent==null?"supply":g.Parent+"-s",
                outlet=g.Parent==null?"return":g.Parent+"-r";
            void Add(Link edge)=>Require(links.TryAdd(edge.Id,edge),"Duplicate edge "+edge.Id);
            void Node(string id)=>nodes.Add(new(id,0));
            Node(s);Node(r);
            foreach(var pair in g.Feeds)
            {
                Require(used.Add(pair.Inlet)&&used.Add(pair.Outlet)&&
                    links.GetValueOrDefault(pair.Inlet)?.From=="supply"&&links.GetValueOrDefault(pair.Outlet)?.To=="return"&&
                    original.Links.Any(e=>e.Id==pair.Inlet)&&original.Links.Any(e=>e.Id==pair.Outlet),
                    "Expected unique supply and return edges on the original distribution.");
                Require(Paired(original,pair),"Feed edges must bound the same isolated distribution branch.");
                links[pair.Inlet]=links[pair.Inlet] with {From=s};
                links[pair.Outlet]=links[pair.Outlet] with {To=r};
            }
            string upstream=s;
            if(g.Pump is {} p)
            {
                upstream=g.Id+"-suction";Node(upstream);
                Add(new Pump(g.Id+"-pump",upstream,s,p.ShutoffPa,p.CurvePaS2M6,p.Speed,p.Efficiency));
            }
            if(g.Mixer is {} m)
            {
                Require(g.Pump!=null && Validation.Positive(m.TargetK)&&double.IsFinite(m.ToleranceK)&&m.ToleranceK>=0,
                    "A recirculating group requires a secondary pump, target and tolerance.");
                string hot=g.Id+"-hot";Node(hot);
                Add(new Valve(g.Id+"-injection",hot,upstream,m.HotPreset,m.Hot));
                Add(new Valve(g.Id+"-bypass",r,upstream,m.BypassPreset,m.Bypass));
                upstream=hot;
            }
            Add(new Pipe(g.Id+"-up",inlet,upstream,g.SupplyM,g.DiameterM,g.RoughnessM,g.SupplyKLoss));
            Add(new Pipe(g.Id+"-down",r,outlet,g.ReturnM,g.DiameterM,g.RoughnessM,g.ReturnKLoss));
        }
        var result=original with {Nodes=[..nodes],Links=[..links.Values]};
        Validation.Check(result);
        return result;
    }

    // Only a single series circuit with an externally specified constant differential.
    public static ControlBudget Budget(Network n,ControlSection spec)
    {
        var links=n.Links.ToDictionary(l=>l.Id);
        Require(Validation.Positive(spec.AvailablePa)&&!string.IsNullOrWhiteSpace(spec.Reference)&&
            spec.Path.Length>=2&&spec.Path.Distinct().Count()==spec.Path.Length&&spec.Path.All(links.ContainsKey)&&
            (spec.MeasuredM3S==null || double.IsFinite(spec.MeasuredM3S.Value)),"Incomplete controlled section.");
        var path=spec.Path.Select(id=>links[id]).ToArray();
        Require(path.All(l=>l is Pipe or Valve or Emitter)&&path.OfType<Valve>().Count()==1&&
            path.OfType<Emitter>().Count()==1&&path.OfType<Valve>().Single().Id==spec.ValveId&&
            path.Select(l=>l.From).Append(path[^1].To).Distinct().Count()==path.Length+1&&
            path.Zip(path.Skip(1)).All(p=>p.First.To==p.Second.From&&
                links.Values.Count(l=>l.From==p.First.To||l.To==p.First.To)==2),"Expected one series valve and one emitter.");
        var emitter=path.OfType<Emitter>().Single();
        Require(emitter.Design!=null,"Missing emitter design flow.");
        double target=Hydraulics.DesignFlow(n.Fluid,emitter.Design!);
        double other=path.Where(l=>l is not Valve).Sum(l=>Hydraulics.Drop(n.Fluid,l,target));
        var valve=path.OfType<Valve>().Single();
        double available=spec.AvailablePa-other;
        var best=valve.Settings.Select(s=>(s.Name,Pa:Hydraulics.Drop(n.Fluid,valve with {Selected=s.Name},target)))
            .OrderBy(v=>Math.Abs(v.Pa-available)).ThenBy(v=>v.Name,StringComparer.Ordinal).First();
        return new(valve.Id,emitter.Id,best.Name,target,other,best.Pa,available,available-best.Pa,
            available>0?best.Pa/(best.Pa+other):null,spec.MeasuredM3S-target);
    }

    public static PlantResult Evaluate(Network input,PlantRequest request,LocalControls? controls=null,DateOnly? date=null)
    {
        Require(!string.IsNullOrWhiteSpace(request.Evidence)&&request.Controls.DistinctBy(c=>c.ValveId).Count()==request.Controls.Length&&
            request.Partial.Length<=100&&request.Partial.DistinctBy(p=>p.Name).Count()==request.Partial.Length&&
            request.Limits is null or {Properties:null,Loads:null,LoadFactor:1},"Supply evidence and distinct controls and duty points. Only rules belong in limits.");
        var connected=Connect(input,request.Risers);
        if(controls!=null)
        {
            controls.Validate(connected,date??DateOnly.FromDateTime(DateTime.UtcNow));
            connected=controls.Apply(connected);
        }
        var budgets=request.Controls.Select(s=>Budget(connected,s)).ToArray();
        var chosen=budgets.Where(b=>b.AvailableForValvePa>0).ToDictionary(b=>b.ValveId,b=>b.Preset);
        var design=connected with {Links=connected.Links.Select(l=>l is Valve v&&chosen.TryGetValue(v.Id,out var setting)?
            v with {Selected=setting}:l).ToArray()};
        PlantPoint Run(string name,Network n)
        {
            if(controls!=null)n=controls.Apply(n);
            var solution=NetworkSolver.Solve(n);
            var heat=Thermal.Evaluate(n,solution);
            var review=Review.Inspect(new(n,new(Status.REVIEW_REQUIRED,null,solution,1,[]),heat,[],1),request.Limits,null);
            var issues=review.Violations.ToList();
            if(controls!=null)issues.AddRange(controls.Inspect(solution,heat));
            var power=new Dictionary<string,double>();
            var flows=solution.Links.ToDictionary(x=>x.Id);
            foreach(var pump in n.Links.OfType<Pump>())
            {
                var point=flows[pump.Id];
                if(point.FlowM3S>0&&point.DropPa<0&&pump.Efficiency is {} efficiency)
                    power.Add(pump.Id,-point.DropPa*point.FlowM3S/efficiency);
                if(point.FlowM3S<=0 || point.DropPa>=0)
                    issues.Add(new(pump.Id,"hydraulicPowerW",-point.FlowM3S*point.DropPa,0,Math.Abs(point.FlowM3S*point.DropPa),
                        "Check pump direction, speed and available head."));
            }
            if(n.TargetTolerance is {} tolerance)
                foreach(var f in solution.Links.Where(f=>f.TargetM3S>0&&Math.Abs(f.RelativeError??0)>tolerance))
                {
                    double limit=f.TargetM3S!.Value*(1+Math.Sign(f.RelativeError!.Value)*tolerance);
                    issues.Add(new(f.Id,"targetFlowM3S",f.FlowM3S,limit,Math.Abs(f.FlowM3S-limit),
                        "Review branch preset and pump pressure at this duty point."));
                }
            if(name=="design")
                foreach(var b in budgets.Where(b=>b.AvailableForValvePa<b.ValvePa&&b.ResidualPa< -NetworkSolver.PressureTolerancePa))
                    issues.Add(new(b.ValveId,"availablePa",b.AvailableForValvePa,b.ValvePa,-b.ResidualPa,
                        "Check controller boundary, branch losses and available preset."));
            var mixers=request.Risers.Where(g=>g.Mixer!=null).Select(g=>{
                var m=g.Mixer!;
                double hot=flows[g.Id+"-injection"].FlowM3S,rec=flows[g.Id+"-bypass"].FlowM3S;
                bool positive=hot>0&&rec>=0;
                double? mixed=positive?heat.Links.SingleOrDefault(x=>x.Id==g.Id+"-pump")?.InletK:null;
                return new MixerState(g.Id,mixed,m.TargetK,positive?hot/(hot+rec):null,
                    mixed is double actual&&Math.Abs(actual-m.TargetK)<=m.ToleranceK);
            }).ToArray();
            return new(name,solution,heat,mixers,[..issues]){PumpInputW=power};
        }
        PlantPoint Change(DutyChange d)
        {
            bool Is<T>(string id)=>design.Links.Any(e=>e.Id==id&&e is T);
            Require(Validation.Key(d.Name)&&d.Name!="design"&&
                d.LoadFractions.All(p=>Is<Emitter>(p.Key)&&p.Value is >0 and <=1)&&
                d.PumpSpeeds.All(p=>Is<Pump>(p.Key)&&Validation.Positive(p.Value))&&
                d.Presets.Keys.All(Is<Valve>),"Unknown change or invalid duty value.");
            Link Update(Link e)=>e switch {
                Emitter {Design:{} load} x when d.LoadFractions.TryGetValue(e.Id,out double f)=>x with {Design=load with {LoadW=load.LoadW*f}},
                Pump p when d.PumpSpeeds.TryGetValue(e.Id,out double s)=>p with {Speed=s,Efficiency=s==p.Speed?p.Efficiency:null},
                Valve v when d.Presets.TryGetValue(e.Id,out string? stage)=>v with {Selected=stage},
                _=>e};
            Require(d.LoadFractions.Keys.All(k=>design.Links.OfType<Emitter>().Single(e=>e.Id==k).Design!=null),"Missing emitter duty.");
            return Run(d.Name,design with {Links=design.Links.Select(Update).ToArray()});
        }
        var initial=Run("design",design);
        var trials=request.Partial.Select(Change).ToArray();
        bool failed=budgets.Any(b=>b.AvailableForValvePa<=0) || trials.Append(initial).Any(t=>
            t.Heat.Status==Status.INFEASIBLE||t.Violations.Length>0||t.Mixing.Any(m=>!m.WithinTolerance));
        var missing=trials.Append(initial).Any(t=>t.Heat.Status is Status.INSUFFICIENT_DATA or Status.NON_CONVERGED);
        return new(failed?Status.INFEASIBLE:missing?Status.INSUFFICIENT_DATA:Status.REVIEW_REQUIRED,design,budgets,initial,trials);
    }
}
