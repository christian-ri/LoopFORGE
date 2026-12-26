using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void StoreyChecks(Action<string,Action> Test)
    {
        Test("CLM-03 Exact offline climate retains derived dataset provenance", () =>
        {
            var dresden=LocalClimate.Find("01067")!;
            Check(dresden.Assumed && dresden.PostalCode=="01067" && dresden.Bwp==null);
            Near(dresden.Local!.DesignOutsideC,-12.4,1e-12);
            Near(dresden.Local.AnnualMeanC,10.4,1e-12);
            Near(dresden.Local.ReferenceAltitudeM,110,1e-12);
            Near(LocalClimate.Find("10115")!.Local!.DesignOutsideC,-11.2,1e-12);
            Check(LocalClimate.Find("00000")==null && LocalClimate.Find("1067")==null);
            var project=BuildingFloor.Empty("Climate reference") with { Site=dresden, OutsideC=-12.4 };
            var read=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(project,EntryPoint.Json));
            Check(read.Site==project.Site && BuildingFloor.Calculate(read,false).Input.Site==dresden);
        });

        Test("LOAD-04 Shared floors conserve transfer and separate roof, soil and exposed underside", () =>
        {
            FloorRoom Room(string id,double x,double t) =>
                new(id,id,[new(x,0,4,4)],[],[],t,2.5,0,"Tile",.01,29,new(x,1));
            var ground=Room("Lower",0,20);
            var upper=Room("Upper",2,22);
            var baseline=BuildingLayout.Default();
            var layout=baseline with {Levels=[..baseline.Levels,new("U","Upper",StoreyKind.Upper,2.5,2.5)
                {Draft=new([upper],[],null,new(0,0),null)}]};
            var project=BuildingFloor.Empty("Overlap") with {Rooms=[ground],Layout=layout,InterstoreyU=.5,ExposedFloorU=.4};
            var study=BuildingHeatLoad.Calculate(project);
            var lower=study.Storeys[0].Study.Rooms.Single().Loss;
            var top=study.Storeys[1].Study.Rooms.Single().Loss;
            Near(lower.AdjacentW,-8,1e-10);
            Near(top.AdjacentW,8,1e-10);
            Near(lower.RoofW,8*30/project.Roof.Resistance,1e-8);
            Near(lower.GroundW,16*12/project.Ground.Resistance,1e-8);
            Near(top.RoofW,16*32/project.Roof.Resistance,1e-8);
            Near(top.ExposedFloorW,102.4,1e-8);
            var attic=BuildingHeatLoad.Calculate(project with {
                Rooms=[ground with {Above=new(10,"Synthetic"),Below=new(5,"Synthetic")}]});
            var buffered=attic.Storeys[0].Study.Rooms.Single().Loss;
            Near(buffered.RoofW,0,1e-9);
            Near(buffered.GroundW,0,1e-9);
            Near(buffered.AdjacentW,-8,1e-9);
            Near(buffered.UnheatedW,80/project.Roof.Resistance+240/project.Ground.Resistance,1e-8);
            Near(top.GroundW,0,1e-10);
            foreach(var incomplete in new[]{project with {InterstoreyU=null}, project with {ExposedFloorU=null}})
            {
                try {BuildingHeatLoad.Calculate(incomplete);throw new Exception("Missing thermal value accepted.");}
                catch(InvalidDataException e) {Check(e.Message.Contains("U-Wert",StringComparison.Ordinal));}
            }
            var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try
            {
                BuildingExport.WriteHeatLoad(study,directory);
                var reopened=EntryPoint.Parse<FloorBuilding>(File.ReadAllBytes(Path.Combine(directory,"building.lpfg")));
                Near(BuildingHeatLoad.Calculate(reopened).RoomTargetsW,study.RoomTargetsW,1e-10);
                Check(File.ReadAllText(Path.Combine(directory,"report.html")).Contains("Freier Boden"));
            }
            finally { if(Directory.Exists(directory))Directory.Delete(directory,true); }
        });

        Test("LOAD-05 Part-buried wall uses separate air and soil temperatures and rejects buried glazing", () =>
        {
            var box=new PlanBox(0,0,6,2);
            var room=new FloorRoom("B","Basement",[box],[],[],20,2,0,"Tile",.01,29,new(0,1))
                {Contour=RoomContour.Rectangle(box)};
            var project=BuildingFloor.Empty("Slope");
            var floor=project with {Rooms=[room]};
            var plan=RoomWalls.Rebuild(floor);
            string wallId=plan.Walls.Single(w=>w.Start.Y==0 && w.End.Y==0).Id;
            plan=plan with {Walls=plan.Walls.Select(w=>w with {Terrain=w.Id==wallId?new(-3,1):new(-3,-3)}).ToArray()};
            var groundRoom=room with {Id="G",Name="Ground",HeightM=2.5};
            var layout=BuildingLayout.Default();
            layout=layout with {Levels=[..layout.Levels,new("B","Basement",StoreyKind.Basement,-2,2)
                {Draft=new([room],[],plan,new(0,0),null)}]};
            project=project with {Rooms=[groundRoom],Layout=layout};
            var loss=BuildingHeatLoad.Calculate(project).Storeys[0].Study.Rooms.Single().Loss;
            Near(loss.SoilWallW,6*12/project.Wall.Resistance,1e-8);
            Near(loss.WallW,26*30/project.Wall.Resistance,1e-8);
            var obstructed=plan with {Openings=[new("W1",wallId,OpeningKind.Window,4,1,.6,1.1){SillM=1}]};
            var levels=layout.Levels.Select(l=>l.Draft==null?l:l with {Draft=l.Draft with {Plan=obstructed}}).ToArray();
            try
            {
                BuildingHeatLoad.Calculate(project with {Layout=layout with {Levels=levels}});
                throw new Exception("A window below grade was accepted.");
            }
            catch(InvalidDataException e) {Check(e.Message.Contains("schneidet das Gelände"));}
        });

        Test("UFH-08 Storey circuit design uses its heat load and documented downward boundary", () =>
        {
            var outline=new PlanBox(0,0,4,4);
            var room=new FloorRoom("R","Room",[outline],[outline],[],20,2.5,0,"Tile",.01,29,new(0,2));
            var seed=BuildingLayout.Default();
            var top=new BuildingStorey("U","Upper",StoreyKind.Upper,2.5,2.5){Draft=new([room],[],null,new(0,2),null)};
            // UFH-009: the lower room has only ground loss before ventilation.
            // Full planned coverage leaves zero useful target, so no loop can be credited.
            var project=BuildingFloor.Empty("Separate manifolds") with {Rooms=[PanelRoom(room)],Layout=seed with {
                Levels=[seed.Levels[0] with {CircuitBoundary=PathBelow()},top]}};
            seed=project.Layout! with {Levels=[project.Layout!.Levels[0]]};
            top=top with {Draft=top.Draft! with {Rooms=[PanelRoom(room)]}};
            var idle=BuildingFloor.DesignStorey(BuildingHeatLoad.Calculate(project),BuildingLayout.GroundId);
            Check(idle.Network==null && idle.Rooms.Single().Runs.Length==0);
            Near(idle.Rooms.Single().FloorLossCreditW,0,1e-8);
            // Give the lower storey a separate synthetic 40 m³ × 0.5/h × 30 K air load.
            project=project with {Rooms=[PanelRoom(room with {AirChangesPerHour=.5})]};
            var loads=BuildingHeatLoad.Calculate(project);
            var lowest=BuildingFloor.DesignStorey(loads,BuildingLayout.GroundId);
            Check(lowest.Network==null && lowest.Rooms.Single().Runs.Length>0 && lowest.StoreyId==BuildingLayout.GroundId);
            Near(lowest.Rooms.Single().RoomDemandW,204,1e-8);
            try
            {
                BuildingFloor.DesignStorey(loads,"U");
                throw new Exception("Upper circuit reused the ground boundary.");
            }
            catch(InvalidDataException e) {Check(e.Message.Contains("Einbaubedingungen",StringComparison.Ordinal));}
            var boundary=PathBelow(20,2);
            project=project with {Layout=seed with {Levels=[..seed.Levels,top with {CircuitBoundary=boundary}]}};
            loads=BuildingHeatLoad.Calculate(project);
            var upper=BuildingFloor.DesignStorey(loads,"U");
            var calculated=upper.Rooms.Single();
            Check(upper.StoreyId=="U" && upper.DownwardBoundary==boundary && upper.Network==null && upper.DistributionIssue!=null);
            Near(calculated.DesignLoadW,16*30/project.Roof.Resistance,1e-8);
            Near(calculated.Runs.Sum(run=>run.DownW),16*5/Math.Log(1.5)/2,1e-8);
            Near(calculated.Runs.Sum(run=>run.DesignFlowM3S),
                calculated.Runs.Sum(run=>run.UsefulW+run.DownW)/(project.Fluid.DensityKgM3*project.Fluid.HeatCapacityJKgK*5),1e-12);
            var export=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try
            {
                BuildingExport.Write(upper,export,project);
                var reopened=EntryPoint.Parse<FloorBuilding>(File.ReadAllBytes(Path.Combine(export,"building.lpfg")));
                Check(reopened.Layout!.Levels.Length==2 && File.ReadAllText(Path.Combine(export,"report.html")).Contains("Auslegungsumfang"));
            }
            finally { if(Directory.Exists(export))Directory.Delete(export,true); }
        });

        Test("UFH-06 Disjoint polygon zones retain area, pitch and candidate constraints", () =>
        {
            var outline=new PlanBox(0,0,6,5);
            var room=new FloorRoom("R","Room",[outline],[outline],[],20,2.5,.5,"Tile",.01,29,new(0,2));
            FloorZone Zone(string id,FloorZoneKind kind,Point[] loop,string? roomId,double? pitch=null) =>
                new(id,kind,RoomContour.Bounds(loop),roomId,pitch){Contour=loop};
            var standard=Zone("A",FloorZoneKind.Heating,[new(0,0),new(4,0),new(4,1),new(1,1),new(1,3),new(0,3)],"R");
            var edge=Zone("B",FloorZoneKind.Perimeter,RoomContour.Rectangle(new(4,0,2,1)),"R",.12);
            var route=Zone("C",FloorZoneKind.Corridor,RoomContour.Rectangle(new(0,3,6,1)),null);
            var noPipe=Zone("D",FloorZoneKind.Exclusion,RoomContour.Rectangle(new(0,4,2,1)),"R");
            var draft=BuildingFloor.Empty("Zones") with {Rooms=[room]};
            var plan=BuildingGeometry.FromLegacy(draft) with {Zones=[standard,edge,route,noPipe]};
            var project=draft with {Plan=plan};
            var pieces=BuildingGeometry.HeatingPieces(project,room);
            Near(pieces.Sum(p=>p.Area.Area),8,1e-10);
            Near(pieces.Where(p=>p.MaxPitchM==.12).Sum(p=>p.Area.Area),2,1e-10);
            BuildingFloor.Preview(EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(project,EntryPoint.Json)));
            try
            {
                var overlap=Zone("Bad",FloorZoneKind.Exclusion,RoomContour.Rectangle(new(0,0,2,2)),"R");
                BuildingFloor.Preview(project with {Plan=plan with {Zones=[..plan.Zones,overlap]}});
                throw new Exception("Overlapping zones were accepted.");
            }
            catch(InvalidDataException e) {Check(e.Message.Contains("überlappen"));}
            var variants=BuildingCircuitVariants.Compare(PanelStudy(draft));
            Check(variants.Length==3 && variants.Select(v=>v.Objective).Distinct().Count()==3);
            Check(variants.All(v=>v.TotalPipeM>0 && v.PeakPipeDropPa<=draft.MaxDropKPa*1000));
            Check(variants.SelectMany(v=>v.Study.Rooms.SelectMany(r=>r.Runs)).All(run=>run.LengthM<=draft.MaxLengthM));
        });
    }
}
