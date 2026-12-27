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
