using LoopForge.Core;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void PlantCases(Action<string,Action> Test)
    {
        Network FixturePlant(double pressure=2100,double load=400)=>new(1,"Test","synthetic",new(1000,.001,4000),"return",
            [new("return",0),new("feed",0),new("supply",0),new("a",0)],
            [new Source("generator","return","feed",1e12,323.15,1000),new Pump("primary","feed","supply",pressure,0),
            new Valve("v","supply","a","A",[new("A",.36),new("B",.18)]),
            new Emitter("e","a","return",1e13,new(load,10))]);
        Test("HYD-007 constant pressure budget and discrete stage, half-speed duty",()=>{
            var section=new ControlSection("v",["v","e"],2000,"synthetic",.000009);
            var request=new PlantRequest("synthetic",[],[section],[new("half",new(){{"e",.5}},new(){{"primary",.5}},new())]);
            var report=PlantDuty.Evaluate(FixturePlant(),request);
            // 400 W/(4000 J/kg K * 10 K) = 0.01 kg/s. Valve at 0.036 m³/h has 0.01 bar loss.
            var b=report.Budgets.Single();
            Near(b.DesignAuthority!.Value,.5,1e-10);
            Near(b.ResidualPa,0,1e-8);
            Near(b.MeasuredDeviationM3S!.Value,-1e-6,1e-12);
            Near(report.Design.Solution.Links.First().FlowM3S,1e-5,1e-12);
            Near(report.Partial.Single().Solution.Links.First().FlowM3S,5e-6,1e-12);
            Near(report.Partial.Single().Heat.Links.Single(l=>l.Id=="generator").HeatAddedW,200,1e-8);
            var failed=PlantDuty.Evaluate(FixturePlant(),request with {Controls=[section with {AvailablePa=900}]});
            Check(failed.Status==Status.INFEASIBLE&&failed.Budgets.Single().DesignAuthority==null);
            Reject("plant.input",()=>PlantDuty.Budget(FixturePlant(),section with {Path=["e","v"]}));
        });
        Test("FLU-001 piecewise heat capacity integration and liquid limits",()=>{
            var table=new LiquidTable("Synthetic", "mass",100000,300,280,340,true,
                new("synthetic",0,[new(280,0,new(1000,.001,3800)),new(300,0,new(1000,.001,4200)),
                    new(340,0,new(1000,.001,4200))]));
            Near(table.DeltaHJKg(280,340),248000,1e-8);
            Near(table.DeltaHJKg(340,280),-248000,1e-8);
            Reject("fluid.envelope",()=>table.At(341));
            Reject("fluid.envelope",()=>(table with {LinearInterpolation=false}).At(310));
        });
        Test("PLANT-002 supplied speed fits replace affinity exactly once and enforce equipment bounds",()=>{
            var network=FixturePlant();
            var date=new DateOnly(2026,1,1);
            var meta=new Qualification(new string('F',64),"1",date,date,"synthetic",true,false,"test","fixture",
                "SI;Kv=m3/h",DataOrigin.Synthetic);
            var table=new LiquidTable("Synthetic","volume",100000,300,280,340,true,
                new("synthetic",0,[new(280,0,network.Fluid),new(340,0,network.Fluid)]));
            var controls=new LocalControls(meta,table,
                [new("primary","Pump","P","1",0,.001,0,2500,280,340),
                 new("v","Valve","V","1",0,.001,0,2000,280,340),
                 new("generator","Source","G","1",0,.001,0,500,280,340)],
                [new("primary",1,2100,0,.7),new("primary",.5,756,0,.42)],[new("v",[new("A",.36)])]);
            var request=new PlantRequest("test",[],[],[new("trial",new(){{"e",.6}},new(){{"primary",.5}},new())]);
            var study=PlantDuty.Evaluate(network,request,controls,date);
            // 756/2100 = .36, hence flow .6 of nominal even though the supplied speed is .5.
            Near(study.Partial.Single().PumpInputW["primary"],.0108,1e-9);
            Near(study.Design.PumpInputW["primary"],.03,1e-9);
            Reject("controls.evidence",()=>PlantDuty.Evaluate(network,request,controls,date.AddDays(1)));
            Reject("controls.evidence",()=>PlantDuty.Evaluate(network,request,controls with {Qualification=meta with {Revoked=true}},date));
            Reject("controls.speed",()=>PlantDuty.Evaluate(network,request,controls with {Curves=[controls.Curves[0]]},date));
            var limited=controls with {Devices=controls.Devices.Select(d=>d.Id=="primary"?d with {MaxDropPa=2000}:d).ToArray()};
            var problem=PlantDuty.Evaluate(network,request,limited,date);
            Near(problem.Design.Violations.Single().Difference,100,1e-7);
        });
        Test("HYD-07 hydraulic short circuit respects the permitted bypass and signed flow",()=>{
            var plant=FixturePlant(2400);
            // Branch and bypass each have R=2e13. At 10 ml/s each, 2000 Pa across both and 400 Pa in the common source.
            var bypass=new Valve("bypass","return","supply","A",[new("A",.36/Math.Sqrt(2))]);
            var n=plant with {Links=[..plant.Links,bypass]};
            var d=new DateOnly(2026,1,1);
            PlantPoint Run(double maximum)=>PlantDuty.Evaluate(n,new("test",[],[],[],new(d,Rules:
                new("P","test",d,d,"fixture","test",[new("primary","bypassM3S",0,maximum,"project","fixture")])))).Design;
            var violation=Run(.000009).Violations.Single();
            Near(violation.Actual,.00001,1e-12);
            Near(violation.Difference,.000001,1e-12);
            Check(Run(.000011).Violations.Length==0);
            var zero=NetworkSolver.Solve(plant);
            Near(BypassReview.ReturningM3S(plant,plant.Links.OfType<Pump>().Single(),zero.Links.ToDictionary(f=>f.Id)),0,1e-12);
        });
        Test("HYD-07 project and control limits retain values and support inclusive boundaries",()=>{
            var n=Read<Network>("two-pipe");
            var point=NetworkSolver.Solve(n);
            var supply=point.Links.Single(l=>l.Id=="S-01");
            var source=point.Links.Single(l=>l.Id=="H-01");
            var preset=n.Links.OfType<Valve>().Single(v=>v.Id=="V-11");
            var kv=preset.Settings.Single(s=>s.Name==preset.Selected).KvM3H;
            var date=new DateOnly(2026,1,1);
            foreach(var (id,name,value) in new[]{("S-01","velocityMS",Math.Abs(supply.VelocityMS!.Value)),
                ("S-01","gradientPaM",Math.Abs(supply.DropPa)/6),("H-01","flowM3S",source.FlowM3S),
                ("V-11","valveKvM3H",kv),("P-01","speedRatio",1d)})
            {
                Violation[] Inspect(double? min,double? max)=>Review.Inspect(
                    new(n,new(Status.REVIEW_REQUIRED,null,point,1,[]),Thermal.Evaluate(n,point),[],1),
                    new(date,Rules:new("R","test",date,date,"fixture","test",[new(id,name,min,max,"project","fixture")])),null).Violations;
                Check(Inspect(value,value).Length==0);
                Near(Inspect(value*1.1,null).Single().Difference,value*.1,1e-10);
                Near(Inspect(null,value*.9).Single().Difference,value*.1,1e-10);
            }
        });
        Test("HYD-009 A riser takes a complete branch and rejects crossed collectors",()=>{
            var n=FixturePlant();
            var two=n with {Nodes=[..n.Nodes,new("b",0)],Links=[..n.Links,
                new Valve("v2","supply","b","A",[new("A",.36)]),new Emitter("e2","b","return",1e13,new(400,10))]};
            var riser=new Riser("riser",[new("v","e")],1,1,.04,0,0,0);
            var connected=PlantDuty.Connect(two,[riser]);
            // Branch a moves as a pair, branch b stays on the original pressure boundary.
            Check(connected.Links.Single(l=>l.Id=="v").From=="riser-s"&&connected.Links.Single(l=>l.Id=="e").To=="riser-r");
            Check(connected.Links.Single(l=>l.Id=="v2").From=="supply"&&connected.Links.Single(l=>l.Id=="e2").To=="return");
            Reject("plant.input",()=>PlantDuty.Connect(two,[riser with {Feeds=[new("v","e2")]}]));
            var bridge=two with {Links=[..two.Links,new Pipe("tie","a","b",1,.02,0,0)]};
            Reject("plant.input",()=>PlantDuty.Connect(bridge,[riser]));
        });
        Test("PLANT-003 secondary pump recirculates three quarters at 35 C",()=>{
            // Hot 10 ml/s at 50 C, return 30 ml/s at 30 C. Both mixing valves drop 1000 Pa.
            // Two 1 m laminar pipes plus 100 Pa source loss. Secondary duty 32 kPa + 1 kPa bypass.
            double pressure=100+2*128*.001*1e-5/(Math.PI*Math.Pow(.04,4));
            var g=new Riser("riser",[new("v","e")],1,1,.04,0,0,0,new(33000,0,1,null),
                new([new("H",.36)],[new("R",1.08)],"H","R",308.15,.001));
            var report=PlantDuty.Evaluate(FixturePlant(pressure,800),new("synthetic",[g],[],[]));
            var mixed=report.Design.Mixing.Single();
            Near(mixed.HotFraction!.Value,.25,1e-7);
            Near(mixed.MixedK!.Value,308.15,1e-5);
            Near(report.Design.Heat.EnergyResidualW!.Value,0,1e-6);
            Check(mixed.WithinTolerance);
            Reject("plant.input",()=>PlantDuty.Connect(FixturePlant(),[g with {Pump=null}]));
        });
    }
}
