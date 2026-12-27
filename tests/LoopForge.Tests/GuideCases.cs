using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void GuideCases(Action<string,Action> test)
    {
        test("UX-07 Same checked snapshot, 200 W, 18 l/h and 35 C return in both workflows",()=>{
            var p=TemperatureFixture();
            var guided=PlanningGuide.Evaluate(p,"EG");
            Check(guided.Matches(p,"EG") && !guided.Matches(p with {FlowC=44},"EG") && !guided.Matches(p,"OG"));
            var expert=BuildingCalculation.Design(BuildingCalculation.Calculate(p),"EG");
            Check(JsonSerializer.Serialize(expert,Engine.Json)==JsonSerializer.Serialize(guided.Design,Engine.Json));
            Near(guided.Loads!.RoomTargetsW,200,0);
            Near(guided.Active!.Hydraulics!.Links.Single(l=>l.Id=="pump").FlowM3S,5e-6,1e-12);
            Near(guided.Design!.DistributionStudy!.Heat.Links.Single(l=>l.Id=="plant").InletK,308.15,1e-6);
            Check(guided.Attention==PlanningStage.Documents);
            Check(Enum.GetValues<PlanningStage>().Select(PlanningGuide.Label).SequenceEqual(
                ["Gebäude","Räume","Heizflächen","Ergebnisse","Dokumente"]));
        });
        test("UX-07 Guide and expert graph agree on a hidden 200/21 W deficit",()=>{
            var p=TemperatureFixture();
            var state=PlanningGuide.Evaluate(p with {Distribution=p.Distribution! with {
                ShutoffPa=674.03718327158,Tolerance=.25,RadiatorSettings=[new("A",.18)]}},"EG");
            Check(state.Attention==PlanningStage.Results && state.Reason!.Contains("Betriebspunkt"));
            var study=state.Design!;
            var predicted=PlanningGuide.Delivery(study).Find("R")!;
            Near(study.Rooms.Single().DeficitW,0,1e-12);
            Near(predicted.DeficitW,200d/21,1e-5);
            Near(predicted.UsefulW,4000d/21,1e-5);
            Check(new BuildingGraph(study).After.Delivery!.Rooms.Single()==predicted);
            Check(ProcedureB.Create(state.Input,study).Outlets.Single().ProposedSetting==null);
        });
        test("UX-07 Missing geometry, site, failed emission and changed room never reuse old results",()=>{
            var p=TemperatureFixture();
            var empty=PlanningGuide.Evaluate(p with {Rooms=[]},"EG");
            Check(empty.Attention==PlanningStage.Rooms && empty.Active==null);
            var missing=PlanningGuide.Evaluate(p with {Site=null},"EG");
            Check(missing.Attention==PlanningStage.Building && missing.Loads==null);
            var room=p.Rooms[0] with {ExternalLoad=new(275,"Synthetic"),Heating=null,
                Below=new(10,"Synthetic")};
            var partial=PlanningGuide.Evaluate(p with {Rooms=[room]},"EG");
            Check(partial.Active!=null && partial.Design==null && partial.Attention==PlanningStage.Emitters);
            Near(partial.Loads!.RoomTargetsW,275,0);
            var changed=PlanningGuide.Evaluate(p with {DistributionLeads=null},"EG");
            Check(changed.Active!.Hydraulics==null && changed.Reason!=null);
            try{PlanningGuide.Evaluate(p,"EG",new CancellationToken(true));throw new Exception("Cancellation ignored.");}
            catch(OperationCanceledException){}
        });
        test("UX-07 Quick emitter selection preserves the radiator and sizing allowance",()=>{
            var source=TemperatureFixture().Rooms[0];
            var room=source with {Heating=source.Heating! with {ReserveFraction=.1}};
            var mixed=PlanningGuide.WithFloorShare(room,.25);
            Check(mixed.Heating!.Radiator==source.Heating!.Radiator && mixed.Heating.Layout==source.Heating.Layout);
            Check(room.Heating!.FloorShare==0 && mixed.Heating.Groups().Single().Id=="HK");
            Near(RoomHeatingDesign.Target(200,mixed.Heating)*mixed.Heating.FloorShare,55,1e-10);
            Check(PlanningGuide.WithFloorShare(mixed,0)==room);
            Check(PlanningGuide.WithFloorShare(room with {Heating=null},0).Heating!.Groups().Length==0);
            foreach(var bad in new[]{double.NaN,-.01,1.01})
            {
                try{PlanningGuide.WithFloorShare(room,bad);throw new Exception("Invalid floor share accepted.");}
                catch(InvalidDataException){}
            }
        });
        test("UX-07 Storey scope and room totals stay distinct across floor changes",()=>{
            var p=TemperatureFixture();
            var layout=BuildingLayout.Default();
            var upper=p.Rooms[0] with {Id="Other",ExternalLoad=new(420,"Synthetic")};
            var extra=new BuildingStorey("OG","Upper",StoreyKind.Upper,2.5,2.5){Draft=new([upper],[],null,p.Manifold,null)};
            var project=p with {Layout=layout with {Levels=[..layout.Levels,extra]}};
            var first=PlanningGuide.Evaluate(project,"EG");
            var second=PlanningGuide.Evaluate(project,"OG");
            Near(first.Loads!.RoomTargetsW,620,0);
            Near(second.Loads!.RoomTargetsW,620,0);
            Near(first.Active!.Rooms.Single().DesignLoadW,200,0);
            Near(second.Active!.Rooms.Single().DesignLoadW,420,0);
            Check(second.Active.Hydraulics==null && first.Active.Hydraulics!=null);
        });
    }
}
