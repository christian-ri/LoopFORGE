using System.Text.Json;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void SurfaceCatalogCases(Action<string,Action> Test)
    {
        static void Reject(Action action)
        {
            try {action();}
            catch(InvalidDataException){return;}
            throw new Exception("Invalid floor system accepted.");
        }
        // Synthetic table. At 10 K the line emits 50 W/m². The rounded main flux
        // limits the range to 14 K. For the edge the temperature limit binds first.
        static SurfaceCharacteristic Line(double pitch)=>SurfaceTables.Linear("Synthetic local record",
            "Synthetic assembly",new(),pitch,.04,5,15,70,23,120,48);
        var product=new FloorProduct("Test","Synthetic assembly",new(),[Line(.15),Line(.2)]){Digest="synthetic-revision"};
        var b=EquipmentFixture.Mixed("test","storey");
        var path=b.Layout!.Levels.Single().CircuitBoundary!;
        FloorBuilding Select(FloorBuilding input,bool replace=true,double? main=.2,double edge=.15)=>
            FloorSystems.Apply(input,"EG",["R"],product,.04,main,edge,path,replace,false,true);
        Test("UFH-019 Source digest precedes parsing, exact rows only and dual limits",()=>{
            bool read=false;
            Reject(()=>SurfaceTables.Read(SurfaceTables.Sources[0],[1,2],(_,_)=>{read=true;return "";}));
            Check(!read && product.At(.041).Length==0);
            var curve=Line(.2);
            Near(curve.MaxExcessK,14,1e-12);
            Near(curve.ReferenceFluxWM2,70,1e-12);
            Near(curve.ForField(true).MaxExcessK,23,1e-12);
            Near(curve.ForField(false).MaxExcessK,14,1e-12);
            Check(FloorSystems.Choices(b with {FlowC=49},product,.04).Length==0);
            Check(FloorSystems.Choices(b,product with {Curves=[Line(.15) with {MinBendRadiusM=.08},Line(.2)]},.04).Single().PitchM==.2);
            Reject(()=>Select(b,false));
            Reject(()=>Select(b,main:.175));
            Reject(()=>Select(b,main:.15,edge:.2));
            Check(b.Rooms[0].FloorSystem==null && b.Rooms[0].FinishM2KW==.01);
        });
        Test("UFH-019 Inverse mean temperature and ground-only resistance screening",()=>{
            var exchange=FloorExchange.Screening(20);
            Near(exchange.MeanSurfaceK(8.92,293.15,300)!.Value,294.15,1e-10);
            Near(exchange.MeanSurfaceK(19.12043857164747,293.15,300)!.Value,295.15,1e-10);
            Check(exchange.MeanSurfaceK(19.12043857164747,293.15,295)==null);
            var input=b with {Ground=new("Synthetic",.3,[new("A",.08,.04),new("B",.10,2)])};
            var estimate=CircuitDownwardBoundary.FromLayers(input,"EG")!;
            Near(estimate.ResistanceM2KW,2.05,1e-12);
            Check(estimate.GroundLayerEstimate && estimate.TemperatureC==input.GroundC);
            Check(CircuitDownwardBoundary.FromLayers(input with {Ground=input.Ground with {ReviewedUWm2K=.4}},"EG")==null);
            Check(CircuitDownwardBoundary.FromLayers(input with {Layout=b.Layout with {
                Levels=[..b.Layout.Levels,new("UG","UG",StoreyKind.Basement,-3,3)]}},"EG")==null);
            Reject(()=>FloorSystems.Apply(input with {GroundC=7},"EG",["R"],product,.04,null,.15,estimate,true,false,true));
        });
        Test("PRD-05 UFH-019 Private curves rebind only to the same revision, routed design uses the selected pitch",()=>{
            var chosen=Select(b);
            var json=JsonSerializer.Serialize(chosen,Engine.Json);
            Check(!json.Contains("Synthetic local record")&&!json.Contains("referenceFlux",StringComparison.OrdinalIgnoreCase));
            var restored=Engine.Parse<FloorBuilding>(System.Text.Encoding.UTF8.GetBytes(json));
            Check(restored.Rooms.Single().EffectiveCurves==null);
            Check(FloorSystems.Bind(restored,[product with {Digest="changed"}]).Rooms[0].EffectiveCurves==null);
            var rebound=FloorSystems.Bind(restored,[product]);
            var room=rebound.Rooms[0];
            Check(room.EffectiveCurves!.Single(c=>c.Applies(true)).PitchM==.15);
            Check(room.EffectiveCurves!.Single(c=>c.Applies(false)).PitchM==.2);
            var design=BuildingCalculation.Design(BuildingCalculation.Calculate(rebound),null).Rooms.Single();
            Check(design.Runs.Length>0 && design.Runs.All(r=>!r.Perimeter&&r.Coil.SpacingM==.2));
            Near(design.Runs.Sum(r=>r.UsefulW),600,1e-4);
            var operating=design.Runs[0].SurfaceCalculation!.Point.Water;
            Near(operating.ExcessK,10,1e-5);
            Near(operating.WaterW,operating.UsefulW+operating.DownwardW,1e-6);
        });
        Test("UFH-019 Two delivered circuits respect both pitches and avoid the blind strip",()=>{
            // 4 × 3 m, unheated strip of 4 × 0.5 m, leaving 2.5 and 7.5 m².
            var bounds=new PlanBox(2,0,4,3);
            var main=new PlanBox(2,0,3,2.5);
            var outer=new PlanBox(5,0,1,2.5);
            var blank=new PlanBox(2,2.5,4,.5);
            var zones=new FloorZone[]{
                new("P",FloorZoneKind.Perimeter,outer,"R",.15){Contour=RoomContour.Rectangle(outer)},
                new("M",FloorZoneKind.Heating,main,"R"){Contour=RoomContour.Rectangle(main)},
                new("T",FloorZoneKind.Corridor,new(0,0,2,2.5)),
                new("X",FloorZoneKind.Exclusion,blank,"R"){Contour=RoomContour.Rectangle(blank)}};
            var input=BuildingFloor.Empty("Synthetic") with {Layout=b.Layout,Manifold=new(.24,.48),Plan=new([],[],[],zones),
                Rooms=[new FloorRoom("R","Room",[bounds],[bounds],[],20,2.5,.5,"Tile",.04,29,new(2,1))
                    {ExternalLoad=new(400,"Synthetic")} ]};
            var result=BuildingFloor.Calculate(Select(input)).Rooms.Single();
            Check(result.Runs.Length==2&&result.Runs.All(r=>r.CorridorRouted&&r.Panel.Overlap(blank)==0),
                $"Delivered {result.Runs.Length} of 2. {result.RoutingIssue} {result.FloorTargetW} W. "+
                string.Join(", ",result.Runs.Select(r=>$"{r.Panel} at {r.Coil.SpacingM} m")));
            Check(result.Runs.SelectMany(r=>new[]{r.Supply[0],r.Return[0]}).Distinct().Count()==4);
            var field=result.Runs.Single(r=>!r.Perimeter);
            var strip=result.Runs.Single(r=>r.Perimeter);
            Near(field.Coil.SpacingM,.2,1e-12);
            Near(strip.Coil.SpacingM,.15,1e-12);
            Near(field.UsefulW,300,1e-5);
            Near(strip.UsefulW,100,1e-5);
            Near(strip.SurfaceCalculation!.Case.Input.Characteristic.MaxExcessK,23,1e-10);
            Near(field.SurfaceCalculation!.Case.Input.Characteristic.MaxExcessK,14,1e-10);
            foreach(var path in new[]{strip.Supply,strip.Return})
                foreach(var (a,z) in path.Zip(path.Skip(1)))
                    Check(!PanelGeometry.Intersects(new(2.073,.073,2.854,2.354),a,z,.026));
            // Terminating the corridor before the lower lane cuts off the edge return.
            var shortFeed=zones[2] with {Area=new(0,0,2,2)};
            var limited=BuildingFloor.Calculate(Select(input with {Plan=input.Plan with {
                Zones=[zones[0],zones[1],shortFeed,zones[3]]}})).Rooms.Single();
            Check(limited.RoutingIssue!=null);
            Near(limited.UnroutedM2,2.5,1e-10);
            var narrow=zones[0] with {PitchM=.12};
            Reject(()=>Select(input with {Plan=input.Plan with {Zones=[narrow,..zones.Skip(1)]}}));
        });
        Test("GEO-005 UFH-019 Perimeter strip, main area, blind area and lead reservation do not double count",()=>{
            // 4 x 3 m room, one metre perimeter, 0.5 m wide corridor, 1 m² exclusion.
            var room=b.Rooms.Single();
            var zones=new FloorZone[]{
                new("P",FloorZoneKind.Perimeter,new(0,0,1,3),"R",.15),
                new("M",FloorZoneKind.Heating,new(1,0,3,3),"R"),
                new("C",FloorZoneKind.Corridor,new(3.5,0,.5,3)),
                new("X",FloorZoneKind.Exclusion,new(1,1,1,1),"R")};
            var pieces=BuildingGeometry.HeatingPieces(b with {Plan=new([],[],[],zones)},room);
            Near(pieces.Where(p=>p.MaxPitchM==.15).Sum(p=>p.Area.Area),3,1e-10);
            Near(pieces.Where(p=>p.MaxPitchM==null).Sum(p=>p.Area.Area),6.5,1e-10);
            Check(pieces.All(p=>zones.Skip(2).All(z=>p.Area.Overlap(z.Area)==0)));
        });
    }
}
