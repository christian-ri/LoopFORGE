using LoopForge.Core;
using LoopForge.Application;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void EquipmentCases(Action<string,Action> Test)
    {
        Test("BIM-G1 Separate supply devices mate without a hidden pipe length",()=>{
            var library=GenericEquipment.Gallery();
            Check(library.Length==6 && library.DistinctBy(s=>s.TypeId).Count()==6);
            var (source,pump,y,z)=GenericEquipment.Plant([("A",.02),("B",.012)],.02);
            var outlet=source.Ports.Single(p=>p.Supply);
            var inlet=pump.Ports.Single(p=>p.Down);
            Near(outlet.Z+.01,z+inlet.Z-.01,1e-12);
            Near(outlet.Y,y+inlet.Y,1e-12);
            Check(source.Ports.Count(p=>!p.Supply)==2 && pump.Ports.All(p=>p.Supply));
            foreach(var port in pump.Ports.Where(p=>!p.Down))
            {
                var valve=GenericEquipment.Valve(port.Key,port.BoreM);
                Check(valve.Ports.Count(p=>p.Down)==1&&valve.Ports.All(p=>p.Supply&&p.BoreM==port.BoreM));
            }
        });
        Test("BIM-G1 GEO-004 Lab model has both emitters and full vertical transitions",()=>{
            var project=EquipmentFixture.Mixed("test","storey");
            var design=BuildingCalculation.Design(BuildingCalculation.Calculate(project),null);
            var branches=TwoPipe.Branches(design);
            Check(branches.Any(b=>b.Radiator!=null)&&branches.Any(b=>b.Circuit!=null));
            foreach(var run in branches.Select(b=>b.Circuit).OfType<FloorRun>())
            {
                var symbol=GenericEquipment.Circuit(run.Id,run.Coil.Segments,.012);
                foreach(var port in symbol.Ports)
                {
                    var feed=GenericEquipment.Feed(run,port.Supply,project.LeadDepthM).ToArray();
                    var start=run.Coil.Segments[0].Start;
                    Check(port.Down&&feed.Length==(port.Supply?run.Supply:run.Return).Length);
                    Near(feed[^1].Plan.X,start.X+port.X,1e-10);
                    Near(feed[^1].Plan.Y,start.Y-port.Y,1e-10);
                    Near(feed[^1].Z,-.12,1e-12);
                    Near(port.Z-EquipmentSymbol.PadM-feed[^1].Z,.11,1e-12);
                }
                try{GenericEquipment.Feed(run with {Supply=[]},true,.12);throw new Exception("Missing inlet");}
                catch(InvalidDataException){}
            }
        });
        Test("BIM-G1 Radiator envelope and mirrored floor return",()=>{
            var radiator=GenericEquipment.Radiator("R",1.2,.12,.55,.02);
            Near(radiator.Parts.Max(p=>p.X+p.WidthM/2),.6,1e-12);
            Near(radiator.Parts.Min(p=>p.Y-p.DepthM/2),-.06,1e-12);
            Near(radiator.Ports[0].Z,.55,1e-12);
            var path=GenericEquipment.Circuit("F",[new(new(5,2),new(6,2),0,false),
                new(new(6,2),new(6,2.2),.1,true)],.012);
            Near(path.Ports[1].Y,-.2,1e-12);
            Near(path.Ports[1].X,1,1e-12);
            try{GenericEquipment.Radiator("bad",.5,.015,.6,.02);throw new Exception("Oversized bore");}
            catch(InvalidDataException){}
        });
    }
}
