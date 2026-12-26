using LoopForge.Application;
using LoopForge.Core;
using System.Text;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void ClimateAndCoverageChecks(Action<string,Action> Test, Fluid water)
    {
        Test("CLM-01 BWP request, provenance, design temperature and offline replay", () =>
        {
            using var client = new HttpClient(new ClimateHandler(request =>
            {
                Check(request.Method == HttpMethod.Post);
                Check(request.RequestUri!.AbsoluteUri == "https://api.waermepumpe.de/api/1.0/climate/zip");
                Check(request.Headers.Authorization?.Scheme == "Bearer" &&
                    request.Headers.Authorization.Parameter == "test-only");
                using var posted = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                Check(posted.RootElement.GetProperty("zipCode").GetString() == "01234");
                return new(System.Net.HttpStatusCode.OK) {
                    Content = new StringContent("""
                        {"zip":"01234","title":"Synthetic place","designOutsideTemperature":-12.4,"averageAnnualTemperature":8.4,"altitude":210}
                        """)
                };
            }));
            var location = new GermanClimate(client).LookupAsync("01234", "test-only", default).GetAwaiter().GetResult();
            var observed = location.Bwp!;
            Check(location.PostalCode == "01234" && !location.Assumed && observed.RetrievedAt != default);
            Near(observed.DesignOutsideC, -12.4, 1e-12);
            Near(observed.AnnualMeanC!.Value, 8.4, 1e-12);
            Near(observed.ReferenceAltitudeM!.Value, 210, 1e-12);
            var project = Read<FloorBuilding>("bungalow.floor") with { Site=location, OutsideC=observed.DesignOutsideC };
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(project, EntryPoint.Json);
            Check(!Encoding.UTF8.GetString(data).Contains("test-only", StringComparison.Ordinal));
            var reopened = EntryPoint.Parse<FloorBuilding>(data);
            Check(reopened.Site == location);
            var room = BuildingFloor.Calculate(reopened,false).Rooms.First();
            Near(room.Loss.RoofW,room.AreaM2*(room.Input.SetpointC+12.4)/project.Roof.Resistance,1e-8);
            try
            {
                BuildingFloor.Calculate(reopened with { OutsideC=-10 },false);
                throw new Exception("Stale BWP climate evidence accepted.");
            }
            catch(InvalidDataException) { }
        });

        Test("CLM-01 No fallback temperature for wrong PLZ, malformed data or service failure", () =>
        {
            void RejectLookup(ClimateLookupError expected, Func<HttpRequestMessage,HttpResponseMessage> respond)
            {
                using var client = new HttpClient(new ClimateHandler(respond));
                try { new GermanClimate(client).LookupAsync("01234", "test-only", default).GetAwaiter().GetResult(); }
                catch(ClimateLookupException failure) when(failure.Error == expected) { return; }
                throw new Exception($"Expected climate error {expected}");
            }
            foreach(string body in new[]{
                "{",
                """{"zip":"12345","title":"Synthetic place","designOutsideTemperature":-10}""",
                """{"zip":"01234","title":"Synthetic place","averageAnnualTemperature":8}""",
                """{"zip":"01234","title":"Synthetic place","designOutsideTemperature":1e999}"""
            })
                RejectLookup(ClimateLookupError.InvalidResponse,
                    _=>new(System.Net.HttpStatusCode.OK) { Content=new StringContent(body) });
            RejectLookup(ClimateLookupError.Rejected,_=>new(System.Net.HttpStatusCode.BadRequest));
            RejectLookup(ClimateLookupError.Access,_=>new(System.Net.HttpStatusCode.Forbidden));
            RejectLookup(ClimateLookupError.Unavailable,_=>throw new HttpRequestException("Test offline"));
            Check(!GermanClimate.IsPostalCode("1234") && !GermanClimate.IsPostalCode("٠١٢٣٤"));
        });

        Test("REP-04 Mixed room capacity and deficit share one allocation", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center)
            {
                ExternalLoad=new(1000,"Reference"),
                Heating=new(.6,new("Test","Synthetic",400,20,1,1,40))
            };
            var input=BuildingFloor.Empty("Mixed") with { Rooms=[room],FlowC=45,ReturnC=35 };
            var run=new FloorRun("R-01","R",area,new("horizontal",.15,80,0,0,[]),[],[],80,0,0,600,0,25);
            var row=new RoomFloor(room,new(0,0,0,0,0,0),[run],0);
            var selected=row with { HeatingResult=RoomHeatingDesign.Evaluate(input,row) };
            Near(selected.FloorCreditedW,600,1e-8);
            Near(selected.RadiatorContributionW,400,1e-8);
            Near(selected.CombinedReserveW,0,1e-8);
            Near(selected.CoverageFraction!.Value,1,1e-8);
            var partial=row with { Runs=[run with { UsefulW=450 }] };
            partial=partial with { HeatingResult=RoomHeatingDesign.Evaluate(input,partial) };
            Near(partial.DeficitW,150,1e-8);
            Near(partial.CoverageFraction!.Value,.85,1e-8);
            Check((partial with {UnroutedM2=1}).DeficitW==partial.DeficitW);
        });

        Test("UFH-009 Loss through the heated floor is not demanded as room output", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center);
            var loss=new RoomLoss(500,0,0,100,0,0);
            var row=new RoomFloor(room,loss,[],0) {HeatedFloorFraction=.5};
            Near(row.RoomDemandW,550,1e-8);
            Near((row with {Input=room with {Heating=new(0,null)}}).RoomDemandW,600,1e-8);
            Near((row with {Input=room with {ExternalLoad=new(600,"Reference")}}).RoomDemandW,600,1e-8);
            var design=BuildingFloor.Calculate(BuildingFloor.Empty("Credit") with {Rooms=[room]},false).Rooms.Single();
            Check(design.Loss.GroundW>0);
            Near(design.RoomDemandW,design.DesignLoadW-design.Loss.GroundW,1e-8);
        });

        Test("UFH-009 Unrouted floor area retains its transmission loss", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,20,area.Center);
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room]};
            var failed=BuildingFloor.Calculate(PanelStudy(input)).Rooms.Single();
            Near(failed.UnroutedM2,12,1e-8);
            Near(failed.FloorLossCreditW,0,1e-8);
            Near(failed.RoomDemandW,failed.DesignLoadW,1e-8);
        });

        Test("UFH-009 THM-002 Zero demand disables emitters without discarding installed capacity", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center)
            {
                ExternalLoad=new(0,"Synthetic"),
                Heating=new(.5,new("Demo","Synthetic",500,50,1,5,60,1e12)){Layout=new(1,false,1,.6,.1)}
            };
            var design=BuildingFloor.Calculate(BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35});
            var row=design.Rooms.Single();
            Check(row.CoverageFraction==null && row.Runs.Length==0 && design.Network==null);
            var duty=row.HeatingResult!.Duties.Single();
            Near(duty.CapacityW!.Value,200,1e-8);
            Check(duty.LoadW==0 && duty.FlowM3S==0 && duty.DropPa==0 && duty.ReturnC==null);
        });

        Test("THM-002 Oversized radiator flow follows the room demand", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center)
            {
                ExternalLoad=new(200,"Reference"),
                Heating=new(0,new("Demo","Synthetic",500,50,1,5,60,1e12)){Layout=new(1,false,1,.6,.1)}
            };
            var input=BuildingFloor.Empty("Throttle") with { Rooms=[room],FlowC=45,ReturnC=35 };
            var row=new RoomFloor(room,new(0,0,0,0,0,0),[],0);
            var duty=RoomHeatingDesign.Evaluate(input,row).Duties.Single();
            // 200 W needs 20 K arithmetic excess: (45 + 35) / 2 - 20, so return stays 35.
            Near(duty.ReturnC!.Value,35,1e-8);
            room=room with {ExternalLoad=new(150,"Reference")};
            duty=RoomHeatingDesign.Evaluate(input,row with {Input=room}).Duties.Single();
            // 150 W needs 15 K excess, return 2*(20+15)-45 = 25.
            Near(duty.ReturnC!.Value,25,1e-8);
            Near(duty.LoadW!.Value,150,1e-8);
            Near(duty.FlowM3S!.Value,150/(input.Fluid.DensityKgM3*input.Fluid.HeatCapacityJKgK*20),1e-12);
            var project=input with {Rooms=[room],Fluid=water,
                Distribution=new("Synthetic",2000,0,1e12,500,.001,.02,0,0,0,0,[new("A",.09)],[])};
            var network=TwoPipe.Compile(BuildingFloor.Calculate(project),
                new Dictionary<string,LeadPair>{{"R-HK01",new(1,1)}});
            var demand=network.Links.OfType<Emitter>().Single().Design!;
            Near(demand.LoadW,150,1e-8);
            Near(demand.DeltaK,20,1e-8);
            Near(Hydraulics.DesignFlow(water,demand),1.875e-6,1e-12);
        });
    }
}
