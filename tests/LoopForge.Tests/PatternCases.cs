using LoopForge.Core;
using LoopForge.Application;
namespace LoopForge.Tests;

internal static partial class Program
{
    static void PatternCases(Action<string,Action> Test)
    {
        FloorInput Panel(int nx,int ny)=>new(1,"room","synthetic",nx*.20+.001,ny*.20+.001,.09,.08,.2,.2,[.2],
            .012,.02,0,1,100,10,1e6,new(1000,.001,4000));
        Test("GEO-004 double meander rounds twelve grid corners without changing connectivity",()=>{
            var spec=new PatternSpec(CoilPattern.DoubleMeander,.25,.5,"synthetic");
            var loop=CoilPatterns.Layout(Panel(4,4),.2,false,spec)!;
            Near(loop.LengthM,15*.2-12*(.2-Math.PI*.05),1e-10);
            Near(loop.LocalLossK!.Value,3,1e-10);
        });
        Test("GEO-006 Bifilar and hybrid paths stay tangent and export the same ribbon length",()=>{
            foreach(var kind in new[]{CoilPattern.DoubleMeander,CoilPattern.Bifilar,CoilPattern.Hybrid})
            foreach(bool rotate in new[]{false,true})
            foreach(int w in new[]{7,10,13,16,19})
            {
                var panel=Panel(w,14);
                var loop=CoilPatterns.Layout(panel,.2,rotate,new(kind,.1,.4,"synthetic"))!;
                foreach(var (a,b) in loop.Segments.Zip(loop.Segments.Skip(1)))
                {
                    Near(BuildingGeometry.Distance(a.End,b.Start),0,1e-8);
                    var p=a.At(.999999);var q=b.At(.000001);var v=a.End;
                    double dot=(v.X-p.X)*(q.X-v.X)+(v.Y-p.Y)*(q.Y-v.Y);
                    Near(dot/BuildingGeometry.Distance(p,v)/BuildingGeometry.Distance(v,q),1,1e-7);
                }
                var run=new FloorRun("T","R",new(0,0,panel.WidthM,panel.HeightM),loop,[],[],0,0,0,0,0,0);
                var points=BuildingExport.CoilPoints(run);
                Check(points.All(p=>p.X>=.1&&p.X<=panel.WidthM-.1&&-p.Y>=.1&&-p.Y<=panel.HeightM-.1));
                Near(points.Zip(points.Skip(1),(a,b)=>(a-b).Length).Sum(),loop.LengthM,.001*loop.LengthM);
                var symbol=GenericEquipment.Circuit("T",loop.Segments,.012);
                Near(symbol.Loop!.Sum(s=>s.ArcLength()),loop.LengthM,1e-8);
            }
        });
    }
}
