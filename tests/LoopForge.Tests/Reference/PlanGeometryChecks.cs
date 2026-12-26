using LoopForge.Core;
using LoopForge.Exchange;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void PlanGeometryChecks(Action<string,Action> Test)
    {
        Test("GEO-05 Concave rooms yield exact area, shared wall segments and stable openings", () =>
        {
            FloorRoom Room(string id,Point[] points)
            {
                var outline=RoomContour.Create(points);
                var panels=RoomContour.Panels(outline);
                return new(id,id,panels,panels,[],20,2.5,.5,"Tile",.01,29,outline[0]) {Contour=outline};
            }
            var a=Room("A",[new(0,0),new(6,0),new(6,2),new(3,2),new(3,4),new(0,4)]);
            var b=Room("B",[new(6,0),new(8,0),new(8,1),new(6,1)]);
            Near(a.FloorAreaM2,18,1e-10);
            Near(a.Outline.Sum(p=>p.Area),18,1e-10);
            Check(!RoomContour.Overlaps(a,b));
            Check(RoomContour.Overlaps(a,Room("C",[new(5,1),new(7,1),new(7,3),new(5,3)])));
            Check(!RoomContour.ContainsSegment(a,new(5,1.9),new(2.9,3.8)));
            try
            {
                RoomContour.Create([new(0,0),new(3,2),new(0,3),new(4,0)]);
                throw new Exception("Self-intersection accepted.");
            }
            catch(InvalidDataException) { }
            var draft=BuildingFloor.Empty("Contours") with {Rooms=[a]};
            var generated=RoomWalls.Rebuild(draft);
            var prior=generated.Walls.Single(w=>w.Start==new Point(6,0)&&w.End==new Point(6,2));
            draft=draft with {Rooms=[a,b],Plan=generated with {Openings=[new("window",prior.Id,OpeningKind.Window,1.25,.5,1,1.1){SillM=.9}]}};
            var split=RoomWalls.Rebuild(draft);
            var shared=split.Walls.Single(w=>w.AdjacentId=="B");
            Near(BuildingGeometry.Distance(shared.Start,shared.End),1,1e-10);
            var window=split.Openings.Single();
            Check(window.Id=="window" && window.WallId!=shared.Id);
            Near(window.OffsetM,.25,1e-10);
            var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(draft with {Plan=split},EntryPoint.Json));
            Check(RoomWalls.Rebuild(replay).Walls.Select(w=>w.Id).SequenceEqual(split.Walls.Select(w=>w.Id)));
            Check(BuildingFloor.Calculate(replay,false).Rooms.Length==2);
            var withPassage=replay with {Plan=split with {Openings=[..split.Openings,
                new("passage",shared.Id,OpeningKind.Passage,0,1,2.1,1)]}};
            Check(BuildingFloor.NeedsEnvelope(withPassage));
            Check(BuildingFloor.Preview(withPassage).Hydraulics==null);
            try
            {
                var crossed=draft.Plan! with {Openings=[new("cut",prior.Id,OpeningKind.Window,.75,.5,1,1)]};
                RoomWalls.Rebuild(draft with {Plan=crossed});
                throw new Exception("A room edit split a physical opening.");
            }
            catch(InvalidDataException) { }
            var single=Room("Square",[new(0,0),new(4,0),new(4,4),new(0,4)]);
            var square=BuildingFloor.Empty("Wall footprint") with {Rooms=[single]};
            square=square with {Plan=RoomWalls.Rebuild(square)};
            Near(BuildingGeometry.HeatingPieces(square,single).Sum(piece=>piece.Area.Area),3.68*3.68,1e-8);
            var diagonal=Room("D",[new(0,0),new(4,0),new(3,3),new(0,3)]);
            Check(diagonal.Outline.Length==0);
            var diagonalBuilding=BuildingFloor.Empty("Diagonal") with {Rooms=[diagonal]};
            diagonalBuilding=diagonalBuilding with {Plan=RoomWalls.Rebuild(diagonalBuilding)};
            Near(BuildingFloor.Calculate(diagonalBuilding,false).Rooms.Single().AreaM2,10.5,1e-10);
            try
            {
                BuildingFloor.Calculate(diagonalBuilding,true);
                throw new Exception("Rectangular router accepted a diagonal contour.");
            }
            catch(InvalidDataException) { }
        });

        Test("GEO-06 Storeys and inherited room heights cascade from the ground datum", () =>
        {
            var seed=BuildingLayout.Default();
            var outline=new PlanBox(0,0,4,4);
            var inherited=new FloorRoom("R1","Inherited",[outline],[outline],[],20,2.5,.5,"Tile",.01,29,outline.Center)
                {InheritStoreyHeight=true};
            var own=inherited with {Id="R2",HeightM=2.2,InheritStoreyHeight=false};
            var layout=seed with {Levels=[new("UG","Basement",StoreyKind.Basement,-2.5,2.8),
                seed.Levels[0] with {HeightM=4},
                new("OG","Upper",StoreyKind.Upper,2.5,3){Draft=new([own],[],null,new(0,0),null)},
                new("DG","Attic",StoreyKind.Attic,5,2.5)]};
            layout=layout.WithChainedElevations();
            layout.Validate();
            Near(layout.Levels.Single(l=>l.Id=="UG").BaseM,-2.8,1e-10);
            Near(layout.Levels.Single(l=>l.Id=="OG").BaseM,4,1e-10);
            Near(layout.Levels.Single(l=>l.Id=="DG").BaseM,7,1e-10);
            var project=layout.ApplyRoomHeights(BuildingFloor.Empty("Height cascade") with {Rooms=[inherited]});
            Near(project.Rooms.Single().HeightM,4,1e-10);
            Near(project.Layout!.Project(project,"OG").Rooms.Single().HeightM,2.2,1e-10);
        });

        Test("GEO-03 Independently split a basement elevation profile and preserve storey drafts", () =>
        {
            var exposure=EnvelopeGeometry.SplitWall(6,-2,2,new(-3,1));
            // An unburied 1.5 m strip, a 3 m ramp averaging 1 m and a 1.5 m fully buried strip.
            Near(exposure.SoilAreaM2,6,1e-9);
            Near(exposure.AirAreaM2,6,1e-9);
            Near(EnvelopeGeometry.SplitWall(4,-3,3,new(0,0)).SoilAreaM2,12,1e-9);
            Near(EnvelopeGeometry.SplitWall(4,-3,3,new(-5,-4)).AirAreaM2,12,1e-9);
            var bungalow=Read<FloorBuilding>("bungalow.floor");
            var seed=BuildingLayout.Default();
            var layout=seed with {Levels=[..seed.Levels,new("UG","Basement",StoreyKind.Basement,-2.5,2.5)],
                Roof=new(RoofKind.Gable,35,.6,1)};
            layout.Validate();
            var model=bungalow with {Layout=layout};
            var level=layout.Project(model,"UG");
            Check(level.Rooms.Length==0);
            var room=bungalow.Rooms[0];
            var edit=level with {Rooms=[room]};
            var project=layout.Merge(model,edit,"UG");
            var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(project,EntryPoint.Json));
            Check(replay.Rooms.Length==7 && replay.Layout!.Project(replay,"UG").Rooms.Single().Id==room.Id);
            Check(BuildingFloor.Preview(replay).Hydraulics==null);
            try { BuildingFloor.Calculate(replay,false); throw new Exception("Incomplete envelope reported a heat load."); }
            catch(InvalidDataException) { }
        });

        Test("CAD-01 Read a native millimetre DWG and round-trip a calibrated plan reference", () =>
        {
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".dwg");
            try
            {
                var document=new ACadSharp.CadDocument(ACadSharp.ACadVersion.AC1032);
                document.Header.InsUnits=ACadSharp.Types.Units.UnitsType.Millimeters;
                document.Entities.Add(new ACadSharp.Entities.Line {
                    StartPoint=new(1000,2000,0), EndPoint=new(5000,3500,0)
                });
                ACadSharp.IO.DwgWriter.Write(path,document);
                var line=Drawing.Open(path).Lines.Single().Points;
                Near(line[0].X,1,1e-9);
                Near(line[1].Y,3.5,1e-9);
                var underlay=new PlanUnderlay("fixture.dwg",null,new string('0',64),new(0,0),4,1.5,1,true)
                    {Curves=[[new(0,1.5),new(4,0)]]};
                var input=BuildingFloor.Empty("Reference") with {Underlay=underlay};
                var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
                Check(replay.Underlay!.Bounds==underlay.Bounds && replay.Underlay.Curves!.Single()[1].X==4);
                BuildingFloor.Calculate(replay,false);
            }
            finally { File.Delete(path); }
        });
    }
}
