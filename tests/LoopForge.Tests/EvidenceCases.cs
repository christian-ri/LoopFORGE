using System.Text.Json;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void EvidenceCases(Action<string,Action> test)
    {
        static void Deny(Action action)
        {
            try {action();}
            catch(InvalidDataException){return;}
            throw new Exception("Invalid evidence accepted.");
        }

        // EVD-02 independent reference. 200 W / (4000 J/(kg K) * 10 K) = .005 kg/s.
        // At rho=1000 this is 18 l/h. 25 Pa each at source and receiver, 1000 Pa at Kv=.18.
        // Poiseuille for two 1 m x 20 mm legs at 1 mPa s gives 2.54647908947 Pa.
        var box=new PlanBox(0,0,3,2);
        var room=new FloorRoom("R","Room",[box],[],[],20,3,0,"Tile",.01,29,box.Center)
        {
            Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,1e12)){Layout=new(1,false,1,.6,.1)},
            ExternalLoad=new(200,"Synthetic"),LoadInputs=new(0,0,"Synthetic")
        };
        var p=BuildingFloor.Empty("<Demo>") with {Rooms=[room],FlowC=45,ReturnC=35,Fluid=new(1000,.001,4000),
            Distribution=new("Synthetic",1052.54647908947,0,1e12,500,.001,.02,0,0,0,0,[new("A",.09),new("B",.18)],[]),
            DistributionLeads=[new("EG","R-HK01",1,1)],
            ProcedureB=new(ResidentialForm.IndividualMeasure,"<script>alert(0)</script>","Synthetic","Test","Fixture",
                true,1.3,false,null,"Synthetic only")};

        test("EVD-01 Project fields, omission, evidence binding and stale edits",()=>{
            var facts=InputEvidence.Inspect(p);
            Check(facts.Select(f=>f.Path).Distinct().Count()==facts.Length);
            InputFact At(string key)=>facts.Single(f=>f.Path==key);
            Check(At("/rooms/0/loadInputs/bridgeWK").Value=="0");
            Check(At("/rooms/0/setpointC").Value=="20");
            Check(At("/procedureB/differentialController").Value=="false");
            Check(At("/circuitObjective").Value!=null);
            Check(!facts.Any(f=>f.Path.EndsWith("/floorAreaM2") || f.Path.EndsWith("/resistance")));
            var missing=InputEvidence.Inspect(p with {Rooms=[room with {LoadInputs=null}]});
            var bridge=missing.Single(f=>f.Path=="/rooms/0/loadInputs/bridgeWK");
            Check(bridge.Value==null && bridge.Status==EvidenceStatus.Assumed);
            Deny(()=>InputEvidence.Update(missing,[bridge],EvidenceStatus.Reviewed,"X","Y"));
            var selected=At("/rooms/0/setpointC");
            Deny(()=>InputEvidence.Update(facts,[selected],EvidenceStatus.Sourced," ",null));
            Deny(()=>InputEvidence.Update(facts,[selected],EvidenceStatus.Reviewed,"Ref"," "));
            var marks=InputEvidence.Update(facts,[selected,At("/flowC")],EvidenceStatus.Reviewed,"Synthetic","Inspector");
            var saved=Engine.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(p with {Evidence=marks},Engine.Json));
            var current=InputEvidence.Inspect(saved);
            Check(current.Count(f=>f.Status==EvidenceStatus.Reviewed && f.Reviewer=="Inspector")==2);
            Deny(()=>InputEvidence.Inspect(saved with {Evidence=[marks[0],marks[0]]}));
            foreach(var replacement in new[]{room with {SetpointC=22},room with {Id="New"}})
            {
                var changed=InputEvidence.Inspect(saved with {Rooms=[replacement]});
                var invalid=changed.Single(f=>f.Path==selected.Path);
                Check(invalid.Outdated && invalid.Status==EvidenceStatus.Assumed && invalid.Reviewer==null);
                Check(changed.Single(f=>f.Path=="/flowC").Status==EvidenceStatus.Reviewed);
                Deny(()=>InputEvidence.Update(changed,[selected],EvidenceStatus.Sourced,"Ref",null));
            }
            var bound=ModelSync.Bind(p with {SourceDocument="Doc",EnvelopeSource=new("L",[],[],[]),
                Rooms=[room with {ModelElement="ID",ModelRevision="1"}]},"level",0);
            var captured=InputEvidence.Inspect(bound);
            Check(captured.Single(f=>f.Path=="/envelopeSource/frame/elevationM").Status==EvidenceStatus.Sourced);
            Check(captured.Single(f=>f.Path==selected.Path).Status==EvidenceStatus.Assumed);
        });
        test("EVD-01 Network evidence does not alter the physical design digest",()=>{
            var network=new Project(Read<Network>("two-pipe"),true);
            var facts=InputEvidence.Inspect(network);
            var item=facts.First(f=>f.Path.EndsWith("/diameterM"));
            var changed=network with {Evidence=InputEvidence.Update(facts,[item],EvidenceStatus.Sourced,"Synthetic",null)};
            var baseline=Engine.Calculate(network);
            var rerun=Engine.Calculate(changed);
            Check(rerun.DesignSha256==baseline.DesignSha256 && rerun.InputSha256==baseline.InputSha256);
            Check(InputEvidence.Inspect(rerun.Original).Single(i=>i.Path==item.Path).Status==EvidenceStatus.Sourced);
        });
        test("EVD-02 Draft, VdZ pump, computed return, valve and loss at 18 l/h",()=>{
            Near(ProcedureB.HeadM(19613.3,1000),2,1e-12);
            Deny(()=>ProcedureB.HeadM(1,0));Deny(()=>ProcedureB.HeadM(-1,998));
            var inputs=InputEvidence.Inspect(p);
            var revised=p with {Evidence=InputEvidence.Update(inputs,inputs.Where(x=>!string.IsNullOrWhiteSpace(x.Value)),
                EvidenceStatus.Reviewed,"Synthetic","Inspector")};
            var study=BuildingFloor.Calculate(revised);
            var d=ProcedureB.Create(revised,study);
            Check(d.Status=="DRAFT" && d.Assumed==0 && !d.NormProfileValidated && d.OpenItems.Any(x=>x.Contains("Normprofil")));
            var circuit=d.Circuit!;
            Near(circuit.SolvedLh,18,1e-5);
            Near(circuit.TargetLh,18,1e-10);
            Near(circuit.PumpHeadM,.10732987096403668,1e-10);
            Near(circuit.ReturnC!.Value,35,1e-5);
            Near(d.Form.FillPressureBar!.Value,1.3,0);
            Deny(()=>ProcedureB.Create(revised with {FlowC=50},study));
            Near(d.Rooms.Single().AreaM2,6,0);
            Near(d.Rooms.Single().LoadW,200,0);
            var outlet=d.Outlets.Single();
            Near(outlet.ValveDropPa,1000,.001);
            Near(outlet.BranchDropPa,1027.54647908947,.001);
            Check(outlet.BeforeSetting=="A" && outlet.ProposedSetting=="B" && outlet.BeforeLh<outlet.SolvedLh);
            var folder=Directory.CreateTempSubdirectory();
            try
            {
                ProcedureB.Write(folder.FullName,revised,study);
                string FileText(string file)=>File.ReadAllText(Path.Combine(folder.FullName,file));
                var html=FileText("verfahren-b.html");
                Check(html.Contains("ENTWURF") && html.Contains("&lt;script&gt;") && !html.Contains("<script>"));
                using var data=JsonDocument.Parse(FileText("verfahren-b.json"));
                Check(data.RootElement.GetProperty("status").GetString()=="DRAFT");
                Check(!data.RootElement.GetProperty("normProfileValidated").GetBoolean());
                using var evidence=JsonDocument.Parse(FileText("evidence.json"));
                Check(evidence.RootElement.GetProperty("inputs").GetArrayLength()==inputs.Length);
            }
            finally{folder.Delete(true);}
        });
        test("EVD-02 Revit lengths must match solved paths and stay separate from entered leads",()=>{
            var snapshot=ModelSync.Bind(p with {SourceDocument="Doc",EnvelopeSource=new("L",[],[],[]),
                Rooms=[room with {ModelElement="ID",ModelRevision="1"}]},"level",0);
            var study=BuildingFloor.Calculate(snapshot);
            var folder=Directory.CreateTempSubdirectory();
            try
            {
                var lengths=new Dictionary<string,LeadPair>{{"R-HK01",new(2,1)}};
                Deny(()=>ProcedureB.Write(folder.FullName,snapshot,study,lengths));
                lengths["R-HK01"]=new(1,1);
                ProcedureB.Write(folder.FullName,snapshot,study,lengths);
                using var evidence=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder.FullName,"evidence.json")));
                var facts=evidence.RootElement.GetProperty("inputs").EnumerateArray().ToArray();
                var native=facts.Where(x=>x.GetProperty("path").GetString()!.StartsWith("/revitLeads/")).ToArray();
                Check(native.Length==2 && native.All(x=>x.GetProperty("status").GetString()=="Sourced"));
                Check(facts.Any(x=>x.GetProperty("path").GetString()=="/distributionLeads/0/supplyM"));
            }
            finally{folder.Delete(true);}
        });
        test("EVD-02 One combined draft and no setting when flow tolerance hides a thermal deficit",()=>{
            var building=ParallelFixture();
            var system=BuildingDistribution.Parallel(BuildingCalculation.Calculate(building));
            var draft=ProcedureB.Create(building,system);
            Check(draft.Status=="DRAFT" && draft.Circuit?.Level=="Gesamt" && draft.Outlets.Length==2);
            Check(draft.Rooms.Select(r=>r.Level).ToHashSet().SetEquals(["U","EG"]));
            Near(draft.Circuit!.SolvedLh,36,1e-5);
            Near(draft.Circuit.ReturnC!.Value,35,1e-5);
            Near(draft.Outlets.Sum(x=>x.PredictedWaterW!.Value),400,1e-5);
            Check(draft.Outlets.All(o=>o.ProposedSetting=="A"));
            Deny(()=>ProcedureB.Create(building with {FlowC=46},system));
            var under=p with {Distribution=p.Distribution! with {
                ShutoffPa=674.03718327158,Tolerance=.25,RadiatorSettings=[new("A",.18)]}};
            var d=ProcedureB.Create(under,BuildingFloor.Calculate(under));
            Check(d.Circuit!.HydraulicStatus==Status.FEASIBLE && d.Circuit.ThermalStatus==Status.NOT_VERIFIED &&
                d.Circuit.ReturnC==null && d.Outlets.Single().ProposedSetting==null &&
                d.Outlets.Single().PredictedWaterW==null && d.OpenItems.Any(x=>x.Contains("Wärmeabgabe")));
        });
        test("EVD-02 Incomplete and infeasible hydraulics never imply an installed setting",()=>{
            var incomplete=p with {DistributionLeads=null,ProcedureB=null};
            var empty=ProcedureB.Create(incomplete,BuildingFloor.Calculate(incomplete));
            Check(empty.Circuit==null && empty.Outlets.Length==0 && empty.Form.FillPressureBar==null);
            var cold=p with {Distribution=p.Distribution! with {ShutoffPa=50}};
            var d=ProcedureB.Create(cold,BuildingFloor.Calculate(cold));
            Check(d.Circuit!.ThermalStatus!=Status.FEASIBLE && d.Circuit.ReturnC==null &&
                d.Outlets.Single().ProposedSetting==null && d.Status=="DRAFT");
        });
    }
}
