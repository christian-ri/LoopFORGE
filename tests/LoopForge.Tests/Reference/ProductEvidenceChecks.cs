using LoopForge.Application;
using LoopForge.Core;
using System.Text;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void ProductEvidenceChecks(Action<string,Action> Test)
    {
        Test("PRD-04 A catalog draft survives LPFG, only a complete curve contributes", () =>
        {
            var source=new PanelSource("test-1","Synthetic","Test","22",1,.6,.1,1000,50,1,null,null,null,new string('0',64),1,"v1");
            var box=new PlanBox(0,0,4,3);
            var input=BuildingFloor.Empty("Synthetic") with {FlowC=45,ReturnC=35};
            var draft=source.Select(2,true);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ExternalLoad=new(900,"Synthetic"),Heating=draft.Resolve(0)};
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input with {Rooms=[room]},EntryPoint.Json));
            var first=BuildingFloor.Calculate(saved).Rooms.Single();
            Check(first.Input.Heating!.Draft==draft && first.RadiatorContributionW==0 && first.DeficitW==900);
            Check(first.HeatingResult!.RadiatorAvailableW==null);
            var reviewed=(draft with {Minimum=15,Maximum=55}).Resolve(0);
            Check(reviewed.Catalog==source && reviewed.Layout!.ViaHeader && reviewed.Draft==null);
            var second=BuildingFloor.Calculate(saved with {Rooms=[room with {Heating=reviewed}]}).Rooms.Single();
            Near(second.RadiatorContributionW,800,1e-8);
            Check(second.HeatingResult!.RadiatorDropPa==null);
        });

        Test("PRD-05 RAD-001 Synthetic exact grid, local-only evidence and out-of-grid rejection", () =>
        {
            var example=new RadiatorSelection("Synthetic","Chart formula fixture",1000,50,1.30,null,null);
            var grid=new PanelGrid("Synthetic","test",50,new(76,64,20),[new(52,36,20),new(54,36,20)]);
            var x=example with {Grid=grid.Id};
            // 32 and 16 K terminal differences give 16 / ln(2) K independently.
            Near(RoomHeatingDesign.Capacity(x,52,36,20,grid)!.Value,
                1000*Math.Pow(16/Math.Log(2)/50,1.30),1e-10);
            Near(RoomHeatingDesign.Capacity(x,76,64,20,grid)!.Value,1000,1e-10);
            Check(RoomHeatingDesign.Capacity(x,52,36,20)==null);
            Check(RoomHeatingDesign.Capacity(x,52,36,20,grid with {Id="Other"})==null);
            Check(RoomHeatingDesign.Capacity(x,53,36,20,grid)==null);
            Check(RoomHeatingDesign.Capacity(x,52,36,21,grid)==null);
            Check(RoomHeatingDesign.Capacity(x,36,52,20,grid)==null);
            var audit=new PanelAudit("test","synthetic"){LocalGrid=grid};
            var json=JsonSerializer.SerializeToUtf8Bytes(audit,EntryPoint.Json);
            var fields=JsonDocument.Parse(json).RootElement;
            Check(fields.EnumerateObject().Count()==2 && fields.GetProperty("article").GetString()=="synthetic");
            Check(EntryPoint.Parse<PanelAudit>(json).LocalGrid==null);
            try
            {
                EntryPoint.Parse<PanelAudit>(Encoding.UTF8.GetBytes("""{"status":"test","article":"x","localGrid":{}}"""));
                throw new Exception("Embedded operating grid accepted");
            }
            catch(JsonException){}
            var manual=example with {MinimumExcessK=5,MaximumExcessK=60,Exponent=1};
            Near(RoomHeatingDesign.Capacity(manual,45,30,20)!.Value,350,1e-10);
            var suspect=new PanelSource("test","Purmo","Compact","Synthetic",1,.6,.1,1000,50,1.3,
                null,null,null,new string('0',64),1,"20260623"){Audit=new("match","synthetic")};
            Check(suspect.Select(1,false).Resolve(0).Draft!=null);
            try {RoomHeatingDesign.Validate(new(0,x));throw new Exception("Unbound manufacturer grid accepted.");}
            catch(InvalidDataException){}
        });

        Test("RAD-08 Discrete catalog duty respects exact triplets, lower bound and shortfall", () =>
        {
            // Synthetic linear exponent, 20 W/K. Terminal differences are 32 and 8, 16 or 24 K.
            var grid=new PanelGrid("Synthetic","test",50,new(76,64,20),
                [new(52,36,20),new(52,28,20),new(52,44,20),new(54,34,20),new(52,34,21)]);
            var x=new RadiatorSelection("Fixture","Synthetic",1000,50,1,null,null){Grid=grid.Id};
            (double LoadW,double ReturnC) Select(double watts)=>
                RoomHeatingDesign.CatalogPoint(x,grid,52,44,20,watts)!.Value;
            Near(Select(400).ReturnC,36,0);
            Near(Select(400).LoadW,320/Math.Log(2),1e-10);
            Near(Select(1).ReturnC,28,0);
            Near(Select(1).LoadW,480/Math.Log(4),1e-10);
            Near(Select(800).ReturnC,44,0);
            Near(Select(800).LoadW,160/Math.Log(4d/3),1e-10);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,52,43,20,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,53,44,20,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,52,44,21,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,null,52,44,20,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,52,44,20,0)==null);
        });

        Test("LOAD-10 Example room types are opt-in and preserve geometry and explicit air streams", () =>
        {
            var input=Read<FloorBuilding>("bungalow.floor");
            Check(RoomDefaults.Suggest("Unknown")==null && RoomDefaults.Presets.Count==input.Rooms.Length);
            foreach(var room in input.Rooms)
            {
                var preset=RoomDefaults.Suggest(room.Name)!;
                Check(preset.Id=="bungalow-v1/"+room.Id && room.RoomTypeId==null);
                var result=preset.Apply(room with {SetpointC=12,AirChangesPerHour=0,SurfaceLimitC=25});
                Check(result==(room with {RoomTypeId=preset.Id}));
                Check(RoomDefaults.Origin(result with {SetpointC=13}).Contains("angepasst"));
            }
            var original=input.Rooms[0] with {LoadInputs=new(null,0,"Synthetic",new(5,40,75))};
            var changed=RoomDefaults.Suggest("Bad")!.Apply(original);
            Check(changed.LoadInputs==original.LoadInputs && changed.AirChangesPerHour==original.AirChangesPerHour);
        });

        Test("LOAD-10 Omission, partial allowance and justified zero remain distinguishable", () =>
        {
            var project=Read<FloorBuilding>("bungalow.floor");
            var partial=EntryPoint.Parse<RoomLoadInputs>("""{"pickupW":0,"reference":"Synthetic"}"""u8.ToArray());
            Check(partial.BridgeWK==null && partial.PickupW==0);
            var baseline=BuildingCalculation.Calculate(project);
            var inputs=project.Rooms.Select((r,i)=>r with {LoadInputs=i==0?partial:new(0,0,"Synthetic")}).ToArray();
            var study=BuildingCalculation.Calculate(project with {Rooms=inputs});
            Near(study.RoomTargetsW,baseline.RoomTargetsW,1e-9);
            Check(study.RoomsWithOpenAllowances==1 && baseline.RoomsWithOpenAllowances==inputs.Length);
            var first=study.Storeys.Single().Study.Rooms.Single(r=>r.Input.Id==inputs[0].Id);
            Check(first.MissingBridge && !first.MissingPickup);
            var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try
            {
                BuildingExport.WriteHeatLoad(study,directory);
                Check(File.ReadAllText(Path.Combine(directory,"report.html")).Contains("<td>Offen</td><td>0 W</td>"));
                var reopened=EntryPoint.Parse<FloorBuilding>(File.ReadAllBytes(Path.Combine(directory,"building.lpfg")));
                Check(BuildingCalculation.Calculate(reopened).RoomsWithOpenAllowances==1);
            }
            finally { if(Directory.Exists(directory))Directory.Delete(directory,true); }
            try {new RoomLoadInputs(0,0).Validate("Demo");throw new Exception("Unjustified zero accepted");}
            catch(InvalidDataException){}
        });

        Test("BIM-11 Plan region replay, pitch, area allocation and conflict rejection", () =>
        {
            var box=new PlanBox(0,0,6,4);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center);
            var input=ModelEnvelopeAnalysis.Attach(BuildingFloor.Empty("Synthetic") with {Rooms=[room],SourceDocument="doc"},
                new("L",[],[],[]));
            PlanRegion Region(string id,string name,double x,double width)=>
                new(new(id,"rev",id+"-type","1"),name,RoomContour.Rectangle(new(x,0,width,4)));
            var floor=Region("a","LF-Heizfläche",0,3);
            var edge=Region("b","LF-Randzone-150",3,1);
            var corridor=Region("c","LF-Zuleitung",4,1);
            var blocked=Region("d","LF-Blindfläche",5,1);
            var view=new ZoneSnapshot("View","L",[floor,edge,corridor,blocked]);
            var planned=ZoneTransfer.Propose(input,view);
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(planned,EntryPoint.Json));
            Check(ZoneTransfer.Current(saved,view) && saved.Plan!.Zones.Length==4);
            var pieces=BuildingGeometry.HeatingPieces(saved,room);
            Near(pieces.Sum(p=>p.Area.Area),16,1e-9);
            Near(pieces.Where(p=>p.MaxPitchM==.15).Sum(p=>p.Area.Area),4,1e-9);
            Check(!ZoneTransfer.Current(saved,view with {Regions=[floor,edge,corridor]}));
            var moved=floor with {Source=floor.Source with {Revision="v2"}};
            Check(!ZoneTransfer.Current(saved,view with {Regions=[moved,edge,corridor,blocked]}));
            void RejectZone(ZoneSnapshot proposed)
            {
                try {ZoneTransfer.Propose(saved,proposed);}
                catch(InvalidDataException){return;}
                throw new Exception("Invalid region accepted.");
            }
            RejectZone(view with {ViewId="other"});
            RejectZone(view with {Regions=[floor,Region("e","LF-Blindfläche",2,1)]});
            RejectZone(view with {Regions=[Region("e","LF-Heizfläche",5,2)]});
            RejectZone(view with {Regions=[Region("e","LF-Randzone-90",2,1)]});
            Check(input.Plan!.Zones.Length==0);
        });
    }
}
