using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;
using System.Xml.Linq;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void BuildingNetworkChecks(Action<string,Action> Test, Fluid water)
    {
        Test("BIM-10 LOAD-001 BIM import retains evidence and proposes one unambiguous glazed wall", () =>
        {
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center);
            var part=new ModelPart("wall","a","Wall","t","b","Synthetic");
            var wall=new ModelEdge("R",new(0,0),new(4,0),part,true,.2);
            var inventory=new ModelEnvelope("L",[wall],[],[new ModelPart("window","c","Window","w","d","Window"){ParentWallId="wall"}])
            {
                Constructions=[new("wall","t","Synthetic",.25,[new("m","Layer","r",.2,.05)],null),
                    new("window","w","Window",1.3,[],new(OpeningKind.Window,new(2,0),2,1,1))]
            };
            var input=ModelEnvelopeAnalysis.Attach(BuildingFloor.Empty("Synthetic") with {Rooms=[room],SourceDocument="model"},inventory);
            var proposed=BuildingImport.Propose(input).Candidate;
            Check(input.Plan!.Openings.Length==0 && proposed.Plan!.Openings.Single().OffsetM==1);
            Near(ModelEnvelopeAnalysis.Analyze(proposed)["R"].ExteriorConductanceWK,10*.25+2*1.3,1e-8);
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(proposed,EntryPoint.Json));
            BuildingReview.MatchSnapshot(input,saved);
            var prior=saved with {ReviewedModelAssumptions=true,EnvelopeSource=inventory with {Constructions=null}};
            var upgraded=BuildingReview.UpgradeEvidence(input,prior);
            Check(!upgraded.ReviewedModelAssumptions && upgraded.EnvelopeSource!.Constructions!.Length==2);
            BuildingReview.MatchSnapshot(input,upgraded);
            try {BuildingReview.MatchSnapshot(input,saved with {EnvelopeSource=inventory with {Constructions=[]}});}
            catch(InvalidDataException){return;}
            throw new Exception("Stale layer evidence accepted.");
        });

        Test("HYD-09 RAD-05 symmetric two-pipe header has analytical flow, pressure and energy", () =>
        {
            // Synthetic constant fluid, 2 x 200 W, 10 K. All pipes laminar, 1 m per leg.
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
            {
                Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,1e12)){Layout=new(2,true,1,.6,.1)},
                ExternalLoad=new(400,"Synthetic")
            };
            const double flow=5e-6;
            double laminar=128*.001/(Math.PI*Math.Pow(.02,4));
            double head=1e12*1e-10 + 2*laminar*(2*flow+flow) + 1e12*flow*flow + 1000;
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35,Fluid=water,
                Distribution=new("Synthetic",head,0,1e12,500,.001,.02,0,0,0,0,[new("A",.09),new("B",.18)],[])};
            var copy=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
            var design=BuildingFloor.Calculate(copy);
            Near(design.Rooms.Single().HeatingResult!.RadiatorDropPa!.Value,25,1e-8);
            var pairs=TwoPipe.Branches(design).ToDictionary(b=>b.Id,b=>new LeadPair(1,1));
            try{TwoPipe.Compile(design,pairs);throw new Exception("Missing header accepted");}
            catch(InvalidDataException){}
            pairs.Add("HK",new(1,1));
            var network=TwoPipe.Compile(design,pairs);
            var solved=TwoPipe.Solve(network);
            Check(solved.Exhaustive && solved.Balance.Status==Status.FEASIBLE && solved.Heat.Status==Status.FEASIBLE);
            foreach(var valve in solved.Network.Links.OfType<Valve>())Check(valve.Selected=="B");
            Near(solved.Balance.Result.Links.Single(l=>l.Id=="HK-in").FlowM3S,2*flow,1e-12);
            Near(solved.Heat.Links.Single(l=>l.Id=="plant").HeatAddedW,400,1e-6);
            Check(solved.Balance.Result.MaxMassResidualKgS<=NetworkSolver.MassToleranceKgS);
            var large=network with {Links=network.Links.Select(l=>l is Valve v?v with {
                Settings=[..v.Settings,..Enumerable.Range(1,64).Select(i=>new Setting("C"+i,.01+i*.001))]}:l).ToArray()};
            var local=TwoPipe.Solve(large);
            Check(!local.Exhaustive && local.Balance.Status==Status.FEASIBLE);
            Check(local.Balance.Baseline!.Links.Where(x=>x.Setting!=null).All(x=>x.Setting=="A"));
            Check(local.Balance.Baseline.MaxRelativeError>local.Balance.Result.MaxRelativeError);
            var insufficient=network with {Links=network.Links.Select(l=>l is Source s?s with {CapacityW=300}:l).ToArray()};
            Check(TwoPipe.Solve(insufficient).Heat.Status==Status.INFEASIBLE);
        });

        Test("HYD-10 Saved per-storey leads, thermal checks and prescribed branch targets", () =>
        {
            // Synthetic 200 W at 10 K, rho=1000 kg/m³, cp=4000 J/(kg K). Q=5e-6 m³/s.
            // Two 1 m laminar legs, 25 Pa each for source and load, Kv=.18 costs 1000 Pa.
            const double flow=5e-6;
            double head=1050+2*128*.001*flow/(Math.PI*Math.Pow(.02,4));
            var area=new PlanBox(0,0,3,2);
            var room=new FloorRoom("R","Room",[area],[],[],20,3,0,"Tile",.01,29,area.Center)
            {
                Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,1e12)){Layout=new(1,false,1,.6,.1)},
                ExternalLoad=new(200,"Synthetic")
            };
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35,Fluid=water};
            var missing=BuildingFloor.Calculate(input);
            Check(missing.Network==null && missing.CalculationState=="HydraulicsPending");
            input=input with {Distribution=new("Synthetic",head,0,1e12,500,.001,.02,0,0,0,0,[new("A",.09),new("B",.18)],[]),
                DistributionLeads=[new("U","R-HK01",8,8)]};
            Check(BuildingFloor.Calculate(input).DistributionIssue!.Contains("R-HK01"));
            input=input with {DistributionLeads=[..input.DistributionLeads,new("EG","R-HK01",1,1)]};
            var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
            var design=BuildingFloor.Calculate(replay);
            var study=design.DistributionStudy!;
            Near(study.Balance.Result.Links.Single(x=>x.Id=="pump").FlowM3S,flow,1e-12);
            Near(study.Heat.Links.Single(x=>x.Id=="R-HK01-load").OutletK,308.15,1e-6);
            Check(study.Balance.Status==Status.FEASIBLE && study.Balance.Result.Links.Single(x=>x.Setting!=null).Setting=="B");
            Check(replay.Distribution!.RadiatorSettings.First().Name=="A" && study.Balance.Baseline!.MaxRelativeError>.4);
            var rejected=BuildingFloor.Calculate(input with {DistributionLeads=[..input.DistributionLeads,input.DistributionLeads.Last()]});
            Check(rejected.Network==null && rejected.DistributionIssue!.Contains("Doppelte"));
            var cold=BuildingFloor.Calculate(input with {Distribution=input.Distribution! with {ShutoffPa=50}});
            Check(cold.DistributionStudy!.Heat.Diagnostics.Any(d=>d.Code=="thermal.receiver"));
            Check(cold.CalculationState=="HydraulicsReview");
        });

        Test("VIS-07 HYD-010 Critical branch, header sum, signed pressure trace, thermal inspection and replay", () =>
        {
            // Each branch requires 200 W at 10 K. Source and shared pipes see twice the branch flow.
            const double q=5e-6;
            double laminar=128*.001/(Math.PI*Math.Pow(.02,4));
            double common=100+2*laminar*(2*q);
            double high=common+2*laminar*q+1000+50;
            var area=new PlanBox(0,0,3,2);
            FloorRoom Fixture(string id,double x,double resistance)=>new(id,id,[area with {X=x}],[],[],20,3,0,"Tile",.01,29,new(x,1))
            {
                Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,resistance)){Layout=new(1,true,1,.6,.1)},
                ExternalLoad=new(200,"Synthetic")
            };
            var input=BuildingFloor.Empty("Synthetic") with {
                Rooms=[Fixture("A",0,1e12),Fixture("B",4,2e12)],FlowC=45,ReturnC=35,Fluid=water,
                Distribution=new("Synthetic",high+1,1e10,1e12,500,.05,.02,0,0,0,0,[new("A",.09),new("B",.18)],[]),
                DistributionLeads=[new("EG","HK",1,1),new("EG","A-HK01",1,1),new("EG","B-HK01",1,1)]};
            var design=BuildingFloor.Calculate(input);
            var graph=new BuildingGraph(design);
            var budget=graph.Budget;
            Check(budget.Critical.BranchId=="B-HK01");
            Near(budget.Critical.RequiredPa,high,1e-8);
            Near(budget.Paths.Single(p=>p.RoomId=="A").RequiredPa,high-25,1e-8);
            Near(budget.Segments.Single(s=>s.Id=="HK-out").FlowM3S,2*q,1e-14);
            Near(budget.PumpGainPa,high,1e-8);
            var diagram=new BuildingDiagram(graph);
            Check(diagram.Items.Select(x=>x.Id).Distinct().Count()==graph.Network.Nodes.Length+graph.Network.Links.Length);
            var svg=XElement.Parse(diagram.Svg(graph.After));
            Check(svg.Descendants().Count(e=>e.Attribute("data-id")!=null)==diagram.Items.Count);
            foreach(var state in new[]{graph.After,graph.Before!})
            {
                var pressures=state.Solution.Nodes.ToDictionary(n=>n.Id,n=>n.PressurePa);
                foreach(var path in budget.Paths)
                {
                    Near(path.Edges.Sum(id=>state.Solution.Links.Single(x=>x.Id==id).DropPa),0,1e-5);
                    foreach(var id in path.Edges)
                    {
                        var e=graph.Network.Links.Single(x=>x.Id==id);
                        Near(pressures[e.From]-pressures[e.To],state.Solution.Links.Single(x=>x.Id==id).DropPa,1e-5);
                    }
                }
                foreach(var item in diagram.Items)
                {
                    var detail=state.Details[item.Id];
                    Check(detail.Rules.Length>0 && detail.Formula.Length>0 && detail.Value.Length>0 && detail.Inputs.Length>0);
                }
                var header=state.Heat.Links.Single(x=>x.Id=="HK-out");
                double total=state.Solution.Links.Single(x=>x.Id=="HK-out").FlowM3S;
                var imposed=Thermal.Evaluate(graph.Network,state.Solution);
                Near(imposed.Links.Single(x=>x.Id=="HK-out").InletK,318.15-400/(4000000*total),1e-6);
                // At each solved q, P = 10 (25 - P/(2 rho cp q)). Mix by total water capacity rate.
                double predicted=state.Solution.Links.Where(x=>x.Id.EndsWith("-load",StringComparison.Ordinal))
                    .Sum(x=>250/(1+5/(4000000*x.FlowM3S)));
                Near(header.InletK,318.15-predicted/(4000000*total),1e-6);
            }
            Check(graph.Before!.Details["A-HK01-valve"].Inputs.Any(x=>x.Contains("Stufe A ·")));
            Check(graph.After.Details["A-HK01-valve"].Inputs.Any(x=>x.Contains("Stufe B ·")));
            var reversed=new BuildingGraph(BuildingFloor.Calculate(input with {Rooms=input.Rooms.Reverse().ToArray()}));
            Check(reversed.Budget.Critical.BranchId==budget.Critical.BranchId);
        });

        Test("HYD-09 Direct radiator and FBH header retain distinct demands, branches and source limits", () =>
        {
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
            {
                Heating=new(.5,new("Demo","Synthetic",3000,50,1,1,60,1e12)){Layout=new(1,false,1,.6,.1)},
                ExternalLoad=new(1200,"Synthetic")
            };
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],Fluid=water,
                Distribution=new("Synthetic",16000,1e10,1e10,2000,.1,.02,0,0,0,1e10,[new("A",1)],[new("B",1)])};
            var design=BuildingFloor.Calculate(PanelStudy(input,false));
            var branches=TwoPipe.Branches(design);
            Check(branches.Any(b=>b.Header=="FBH") && branches.Any(b=>b.Header==null && b.Radiator!=null));
            var lengths=branches.ToDictionary(b=>b.Id,b=>new LeadPair(1,1));
            lengths.Add("FBH",new(2,2));
            var network=TwoPipe.Compile(design,lengths);
            var solved=TwoPipe.Solve(network);
            var flows=solved.Balance.Result.Links.ToDictionary(f=>f.Id);
            Near(flows["plant"].FlowM3S,flows["FBH-in"].FlowM3S+flows["R-HK01-load"].FlowM3S,1e-12);
            Near(flows["FBH-in"].FlowM3S,flows["FBH-out"].FlowM3S,1e-12);
            foreach(var branch in branches.Where(b=>b.Circuit!=null))
                Near(flows[branch.Id+"-load"].TargetM3S!.Value,branch.Circuit!.DesignFlowM3S,1e-12);
            Check(solved.Balance.Status==Status.INFEASIBLE);
        });
    }
}
