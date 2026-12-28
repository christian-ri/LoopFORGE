using LoopForge.Core;
using LoopForge.Application;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void EquipmentCases(Action<string,Action> Test)
    {
        void Reject(Action action)
        {
            try {action();}
            catch(InvalidDataException){return;}
            throw new Exception("Invalid geometry was accepted.");
        }
        Test("BIM-G2 Mating planes define the pump and valve lengths",()=>{
            foreach(double length in new[]{.13,.18})
            {
                var (_,pump,_,_)=GenericEquipment.Plant([("line",.025)],.025,new(){Pump=new(LengthM:length)});
                Near(pump.Ports.Single(p=>!p.Down).FaceZ-pump.Ports.Single(p=>p.Down).FaceZ,length,1e-12);
                Check(pump.Parts.Count(p=>p.Name=="thread")==10);
                Check(pump.Parts.Single(p=>p.Name=="motor").Axis==PartAxis.Y);
                var pixels=EquipmentPreview.Render(pump,240,240,.55,.14);
                Check(pixels.Count(p=>(p>>8&255)>90 && (p>>16&255)<30)>100);
            }
            var back=GenericEquipment.Gallery(new(){Pump=new(Rear:true,Display:false)})[2];
            Check(back.Parts.Single(p=>p.Name=="dial").Y>0 && back.Parts.All(p=>p.Name!="screen"));
            var valve=GenericEquipment.Valve("v",.015,descending:true);
            Near(valve.Ports[0].FaceZ-valve.Ports[1].FaceZ,.095,1e-12);
            Check(valve.Ports[1].Down);
            Reject(()=>GenericEquipment.Valve("v",.04));
            Reject(()=>GenericEquipment.Plant([("line",.05)],.05));
        });
        Test("BIM-G2 Manifold primary, branch spacing and capped spares",()=>{
            (string,double)[] feeds=[("main",.025),("A",.012),("B",.012)];
            var symbol=GenericEquipment.Manifold(feeds,new(4));
            Check(symbol.Ports.Length==6 && symbol.Parts.Count(p=>p.Name=="blank")==4);
            Check(symbol.Parts.Count(p=>p.Name=="meter")==2);
            foreach(var p in symbol.Ports)
            {
                if(p.Key=="main")
                {
                    Near(p.FaceX,-.135,1e-12);
                    Near(p.FaceZ,p.Supply?.505:.310,1e-12);
                    Check(p.Normal==PortNormal.Left);
                }
                else
                {
                    Check(p.Down);
                    Near(p.X,p.Key=="A"?-.075:-.025,1e-12);
                    Near(p.Y,p.Supply?.0225:-.0225,1e-12);
                    Near(p.FaceZ,p.Supply?.458:.263,1e-12);
                }
            }
            var opposite=GenericEquipment.Manifold(feeds,new(PitchM:.06,BanksM:.2,FeedRight:true,SupplyBelow:true,Meters:false,Drains:false));
            Check(opposite.Parts.All(p=>p.Name!="meter"&&p.Name!="drain"));
            var primary=opposite.Ports.Single(p=>p.Key=="main"&&p.Supply);
            Near(primary.FaceX,.090,1e-12);Near(primary.FaceZ,.31,1e-12);
            Near(opposite.Ports.Single(p=>p.Key=="main"&&!p.Supply).FaceZ,.51,1e-12);
            Near(opposite.Ports.Single(p=>p.Key=="A"&&p.Supply).X,.03,1e-12);
            Reject(()=>GenericEquipment.Manifold(feeds,new(1)));
            Reject(()=>GenericEquipment.Manifold(feeds,new(StaggerM:.021)));
            Reject(()=>new EquipmentSizes{FloorHeader=new(PitchM:.04),Valve=new(HeadM:.05)}.Validate());
        });
        Test("BIM-G2 Radiator face coordinates and direction independent of panel type",()=>{
            SymbolPort[] Pair(RadiatorEnd end)=>GenericEquipment.Radiator("r",1,.102,.6,.015,new(end)).Ports;
            foreach(var (end,x) in new[]{(RadiatorEnd.Left,-.51),(RadiatorEnd.Right,.51)})
            {
                var pair=Pair(end);
                Near(pair[0].FaceX,x,1e-12);Near(pair[1].FaceX,x,1e-12);
                Near(pair[0].Z,.575,1e-12);Near(pair[1].Z,.025,1e-12);
            }
            foreach(var (end,x) in new[]{(RadiatorEnd.BottomLeft,-.45),(RadiatorEnd.BottomRight,.4),(RadiatorEnd.BottomCentre,-.025)})
            {
                var pair=Pair(end);
                Near(pair[0].FaceX,x,1e-12);Near(pair[1].FaceX,x+.05,1e-12);
                Check(pair.All(p=>p.Down));Near(pair[0].FaceZ,-.01,1e-12);
            }
            var ports=new RadiatorPorts(RadiatorEnd.Right,.45,.06,.03,true,.12,true);
            var custom=GenericEquipment.Radiator("r",1,.102,.6,.015,ports);
            var hot=custom.Ports.Single(p=>p.Supply);
            Near(hot.Z,.06,1e-12);Near(hot.Y,.021,1e-12);
            Check(custom.Parts.All(p=>p.Name!="rib"));
            Reject(()=>GenericEquipment.Radiator("r",1,.102,.6,.015,new(RadiatorEnd.Right,.6)));
            Reject(()=>GenericEquipment.Radiator("r",1,.102,.6,.015,new(CentresM:.01)));
            var b=EquipmentFixture.Mixed("test","storey");
            var room=b.Rooms.Single();
            var heating=room.Heating! with {Layout=room.Heating.Layout! with {Ports=ports}};
            var saved=b with {Rooms=[room with {Heating=heating}],Equipment=new(){FloorHeader=new(8),Pump=new(LengthM:.13)}};
            var data=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(saved,Engine.Json);
            var opened=Engine.Parse<FloorBuilding>(data);
            Check(opened.Equipment==saved.Equipment);
            var entry=EmitterInput.From(opened.Rooms.Single().Heating);
            Check(entry.Resolve(.5).Layout?.Ports==ports);
            Check((entry with {WidthM=null,DepthM=null,HeightM=null,ViaHeader=false,Ports=new()}).Resolve(.5).Radiator!=null);
        });
        Test("BIM-G2 UFH-002 HYD-002 Tube bore survives the editor, design and TwoPipe",()=>{
            var b=EquipmentFixture.Mixed("test","storey");
            var edit=new EquipmentEditor(b);
            var fields=edit.Forms[SizeGroup.Coil].Fields;
            fields[0].Value="14";fields[1].Value="2,0";fields[2].Value="150 200";fields[3].Value="100";
            var changed=edit.Apply();
            Near(changed.LeadDepthM,.1,1e-12);
            Check(changed.PitchM.SequenceEqual(new[]{.15,.20}));
            var sample=edit.Preview(SizeGroup.Coil);
            Near(sample.OutsideM!.Value,.014,1e-12);
            Near(sample.Loop![1].RadiusM,.075,1e-12);
            BuildingFloorResult Solve(FloorBuilding p)=>BuildingCalculation.Design(BuildingCalculation.Calculate(p),null);
            var missing=Solve(changed).Rooms.Single();
            Check(missing.Runs.Length==0 && missing.RoutingIssue?.StartsWith("UFH-002")==true);
            var room=changed.Rooms.Single();
            var curve=room.SurfaceCharacteristics![0] with {PipeInsideM=.010,PipeOutsideM=.014};
            var result=Solve(changed with {Rooms=[room with {SurfaceCharacteristics=[curve]}]});
            var branches=TwoPipe.Branches(result);
            var lengths=branches.SelectMany(b=>new[]{b.Id,b.Header}).OfType<string>().Distinct().ToDictionary(k=>k,_=>new LeadPair(1,1));
            var network=TwoPipe.Compile(result,lengths);
            var runs=result.Rooms.Single().Runs;
            Check(runs.Length>0);
            foreach(var run in runs)
            foreach(var suffix in new[]{"-in","-coil","-out"})
            {
                var pipe=network.Links.OfType<Pipe>().Single(p=>p.Id==run.Id+suffix);
                Near(pipe.DiameterM,.010,1e-12);
                // Hagen-Poiseuille for a 1 m test length. Re is about 127.
                double drop=Hydraulics.PipeLoss(new(1000,.001,4200),pipe with {LocalK=0,LengthM=1},1e-6).DropPa;
                Near(drop,128*.001*1e-6/(Math.PI*1e-8),1e-10);
            }
            var preview=EquipmentLibrary.Variants(result)[5][0].Symbol;
            Near(preview.OutsideM!.Value,.014,1e-12);
            Near(preview.Ports[0].BoreM,.010,1e-12);
            Check(preview.Loop!.Length==runs[0].Coil.Segments.Length);
            fields[2].Value="80";Reject(()=>edit.Apply());
            fields[2].Value="150";fields[1].Value="5";Reject(()=>edit.Apply());
        });
        Test("BIM-G2 Generated type properties, calculated views and model privacy",()=>{
            var library=GenericEquipment.Gallery();
            Near(library[0].DimensionsM["PortCentres"],.05,1e-12);
            Near(library[1].DimensionsM["FaceToFace"],.095,1e-12);
            Near(library[2].DimensionsM["FaceToFace"],.18,1e-12);
            Near(library[3].DimensionsM["Height"],.72,1e-12);
            Near(library[4].DimensionsM["RailLength"],.35,1e-12);
            Check(library[4].Options["Pairs"]=="6");
            Near(library[5].DimensionsM["FieldLength"],6+5*.075*Math.PI,1e-12);
            var project=EquipmentFixture.Mixed("private-doc","private-level");
            var result=BuildingCalculation.Design(BuildingCalculation.Calculate(project),null);
            var editor=new EquipmentEditor(project,result);
            var list=editor.Forms[SizeGroup.Project].Fields.Single();
            list.Value=list.Choices!.Single(s=>s.Contains("FBH-Verteiler"));
            var symbol=editor.Preview(SizeGroup.Project);
            Check(!editor.Changed&&symbol.Ports.Length==2+2*result.Rooms.Single().Runs.Length);
            var html=EquipmentLibrary.Render(true,result);
            Check(!html.Contains("private-doc")&&!html.Contains("Synthetic")&&!html.Contains("__LIBRARY__"));
            var group=editor.Forms[SizeGroup.Pump];
            group.Fields[0].Value="130";
            Check(editor.Changed);
            Near(editor.Apply().Equipment!.Pump.LengthM,.13,1e-12);
            Near(editor.Preview(SizeGroup.Project).DimensionsM["RailCentres"],.195,1e-12);
            var fields=editor.Forms[SizeGroup.Coil].Fields;
            fields[4].Value=fields[4].Choices![2];
            var spiral=editor.Preview(SizeGroup.Coil);
            Check(spiral.Loop!.Any(s=>s.Centre!=null));
            Near(spiral.Loop!.First(s=>s.Centre!=null).RadiusM,.06,1e-12);
            Reject(()=>editor.Apply());
            fields[5].Value="0,1";fields[6].Value="0.2";fields[7].Value="Synthetic turns";
            var edited=editor.Apply();
            Check(edited.Plan?.Pattern==new PatternSpec(CoilPattern.Bifilar,.1,.2,"Synthetic turns"));
            var options=EquipmentLibrary.Variants();
            Check(options.All(v=>v.Count>1));
            foreach(var option in options.SelectMany(s=>s))
            {
                option.Symbol.Validate();
                Check(EquipmentPreview.Render(option.Symbol,128,112,-.5,.3).Distinct().Count()>3);
            }
        });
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
            Near(radiator.Ports[0].Z,0,1e-12);
            Near(GenericEquipment.Radiator("R",1.2,.12,.55,.02,new(RadiatorEnd.Top)).Ports[0].Z,.55,1e-12);
            var path=GenericEquipment.Circuit("F",[new(new(5,2),new(6,2),0,false),
                new(new(6,2),new(6,2.2),.1,true)],.012);
            Near(path.Ports[1].Y,-.2,1e-12);
            Near(path.Ports[1].X,1,1e-12);
            try{GenericEquipment.Radiator("bad",.5,.015,.6,.02);throw new Exception("Oversized bore");}
            catch(InvalidDataException){}
        });
    }
}
