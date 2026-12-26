using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Tests;

internal static partial class Program
{
    static FloorBuilding ParallelFixture()
    {
        var p=TemperatureFixture();
        var room=p.Rooms.Single() with {HeightM=2.5};
        var layout=BuildingLayout.Default();
        var upper=new BuildingStorey("U","Upper",StoreyKind.Upper,2.5,2.5)
            {Draft=new([room],[],null,new(0,0),null)};
        // Same emitter and two legs on each level. The common quadratic source loses
        // 10^12 * (2 * 5e-6)^2 = 100 Pa instead of 25 Pa in the single-storey fixture.
        return p with {Rooms=[room],Layout=layout with {Levels=[..layout.Levels,upper]},InterstoreyU=.5,
            Distribution=p.Distribution! with {ShutoffPa=2075},
            DistributionLeads=[..p.DistributionLeads!,new("U","R-HK01",1,1)]};
    }

    static void ParallelCases(Action<string,Action> test)
    {
        test("HYD-009 Shared pump and source use total flow with repeated room and valve identifiers",()=>{
            var p=ParallelFixture();
            var design=BuildingDistribution.Parallel(BuildingCalculation.Calculate(p));
            Check(design.CalculationState=="Calculated",design.DistributionIssue??design.CalculationState);
            var graph=new BuildingGraph(design);
            Check(graph.Budget.Paths.Length==2 && graph.Network.Links.OfType<Pump>().Count()==1);
            Near(graph.Budget.Segments.Single(s=>s.Id=="plant").DropPa,100,1e-8);
            var duty=TemperatureOperatingPoint.Evaluate(design);
            Near(duty.FlowM3S,10e-6,1e-12);
            Near(duty.MixedReturnC,35,1e-6);
            Near(duty.PumpHydraulicW,.02075,1e-8);
            Near(duty.HeatW,400,1e-5);
            Check(duty.Rooms.Select(r=>r.Id).Distinct().Count()==2);
            foreach(var r in duty.Rooms)Near(r.UsefulW,200,1e-5);
            Check(p.Rooms.Single().Id=="R");
            string longKey=new('X',64);
            var levels=p.Layout!.Levels;
            var migrated=p with {Layout=p.Layout with {Levels=[levels[0],levels[1] with {Id=longKey}]},
                DistributionLeads=[p.DistributionLeads![0],p.DistributionLeads[1] with {StoreyId=longKey}]};
            var linked=BuildingDistribution.Parallel(BuildingCalculation.Calculate(migrated));
            Near(TemperatureOperatingPoint.Evaluate(linked).FlowM3S,10e-6,1e-12);
        });
        test("HYD-010 Reject missing level feeds and insufficient combined generation",()=>{
            var p=ParallelFixture();
            var missing=BuildingDistribution.Parallel(BuildingCalculation.Calculate(p with {DistributionLeads=[p.DistributionLeads![0]]}));
            Check(missing.DistributionStudy==null && missing.DistributionIssue!.Contains("U.R-HK01"));
            var weak=BuildingDistribution.Parallel(BuildingCalculation.Calculate(p with {Distribution=p.Distribution! with {CapacityW=300}}));
            Check(weak.DistributionStudy!.Heat.Diagnostics.Any(i=>i.Code=="source.capacity"));
        });
    }
}
