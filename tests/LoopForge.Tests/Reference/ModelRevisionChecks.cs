using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void ModelRevisionChecks(Action<string,Action> Test)
    {
        Test("BIM-12 Revision binding, stale results and explicit one-level refresh", () =>
        {
            static void Reject(Action action)
            {
                try {action();}catch(InvalidDataException){return;}
                throw new Exception("Stale or changed geometry accepted");
            }
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ModelElement="uid",ModelRevision="r1"};
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],SourceDocument="document",EnvelopeSource=new("L",[],[],[])};
            var live=ModelSync.Bind(input,"v1",0);
            var edited=live with {Rooms=[room with {SetpointC=22}]};
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(edited,EntryPoint.Json));
            BuildingReview.MatchSnapshot(live,saved);
            foreach(var change in new[]{room with {HeightM=4},room with {ModelRevision="r2"},room with {Outline=[]},
                room with {ModelElement="other"},room with {HeatingAreas=[new(2,2,3,1)]}})
                Reject(()=>ModelSync.CheckGeometry(saved with {Rooms=[change]}));
            var newer=ModelSync.Bind(input with {Rooms=[room with {ModelRevision="r2",HeightM=4}]},"v1",0);
            Reject(()=>BuildingReview.MatchSnapshot(newer,saved));
            Reject(()=>ModelSync.Propose(newer,saved with {SourceDocument="other"}));
            Reject(()=>ModelSync.Propose(newer,saved with {Rooms=[room with {ModelElement="other"}]}));
            var update=ModelSync.Propose(newer,saved);
            Check(update.AffectedRooms.SequenceEqual(["R"]) && !update.Candidate.ReviewedModelAssumptions);
            var revised=update.Candidate.Rooms.Single();
            Near(revised.SetpointC,22,0);
            Near(revised.FloorAreaM2*revised.HeightM,48,1e-10);
            Near(saved.Rooms.Single().HeightM,3,0);
            BuildingReview.MatchSnapshot(newer,update.Candidate);
            var dir=Directory.CreateTempSubdirectory();
            try
            {
                var notices=new ModelNotices(dir.FullName);
                var rev=ModelSync.Revision(live);
                notices.Mark(rev,["R"]);
                Reject(()=>notices.Check(saved));
                notices.Check(newer);
                notices.Revalidated(rev);
                notices.Check(saved);
            }
            finally{dir.Delete(true);}
        });
        Test("BIM-13 Reject changed parameters or identities before any write", () =>
        {
            var a=new WriteField("one","1","LF_Flow","100","90");
            var b=a with {Element="two"};
            ModelSync.RequireUnchanged([a,b],[b,a]);
            foreach(var observed in new WriteField[][]{[b],[a,a],[a,b with {Previous="110"}],
                [a,b with {Revision="2"}],[a,b with {Proposed="91"}],[a,b with {Element="three"}]})
            {
                try {ModelSync.RequireUnchanged([a,b],observed);}
                catch(InvalidDataException){continue;}
                throw new Exception("Write conflict escaped preflight");
            }
        });
        Test("BIM-13 Require full parameter readback after writing and before assimilation",()=>{
            var a=new WriteField("one","1","LF_Flow","100","90");
            var b=a with {Name="LF_Power",Proposed="200"};
            var flow=a with {Previous="90",Revision="2"};
            var power=b with {Previous="200",Revision="2"};
            ModelSync.RequireWritten([a,b],[power,flow]);
            foreach(var observed in new WriteField[][]{[],[flow],[flow,flow],[flow,b],[flow,power with {Element="other"}]})
            {
                try{ModelSync.RequireWritten([a,b],observed);}
                catch(InvalidDataException){continue;}
                throw new Exception("Partial or divergent readback accepted");
            }
        });
        Test("BIM-07 Preserve desktop room edits across a one-step G10 height round trip", () =>
        {
            var sample=Read<FloorBuilding>("bungalow.floor");
            var room=sample.Rooms[0] with {ModelElement="room",ModelRevision="v1",HeightM=3.0000000000000004};
            var capture=sample with {Rooms=[room],SourceDocument="fixture"};
            var edited=room with {Name="Badezimmer 3",SetpointC=24,AirChangesPerHour=1,HeightM=3};
            BuildingReview.MatchSnapshot(capture,capture with {Rooms=[edited]});
            void Reject(FloorRoom changed)
            {
                try {BuildingReview.MatchSnapshot(capture,capture with {Rooms=[changed]});}
                catch(InvalidDataException){return;}
                throw new Exception("Invalid room change accepted.");
            }
            Reject(edited with {ModelRevision="v2"});
            Reject(edited with {ModelElement="other"});
            Reject(edited with {Outline=[]});
            Reject(edited with {HeightM=3.001});
            Reject(edited with {HeightM=Math.BitDecrement(3d)});
            Reject(edited with {HeightM=Math.BitIncrement(room.HeightM)});
        });

        Test("BIM-07 Reject changed room identity, geometry or source model", () =>
        {
            var original=Read<FloorBuilding>("bungalow.floor") with { SourceDocument="reference-model" };
            BuildingReview.MatchSnapshot(original,original with { OutsideC=-12 });
            void RejectSnapshot(FloorBuilding changed)
            {
                try {BuildingReview.MatchSnapshot(original,changed);}
                catch(InvalidDataException){return;}
                throw new Exception("Stale room snapshot accepted.");
            }
            RejectSnapshot(original with {SourceDocument="different"});
            RejectSnapshot(original with {Rooms=[original.Rooms[0] with {ModelRevision="changed"},..original.Rooms.Skip(1)]});
            RejectSnapshot(original with {Rooms=[original.Rooms[0] with {HeightM=3},..original.Rooms.Skip(1)]});
        });
    }
}
