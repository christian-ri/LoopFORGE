using LoopForge.Core;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void SurfacePhysicsChecks(Action<string,Action> Test, Fluid water, Pipe pipe)
    {
        Test("UFH-09 Coupled modes match analytical logarithms, enthalpy and laminar pressure", () =>
        {
            var curve = new SurfaceCharacteristic("Synthetic analytical fixture", "Test assembly",
                .2, .02, .024, .01, 10, 20, 1, 2, 30);
            var tube = pipe with { LengthM = 30, LocalK = 3 };
            const double area = 2, series = 2e11;
            var input = new SurfaceCircuitInput(curve, area, 310, 290, 280, .5, "Synthetic boundary", tube, water)
                { SeriesResistancePaS2M6 = series };
            double upward = area * 20 / Math.Log(2);
            double downward = area / .5 * 10 / Math.Log(1.5);
            double mass = (upward + downward) / 40000;
            double q = mass / 1000;
            double velocity = q / (Math.PI * .01 * .01);
            double tubeDrop = 128 * .001 * 30 * q / (Math.PI * Math.Pow(.02, 4)) + 3 * 500 * velocity * velocity;
            foreach (var (mode, value) in new (SurfaceCircuitMode, double)[]
            {
                (SurfaceCircuitMode.ReturnTemperature, 300),
                (SurfaceCircuitMode.SupplyVolumeFlow, q),
                (SurfaceCircuitMode.TargetUsefulPower, upward),
                (SurfaceCircuitMode.AvailablePressure, tubeDrop + series * q * q)
            })
            {
                var result = SurfaceCircuit.Solve(input, mode, value);
                Near(result.Water.ReturnK, 300, 2e-6);
                Near(result.Water.UsefulW, upward, 1e-5);
                Near(result.Water.DownwardW, downward, 1e-5);
                Near(result.Water.MassFlowKgS, mass, 1e-9);
                Near(result.Water.EnergyResidualW, 0, 5e-6);
                Near(result.Pipe.DropPa, tubeDrop, 2e-5);
                Near(result.SeriesDropPa, series * q * q, 1e-5);
                Near(result.Pipe.Reynolds, 1000 * velocity * .02 / .001, 1e-4);
            }
            var variable = input with { Properties = new("Synthetic fluid fixture", 0,
                [new(300, 0, new(1010, .001, 3800)), new(305, 0, new(1000, .0009, 4000)),
                 new(310, 0, new(990, .0008, 4400))]) };
            var temperature = SurfaceCircuit.Solve(variable, SurfaceCircuitMode.ReturnTemperature, 300);
            double variableMass = (upward + downward) / 40500;
            Near(temperature.Water.MassFlowKgS, variableMass, 1e-12);
            Near(temperature.SupplyFlowM3S, variableMass / 990, 1e-12);
            Near(temperature.MeanFlowM3S, variableMass / 1000, 1e-12);
            var flow = SurfaceCircuit.Solve(variable, SurfaceCircuitMode.SupplyVolumeFlow, variableMass / 990);
            Near(flow.Water.ReturnK, 300, 1e-7);
            Reject("surface.head-fluid", () => SurfaceCircuit.Solve(variable, SurfaceCircuitMode.AvailablePressure, 100));
            Reject("surface.target", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.TargetUsefulPower, 500));
            Reject("surface.target", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.AvailablePressure, 1e-6));
            Reject("surface.range", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 290));
            Reject("surface.range", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 310));
            Reject("surface.range", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 311));
            Reject("surface.boundary", () => SurfaceCircuit.Solve(input with { Pipe = tube with { DiameterM = .03 } },
                SurfaceCircuitMode.ReturnTemperature, 300));
            var nearIsothermal = SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 309.99999);
            Near(nearIsothermal.Water.ExcessK, 19.999995, 1e-10);
        });

        Test("UFH-17 Target useful heat determines per-loop return, flow and radiation", () =>
        {
            // UFH-001..006, THM-001/002. 40/30/20 gives 10/ln(2) K excess.
            var box=new PlanBox(0,0,4,3);
            double upward=48*10/Math.Log(2);
            var room=new FloorRoom("R","Room",[box],[new(0,0,2,3),new(2,0,2,3)],[],20,2.5,0,"Tile",.01,33,box.Center)
                {ExternalLoad=new(upward,"Synthetic")};
            var input=PanelStudy(BuildingFloor.Empty("Synthetic") with {Rooms=[room],Fluid=water,FlowC=40,ReturnC=34},false);
            var result=BuildingFloor.Calculate(input);
            var runs=result.Rooms.Single().Runs;
            Check(runs.Length==2);
            foreach(var run in runs)
            {
                double down=6*10/Math.Log(32d/22);
                var report=run.SurfaceCalculation!;
                Check(report.Case.Mode==SurfaceCircuitMode.TargetUsefulPower);
                Near(report.Point.Water.ReturnK,303.15,1e-6);
                Near(run.UsefulW,upward/2,1e-5);
                Near(run.DownW,down,1e-5);
                Near(run.DesignFlowM3S,(upward/2+down)/40000000,1e-11);
                Near(report.Point.Water.EnergyResidualW,0,1e-9);
                Near(run.SurfaceC,Math.Pow(Math.Pow(293.15,4)+upward/12/5.670374419e-8,.25)-273.15,1e-6);
            }
            Check(TwoPipe.Branches(result).All(branch=>Math.Abs(branch.ReturnC!.Value-30)<1e-6));
            var exchange=new FloorExchange("Synthetic convection test",4,0,293.15);
            Near(exchange.MeanSurfaceK(20,293.15,300)!.Value,298.15,1e-9);
            Check(exchange.MeanSurfaceK(20,293.15,298)==null);
            var missing=BuildingFloor.Calculate(input with {Rooms=[room]}).Rooms.Single();
            Check(missing.Runs.Length==0 && missing.RoutingIssue!=null);
            var impossible=input.Rooms[0] with {ExternalLoad=new(2000,"Synthetic")};
            Check(BuildingFloor.Calculate(input with {Rooms=[impossible]}).Rooms.Single().Runs.Length==0);
        });

        Test("UFH-18 Replace only heated slab overlap and transfer downward heat exactly once", () =>
        {
            // 6 of 12 m² heated over a room 4 K colder, U=0.5. Replace 12 W on each side.
            var box=new PlanBox(0,0,4,3);
            var lower=new FloorRoom("L","Lower",[box],[],[],18,2.5,1,"Tile",.01,29,box.Center){Heating=new(0,null)};
            var upper=PanelRoom(lower with {Id="U",Name="Upper",Heating=null,SetpointC=22,
                HeatingAreas=[new(0,0,2,3)]});
            var layout=BuildingLayout.Default();
            var top=new BuildingStorey("T","Top",StoreyKind.Upper,2.5,2.5) {
                CircuitBoundary=PathBelow(18,2),Draft=new([upper],[],null,box.Center,null)};
            var project=BuildingFloor.Empty("Synthetic") with {Rooms=[lower],InterstoreyU=.5,
                Layout=layout with {Levels=[..layout.Levels,top]}};
            var loads=BuildingHeatLoad.Calculate(project);
            var upstairs=BuildingFloor.DesignStorey(loads,"T").Rooms.Single();
            var downstairs=BuildingFloor.DesignStorey(loads,BuildingLayout.GroundId).Rooms.Single();
            Near(upstairs.Loss.AdjacentW,24,1e-9);
            Near(upstairs.FloorLossCreditW,12,1e-9);
            Near(upstairs.RoomDemandW,upstairs.DesignLoadW-12,1e-9);
            var incoming=downstairs.FromAbove.Single();
            Near(incoming.AreaM2,6,1e-9);
            Near(incoming.DownwardW,15/Math.Log(17d/12),1e-8);
            Near(downstairs.RoomDemandW,downstairs.DesignLoadW+12-incoming.DownwardW,1e-8);
            // At a resolved downward flux of 8 W/m² replace the original 12 W with exactly 48 W.
            var coupled=downstairs with {NetworkLevel="EG"};
            var flux=new Dictionary<string,double>{{"1_T."+incoming.Circuit,8}};
            var delivery=TemperatureOperatingPoint.AtFlow(coupled,flux,0);
            Near(delivery.TargetW,downstairs.DesignLoadW-36,1e-8);
            Check(TemperatureOperatingPoint.AtFlow(coupled with {Input=lower with {ExternalLoad=new(200,"Synthetic")}},flux,0).TargetW==200);
            Near(upstairs.RoomDemandW+downstairs.RoomDemandW+incoming.DownwardW,
                upstairs.DesignLoadW+downstairs.DesignLoadW,1e-8);
        });

        Test("UFH-10 Building persists characteristic and rejects a mismatched cover without fallback", () =>
        {
            var baseline = Read<FloorBuilding>("bungalow.floor");
            var room = baseline.Rooms.First(r => r.Name.Contains("Bad", StringComparison.Ordinal));
            var curve = new SurfaceCharacteristic("Synthetic regression", "Test assembly", .15, .012, .016,
                room.FinishM2KW, 10, 40, 1, 1, 40);
            var layout = BuildingLayout.Default();
            layout = layout with { Levels = [layout.Levels[0] with { CircuitBoundary = PathBelow() }] };
            var building = baseline with { Layout = layout, Rooms = baseline.Rooms.Select(r =>
                r.Id == room.Id ? PanelRoom(r) with { SurfaceCharacteristics = [curve] } : r).ToArray() };
            var before = EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(building, EntryPoint.Json));
            var design = BuildingFloor.DesignStorey(BuildingHeatLoad.Calculate(before), BuildingLayout.GroundId);
            var runs = design.Rooms.Single(r => r.Input.Id == room.Id).Runs;
            Check(runs.Length > 0);
            foreach (var run in runs)
            {
                var report = run.SurfaceCalculation!;
                Check(report.Case.Input.Characteristic == curve && report.Case.Input.Pipe.Id == run.Id);
                double supply = building.FlowC - room.SetpointC, outlet = building.ReturnC - room.SetpointC;
                Near(run.UsefulW, run.Panel.Area * 4 * (supply - outlet) / Math.Log(supply / outlet), 1e-7);
                var actual = design.Hydraulics!.Links.Single(l => l.Id == run.Id + "-load");
                Near(actual.TargetM3S!.Value, run.DesignFlowM3S, 1e-12);
            }
            var mismatch = before with { Rooms = before.Rooms.Select(r => r.Id == room.Id ? r with
                { FinishM2KW = curve.CoverM2KW + .01 } : r).ToArray() };
            var rejected = BuildingFloor.DesignStorey(BuildingHeatLoad.Calculate(mismatch), BuildingLayout.GroundId)
                .Rooms.Single(r => r.Input.Id == room.Id);
            Check(rejected.Runs.Length == 0 && rejected.UnroutedM2 > 0 && rejected.RoutingIssue != null);
        });
    }
}
