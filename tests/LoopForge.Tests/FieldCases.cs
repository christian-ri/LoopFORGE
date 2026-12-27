using LoopForge.Core;
namespace LoopForge.Tests;

internal static partial class Program
{
    static void FieldCases(Action<string,Action> Test)
    {
        FloorRun Sample(double supply)
        {
            var path=new Segment[]{new(new(.1,.2),new(.9,.2),0,false)};
            var curve=new SurfaceCharacteristic("test","synthetic",.2,.012,.016,0,10,20,1,1,40);
            var input=new SurfaceCircuitInput(curve,1,supply,290,290,1,"synthetic",new("P","a","b",1,.012,0,0),new(1000,.001,4000));
            var run=new FloorRun("T","R",new(0,0,1,1),new("test",.2,.8,0,0,path),[],[],.8,.00001,0,0,0,0);
            return run with {SurfaceCalculation=new(new(input,SurfaceCircuitMode.ReturnTemperature,300),
                SurfaceCircuit.Solve(input with {SupplyK=310},SurfaceCircuitMode.ReturnTemperature,300))};
        }
        var a=new FieldAssembly("synthetic",1,.05,.05,2,.1,.1,4,4,1,20,100);
        Test("UFH-007 Symmetric slab splits the duty equally and conserves water enthalpy",()=>{
            var field=SurfaceField.Evaluate(Sample(310),a,315,.00001);
            foreach(var mesh in new[]{field.Coarse,field.Fine})
            {
                Near(mesh.LowerW,mesh.UsefulW,1e-5);
                Near(mesh.WaterW,40*(310-mesh.ReturnK),1e-9);
                Near(mesh.ResidualW,0,1e-5);
                Check(mesh.PeakK>mesh.MinimumK&&mesh.PeakK<310&&mesh.MinimumK>=290);
            }
            Check(SurfaceField.Evaluate(Sample(310),a,290,.00001).Status==Status.INFEASIBLE);
            Check(SurfaceField.Evaluate(Sample(310),a with {PeakToleranceK=1e-10},315,.00001).Status==Status.NON_CONVERGED);
        });
        Test("UFH-007 Isothermal field has no net power or axial cooling",()=>{
            var field=SurfaceField.Evaluate(Sample(290),a,295,.00001);
            Near(field.Fine.PeakK,290,1e-8);
            Near(field.Fine.WaterW,0,1e-7);
            Reject("field.inputs",()=>SurfaceField.Evaluate(Sample(310),a,315,0));
        });
    }
}
