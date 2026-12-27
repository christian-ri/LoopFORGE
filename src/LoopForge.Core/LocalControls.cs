namespace LoopForge.Core;

public enum DataOrigin { Missing, Estimated, Synthetic, User, Supplied, ManufacturerReviewed }
public record Qualification(string Sha256,string Revision,DateOnly From,DateOnly Until,string License,
    bool UseAuthorized,bool Revoked,string Reviewer,string VerificationReference,string Units,DataOrigin Origin);
public record LiquidTable(string Formulation,string FractionBasis,double PressurePa,double ReferenceK,
    double MinLiquidK,double MaxLiquidK,bool LinearInterpolation,FluidGrid Grid)
{
    // FLU-001. A constant reference-state approximation with independent range checks.
    public Fluid At(double temperatureK)
    {
        if(string.IsNullOrWhiteSpace(Formulation)||FractionBasis is not ("mass" or "volume")||
            !Validation.Positive(PressurePa)||!Validation.Positive(MinLiquidK)||!Validation.Positive(MaxLiquidK)||
            !(temperatureK>=MinLiquidK&&temperatureK<=MaxLiquidK)||Grid==null||
            Grid.Samples is not {Length:>0} || !LinearInterpolation&&
            !Grid.Samples.Any(s=>s.Fraction==Grid.Fraction&&s.TemperatureK==temperatureK))
            throw new EngineeringException(Status.INSUFFICIENT_DATA,"fluid.envelope","Missing formulation, liquid state or authorized sample.");
        return Grid.At(temperatureK);
    }

    // Integral of piecewise-linear heat capacity at fixed composition and pressure.
    public double DeltaHJKg(double fromK,double toK)
    {
        _=At(fromK);_=At(toK);
        if(fromK==toK)return 0;
        if(!LinearInterpolation)throw new EngineeringException(Status.INSUFFICIENT_DATA,"fluid.interpolation","Heat capacity integration requires interpolation rights.");
        var knots=Grid.Samples.Select(s=>s.TemperatureK).Where(t=>t>Math.Min(fromK,toK)&&t<Math.Max(fromK,toK))
            .Append(fromK).Append(toK).Distinct().Order().ToArray();
        return Math.Sign(toK-fromK)*knots.Zip(knots.Skip(1),(a,b)=>
            (b-a)*(At(a).HeatCapacityJKgK+At(b).HeatCapacityJKgK)/2).Sum();
    }
}

public record DeviceRange(string Id,string Category,string FamilyKey,string ModelRevision,
    double MinFlowM3S,double MaxFlowM3S,double MinDropPa,double MaxDropPa,double MinK,double MaxK);
public record SpeedFit(string Pump,double Speed,double ShutoffAtSpeedPa,double CurvePaS2M6,double Efficiency);
public record ValveStages(string Valve,Setting[] Stages);
public record LocalControls(Qualification Qualification,LiquidTable Liquid,DeviceRange[] Devices,
    SpeedFit[] Curves,ValveStages[] Valves)
{
    static void Check(bool condition,string message)
    {
        if(!condition)throw new EngineeringException(Status.INSUFFICIENT_DATA,"controls.evidence",message);
    }

    public void Validate(Network n,DateOnly date)
    {
        var q=Qualification;
        Check(q.UseAuthorized&&!q.Revoked&&q.From<=date&&date<=q.Until&&q.Units=="SI;Kv=m3/h"&&
            q.Sha256 is {Length:64}&&q.Sha256.All(Uri.IsHexDigit)&&
            new[]{q.License,q.Revision,q.Reviewer,q.VerificationReference}.All(t=>!string.IsNullOrWhiteSpace(t))&&
            q.Origin is DataOrigin.Synthetic or DataOrigin.Supplied or DataOrigin.ManufacturerReviewed,
            "Missing use rights, effective review, provenance, explicit units or revision.");
        Check(n.Fluid==Liquid.At(Liquid.ReferenceK),"Network fluid does not match the reviewed reference state.");
        var keys=n.Links.Where(l=>l is Pump or Source or Valve).ToDictionary(e=>e.Id);
        Check(Devices.Length==keys.Count&&Devices.DistinctBy(d=>d.Id).Count()==keys.Count&&
            Devices.All(d=>keys.TryGetValue(d.Id,out var edge)&&edge.GetType().Name==d.Category&&
                !string.IsNullOrWhiteSpace(d.FamilyKey)&&!string.IsNullOrWhiteSpace(d.ModelRevision)&&
                d.MinFlowM3S>=0&&Validation.Positive(d.MaxFlowM3S)&&d.MaxFlowM3S>=d.MinFlowM3S&&
                d.MinDropPa>=0&&Validation.Positive(d.MaxDropPa)&&d.MaxDropPa>=d.MinDropPa&&
                Validation.Positive(d.MinK)&&Validation.Positive(d.MaxK)&&d.MaxK>=d.MinK),
            "Every valve, pump and source needs one unambiguous BIM mapping and validity range.");
        Check(Curves.DistinctBy(c=>(c.Pump,c.Speed)).Count()==Curves.Length&&Curves.All(c=>
            keys.GetValueOrDefault(c.Pump) is Pump&&Validation.Positive(c.Speed)&&Validation.Positive(c.ShutoffAtSpeedPa)&&
            c.CurvePaS2M6>=0&&double.IsFinite(c.CurvePaS2M6)&&c.Efficiency is >0 and <=1),
            "Duplicate or invalid speed fit.");
        Check(Valves.Length==keys.Values.OfType<Valve>().Count()&&Valves.DistinctBy(v=>v.Valve).Count()==Valves.Length&&
            Valves.All(v=>keys.GetValueOrDefault(v.Valve) is Valve&&v.Stages is {Length:>0 and <=100}&&
                v.Stages.All(s=>Validation.Key(s.Name)&&Validation.Positive(s.KvM3H))&&v.Stages.DistinctBy(s=>s.Name).Count()==v.Stages.Length),
            "Missing or ambiguous valve stages.");
    }

    public Network Apply(Network n)
    {
        Link Replace(Link link)
        {
            if(link is Pump p)
            {
                var fit=Curves.SingleOrDefault(f=>f.Pump==p.Id&&f.Speed==p.Speed)??
                    throw new EngineeringException(Status.INSUFFICIENT_DATA,"controls.speed","No exact speed fit.",p.Id);
                // Hydraulics.Drop multiplies the intercept by speed squared. Remove this factor once.
                return p with {ShutoffPa=fit.ShutoffAtSpeedPa/(p.Speed*p.Speed),CurvePaS2M6=fit.CurvePaS2M6,Efficiency=fit.Efficiency};
            }
            return link is Valve v?v with {Settings=Valves.Single(s=>s.Valve==v.Id).Stages}:link;
        }
        var result=n with {Links=n.Links.Select(Replace).ToArray()};
        Validation.Check(result);
        return result;
    }

    internal IEnumerable<Violation> Inspect(Solution solution,HeatBalance heat)
    {
        if(heat.Links.Length==0)throw new EngineeringException(Status.INSUFFICIENT_DATA,"controls.thermal","Thermal state unavailable.");
        foreach(var t in heat.Links){_=Liquid.At(t.InletK);_=Liquid.At(t.OutletK);}
        foreach(var d in Devices)
        {
            var flow=solution.Links.Single(f=>f.Id==d.Id);
            var temp=heat.Links.Single(t=>t.Id==d.Id);
            foreach(var (name,value,min,max,remedy) in new[]{
                ("flowM3S",flow.FlowM3S,d.MinFlowM3S,d.MaxFlowM3S,"Check flow direction, bypass and balancing."),
                ("differentialPa",d.Category=="Pump"?-flow.DropPa:flow.DropPa,d.MinDropPa,d.MaxDropPa,"Review pressure duty and control range."),
                ("inletK",temp.InletK,d.MinK,d.MaxK,"Review entering temperature."),
                ("outletK",temp.OutletK,d.MinK,d.MaxK,"Review leaving temperature.")})
            {
                if(value>=min&&value<=max)continue;
                double limit=value<min?min:max;
                yield return new(d.Id,name,value,limit,Math.Abs(value-limit),remedy);
            }
        }
    }
}
