using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void MixedHeatingChecks(Action<string,Action> Test, Fluid water)
    {
        Test("RAD-06 Two radiator models, retained identities, temperature and residual after limited floor output", () =>
        {
            // UFH-009 / RAD-001..003: synthetic linear characteristics at 20 K, two unequal branches.
            var box=new PlanBox(0,0,4,3);
            var first=new EmitterInput("Synthetic A","Lab",500,50,1,10,60,1e12,1,true,1,.6,.1,null);
            var second=first with {Product="Synthetic B",Watts=1000,ViaHeader=false,WidthM=2};
            var extra=new RadiatorGroup("G00000000000000000000000000000001",second);
            var heating=RoomHeating.Compose(.7,.1,[new("HK",first),extra]);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ExternalLoad=new(1000,"Synthetic"),Heating=heating};
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35,Fluid=water};
            var copy=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
            var run=new FloorRun("R-01","R",box,new("horizontal",.15,80,0,0,[]),[],[],80,0,0,650,0,25);
            var row=new RoomFloor(copy.Rooms.Single(),new(0,0,0,0,0,0),[run],0);
            var result=row with {HeatingResult=RoomHeatingDesign.Evaluate(copy,row)};
            Near(result.DesignLoadW,1000,1e-8);
            Near(result.EmitterTargetW,1100,1e-8);
            Near(result.FloorTargetW,770,1e-8);
            Near(result.FloorCreditedW,650,1e-8);
            Near(result.RadiatorTargetW,450,1e-8);
            Near(result.RadiatorContributionW,450,1e-8);
            Near(result.CombinedReserveW,150,1e-8);
            Near(result.HeatingResult!.RadiatorAvailableW!.Value,600,1e-8);
            // RAD-002, THM-002: 450 W split 1:2. Both linear curves need 15 K mean
            // excess, hence 25 °C return and 20 K spread at 45 °C supply.
            Near(result.HeatingResult.RadiatorFlowM3S!.Value,5.625e-6,1e-12);
            var duties=result.HeatingResult.Duties;
            Near(duties[0].LoadW!.Value,150,1e-8);
            Near(duties[1].LoadW!.Value,300,1e-8);
            Near(duties[0].FlowM3S!.Value,1.875e-6,1e-12);
            Near(duties[1].FlowM3S!.Value,3.75e-6,1e-12);
            Near(duties[1].DropPa!.Value,14.0625,1e-8);
            Near(RadiatorChoices.Required(result,extra.Id),250,1e-8);
            var options=RadiatorChoices.Options(copy,room,"Synthetic",1,250,true).ToArray();
            Check(options.Length==1 && options[0].Input.Product=="Synthetic B");
            var branches=TwoPipe.Branches(new(copy,[result],null,null){DesignAttempted=true});
            Check(branches.Single(b=>b.Id=="R-HK01").Header=="HK");
            var b=branches.Single(b=>b.Id=="R-"+extra.Id+"01");
            Check(b.Header==null && b.Layout!.WidthM==2);
            Near(b.Watts,300,1e-8);
            Near(b.ReturnC!.Value,25,1e-8);
            var lower=RoomHeatingDesign.Evaluate(copy with {FlowC=35,ReturnC=25},row);
            Near(lower.RadiatorAvailableW!.Value,300,1e-8);
            Near(lower.UnmetW,150,1e-8);
            Near(lower.Duties[0].RequestedW!.Value,150,1e-8);
            Near(lower.Duties[1].RequestedW!.Value,300,1e-8);
            Near(lower.RadiatorDutyW!.Value,300,1e-8);
            Near(lower.RadiatorExcessW!.Value,0,1e-8);
            var partial=RoomHeating.Compose(.7,.15,[extra with {Input=second with {Minimum=null}},new("HK",first)]);
            var draft=RoomHeatingDesign.Evaluate(copy,row with {Input=room with {Heating=partial}});
            Near(draft.RadiatorAvailableW!.Value,200,1e-8);
            Near(draft.UnmetW,300,1e-8);
            Check(draft.Duties.Length==2 && draft.Duties[1].CapacityW==null);
            try {RoomHeating.Compose(.7,.1,[extra,extra]);throw new Exception("Duplicate ID accepted.");}
            catch(InvalidDataException){}
        });

        Test("RAD-06 Supply and return each affect floor and radiator screening at fixed pitch", () =>
        {
            var box=new PlanBox(0,0,3,2);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ExternalLoad=new(1200,"Synthetic"),Heating=new(.7,new("Panel","Synthetic",1000,50,1,1,60))};
            var input=PanelStudy(BuildingFloor.Empty("Synthetic") with {Rooms=[room],PitchM=[.2]},true,.2);
            RoomFloor Study(double supply,double ret)=>BuildingFloor.Calculate(input with {FlowC=supply,ReturnC=ret}).Rooms.Single();
            var initial=Study(35,30);
            var lowerSupply=Study(33,30);
            var lowerReturn=Study(35,28);
            Check(initial.AvailableW>0 && lowerReturn.AvailableW>0 && lowerSupply.AvailableW>0);
            Near(initial.HeatingResult!.RadiatorAvailableW!.Value,250,1e-8);
            foreach(var item in new[]{lowerSupply,lowerReturn})
            {
                Near(item.HeatingResult!.RadiatorAvailableW!.Value,230,1e-8);
                double lm=item==lowerSupply?3/Math.Log(13d/10):7/Math.Log(15d/8);
                Near(item.AvailableW/initial.AvailableW,lm/(5/Math.Log(1.5)),1e-8);
                Check(item.RadiatorTargetW>initial.RadiatorTargetW);
            }
            Check(lowerSupply.Runs.Sum(x=>x.DesignFlowM3S)>lowerReturn.Runs.Sum(x=>x.DesignFlowM3S));
        });

        Test("RAD-04 Mixed emission credits each watt of design load once", () =>
        {
            var input=BuildingFloor.Empty("Reference");
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center) {
                ExternalLoad=new(800,"Reference room load"),
                Heating=new(.5,new("Test","Synthetic curve",1200,50,1,10,60))
            };
            input=input with {Rooms=[room],FlowC=45,ReturnC=35};
            var planned=BuildingFloor.Calculate(input).Rooms.Single();
            var result=planned.HeatingResult!;
            Near(result.FloorTargetW,400,1e-8);
            Near(result.RadiatorAvailableW!.Value,480,1e-8);
            Near(result.FloorCreditedW+result.RadiatorTargetW,800,1e-8);
            Check(result.FloorCreditedW<=400 && result.RadiatorDropPa==null);
            var invalid=BuildingFloor.Calculate(input with {FlowC=30,ReturnC=25},false).Rooms.Single();
            Check(invalid.HeatingResult?.RadiatorAvailableW==null);
        });
    }
}
