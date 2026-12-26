using System.Text.Json;
using LoopForge.Application;
using LoopForge.Core;
using LoopForge.Exchange;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void IfcCases(Action<string,Action> test)
    {
        string fixture=Path.Combine(AppContext.BaseDirectory,"rooms.ifc");
        static void Invalid(Action visit,string text)
        {
            try{visit();throw new Exception("Invalid IFC accepted · "+text);}
            catch(InvalidDataException ex){Check(ex.Message.Contains(text),ex.Message);}
        }
        test("BIM-14 Nested quarter-turn, millimetres, independent room areas, storeys and opening offsets",()=>{
            var p=IfcBuildingImport.Read(fixture);
            var src=p.IfcSource!;
            Near(src.MetresPerUnit,.001,0);
            // (10,20) m + R90(x,y) before plan Y inversion, bounding range [7,10] x [-27.2,-20].
            Near(src.OffsetM.X,7,1e-10);Near(src.OffsetM.Y,-27.2,1e-10);
            Check(p.SourceDocument==null && p.EnvelopeSource==null && p.Site==null);
            Check(p.Layout!.Levels.Length==2 && p.Rooms[0].Name=="Living" && p.Rooms[1].Name=="Bath");
            Near(p.Rooms[0].FloorAreaM2,12,1e-10);Near(p.Rooms[1].FloorAreaM2,9,1e-10);
            Near(p.Rooms[0].HeightM,2.7,1e-10);
            var upper=p.Layout.Levels[1];
            Near(upper.BaseM,3,1e-10);
            var studio=upper.Draft!.Rooms.Single();
            Near(studio.FloorAreaM2,10,1e-10); // 4 x 3 minus 2 x 1
            Near(studio.HeightM*studio.FloorAreaM2,25,1e-10);
            Check(studio.Contour!.Length==6 && studio.Outline.Length==2);
            var plan=p.Plan!;
            var shared=plan.Walls.Single(w=>w.AdjacentId!=null);
            Near(plan.WallDepth(shared),.2,1e-10);
            Near(shared.Start.Y,3.1,1e-10);
            Check(plan.Walls.Length==7 && EnvelopeReview.Inspect(p).Length==0);
            var window=plan.Openings.Single(o=>o.Kind==OpeningKind.Window);
            Near(window.WidthM,1.5,1e-10);Near(window.HeightM,1.2,1e-10);Near(window.SillM,.8,1e-10);
            Near(window.OffsetM,1.5,1e-10);
            var door=plan.Openings.Single(o=>o.Kind==OpeningKind.Door);
            Check(door.WallId==shared.Id && door.SillM==0);
            Near(door.WidthM,.9,1e-10);Near(door.HeightM,2.1,1e-10);
            Check(src.Elements.Single(e=>e.Name=="Facade").ThermalDeclaration!=null);
            Check(plan.WallTypes.All(t=>t.Assembly.ReviewedUWm2K==null));
            Check(src.Elements.Where(e=>e.Kind is "Roof" or "Slab").Sum(e=>src.Links.Count(l=>l.GlobalId==e.GlobalId))==3);
            var rebuilt=RoomWalls.Rebuild(p);
            Check(rebuilt.Openings.Length==2 && EnvelopeReview.Inspect(p with {Plan=rebuilt}).Length==0);
        });
        test("BIM-14 GEO-002 One paired wall, net door area, signed transfer and reviewed LPFG replay",()=>{
            var p=IfcBuildingImport.Read(fixture);
            // Synthetic whole U=2 for the partition, 1 for both openings. 3 x 2.7 - 0.9 x 2.1 = 6.21 m².
            p=p with {Site=new("Test","","DE","Synthetic",true),OutsideC=-10,
                Rooms=[p.Rooms[0],p.Rooms[1] with {SetpointC=24}],
                Plan=p.Plan! with {
                    WallTypes=p.Plan.WallTypes.Select(t=>t.Category==WallCategory.Interior?
                        t with {Assembly=t.Assembly with {ReviewedUWm2K=2}}:t).ToArray(),
                    Openings=p.Plan.Openings.Select(o=>o with {U=1}).ToArray()}};
            Invalid(()=>BuildingCalculation.Calculate(p),"IFC-Import");
            Check(PlanningGuide.Evaluate(p,"EG").Attention==PlanningStage.Building);
            p=p with {IfcReviewRevision=IfcReview.Revision(p)};
            var replay=Engine.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(p,Engine.Json));
            var study=BuildingCalculation.Calculate(replay);
            var results=study.Storeys[0].Study.Rooms;
            Near(results[0].Loss.AdjacentW,-57.24,1e-8);
            Near(results[1].Loss.AdjacentW,57.24,1e-8);
            Near(results[0].Loss.OpeningsW,54,1e-8);
            Check(IfcReview.Current(replay with {FlowC=44}));
            var edited=replay with {Plan=replay.Plan! with {Openings=[]}};
            Invalid(()=>BuildingCalculation.Calculate(edited),"IFC-Import");
            var facts=InputEvidence.Inspect(replay);
            Check(facts.Any(f=>f.Path.StartsWith("/ifcSource/elements/") && f.Status==EvidenceStatus.Sourced));
            Check(facts.Single(f=>f.Path=="/rooms/0/setpointC").Status==EvidenceStatus.Assumed);
        });
        test("BIM-14 CLI preserves identity, rejects invalid solids, overlapping rooms and missing units",()=>{
            var folder=Directory.CreateTempSubdirectory("loopforge-ifc-");
            try
            {
                string saved=Path.Combine(folder.FullName,"case.lpfg");
                Check(Engine.Execute(["ifc-building",fixture,saved])==0);
                var p=Engine.Parse<FloorBuilding>(File.ReadAllBytes(saved));
                var src=p.IfcSource!;
                var again=IfcBuildingImport.Read(fixture);
                Check(src.Revision==again.IfcSource!.Revision && src.Links.SequenceEqual(again.IfcSource.Links));
                Check(p.Rooms.Select(r=>r.Id).SequenceEqual(again.Rooms.Select(r=>r.Id)));
                var original=File.ReadAllText(fixture);
                var partial=Path.Combine(folder.FullName,"split.ifc");
                File.WriteAllText(partial,original.Replace("5700.,1500.","5700.,1000.")
                    .Replace("#36=IFCRECTANGLEPROFILEDEF(.AREA.,$,$,3000.,3000.)",
                             "#36=IFCRECTANGLEPROFILEDEF(.AREA.,$,$,3000.,2000.)"));
                var split=IfcBuildingImport.Read(partial);
                var inner=split.Plan!.Walls.Single(w=>w.AdjacentId!=null);
                Near(BuildingGeometry.Distance(inner.Start,inner.End),2,1e-8);
                Check(EnvelopeReview.Inspect(split).Length==0 && split.Plan.Openings.Length==2);
                void Bad(string from,string to,string reason)
                {
                    Check(original.Contains(from));
                    string file=Path.Combine(folder.FullName,"other.ifc");
                    File.WriteAllText(file,original.Replace(from,to));
                    Invalid(()=>IfcBuildingImport.Read(file),reason);
                }
                Bad("IFCUNITASSIGNMENT((#4))","IFCUNITASSIGNMENT(())","Längeneinheit");
                Bad("0000000000000000000040","0000000000000000000030","GlobalId");
                Bad("5,6,1)))","5,6,2)))","Geschlossen");
                Bad("5700.,1500.","4000.,1500.","Überlappende Räume");
                Bad("IFCEXTRUDEDAREASOLID(#44,#2,#7,2500.)","IFCEXTRUDEDAREASOLID(#44,#2,#8,2500.)","Studio");
            }
            finally{folder.Delete(true);}
        });
    }
}
