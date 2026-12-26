using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

public sealed record BalanceRoom(string Level,string Id,string Name,double AreaM2,double SetpointC,double LoadW,
    string? ExternalReference,double EmitterTargetW,double? DeficitW);
public sealed record BalanceOutlet(string RoomId,string Id,string? Header,bool Floor,double DutyW,double TargetLh,
    double SolvedLh,double? BeforeLh,double? ReturnC,double BranchDropPa,double ValveDropPa,
    string? BeforeSetting,string? ProposedSetting)
{
    public double? PredictedWaterW {get;init;}
}
public sealed record FormCircuit(string Level,bool TwoPipeRadiators,bool Underfloor,double SupplyC,double? ReturnC,
    double TargetLh,double SolvedLh,double PumpGainPa,double PumpHeadM,double DensityKgM3,string CriticalBranch,
    double MinimumPathPa,Status HydraulicStatus,Status ThermalStatus);
public sealed record ProcedureBDraft(string Project,ProcedureBInputs Form,string? Municipality,double OutsideC,
    string LengthSource,BalanceRoom[] Rooms,BalanceOutlet[] Outlets,FormCircuit? Circuit,
    int Assumed,int Sourced,int Reviewed,string[] OpenItems)
{
    // EVD-02. Project JSON, a reviewer name and a converged solve cannot validate a standards profile.
    public string Method=>"B";
    public string Status=>"DRAFT";
    public bool NormProfileValidated=>false;
    public string FormReference=>Form.Form==ResidentialForm.IndividualMeasure
        ? "https://files.vdzev.de/pdfs/hydraulischer-abgleich-einzelmassnahme/VDZ_Formular_HydrAbgleich_Einzelmassnahme_BEG.pdf"
        : Form.Form==null?"https://vdzev.de/service/formulare-hydraulischer-abgleich/"
        : "https://files.vdzev.de/pdfs/hydraulischer-abgleich-effizienzhaus/VDZ_Formular_HydrAbgleich_Effizienzhaus_BEG.pdf";
}

public static partial class ProcedureB
{
    // EVD-02, HYD-001, PLANT-001. Positive head at the actual operating point, constant density.
    public static double HeadM(double gainPa,double densityKgM3)
    {
        if(!double.IsFinite(gainPa) || gainPa<0 || !double.IsFinite(densityKgM3) || densityKgM3<=0 ||
            !double.IsFinite(gainPa/densityKgM3/9.80665))throw new InvalidDataException("Förderdruck oder Dichte ungültig.");
        return gainPa/densityKgM3/9.80665;
    }

    public static ProcedureBDraft Create(FloorBuilding project,BuildingFloorResult study)=>
        Build(project,[new(study.StoreyId??BuildingLayout.GroundId,"",0,study)],InputEvidence.Inspect(project),false);

    static ProcedureBDraft Build(FloorBuilding project,StoreyHeatLoad[] levels,InputFact[] inputs,bool native)
    {
        ModelSync.CheckGeometry(project);
        ModelNotices.Local.Check(project);
        var open=new List<string>{"Deutsches Normprofil fehlt · Heizlast, Heizflächen und Abgleich nicht normativ validiert."};
        var form=project.ProcedureB??new();
        int assumed=inputs.Count(f=>f.Status==EvidenceStatus.Assumed && f.Value!=null);
        int sourced=inputs.Count(f=>f.Status==EvidenceStatus.Sourced);
        int reviewed=inputs.Count(f=>f.Status==EvidenceStatus.Reviewed);
        if(assumed>0)open.Add($"{assumed} Annahmen mit Quelle belegen.");
        if(sourced>0)open.Add($"{sourced} belegte Eingaben fachlich prüfen.");
        if(inputs.Any(x=>x.Outdated))open.Add("Veraltete Belege erneut prüfen.");
        if(project.Site is not {Assumed:false})open.Add("Standort und Auslegungstemperatur bestätigen.");
        if(form.Form==null)open.Add("VdZ-Formular auswählen.");
        if(new[]{form.Applicant,form.Address,form.SiteAddress,form.Contractor}.Any(string.IsNullOrWhiteSpace))
            open.Add("Antragsteller, Adressen und Fachbetrieb ergänzen.");
        if(form.VesselChecked!=true || form.FillPressureBar is not >0)
            open.Add("Ausdehnungsgefäß und gemessenen Fülldruck vor Ort prüfen.");
        if(form.DifferentialController==null || form.DifferentialController==true && string.IsNullOrWhiteSpace(form.ControllerDetails))
            open.Add("Differenzdruckregler und ggf. Einstellwerte klären.");
        if(project.EnvelopeSource!=null && !project.ReviewedModelAssumptions)open.Add("Revit-Hülle und Annahmen prüfen.");
        bool parallel=levels.Length==1 && levels[0].Study.Rooms.Any(r=>r.NetworkLevel!=null);
        if(parallel)
        {
            if(project.Layout is not {Levels.Length:>1} layout || levels[0].Study.Rooms.Any(r=>r.NetworkLevel==null) ||
                !layout.Levels.Select(l=>l.Id).ToHashSet().SetEquals(levels[0].Study.Rooms.Select(r=>r.NetworkLevel!)))
                throw new InvalidDataException("Geschosse der gemeinsamen Anlage unvollständig.");
            open.Add("Gemeinsame Anlage · separate Vor- und Rückläufe ab der Anlage für alle Geschosse vor Ort prüfen.");
        }
        else if(project.Layout?.Levels.Length>1)open.Add("Keine geschossübergreifende Pumpenauslegung. Teilnetze gemeinsam prüfen.");
        var rooms=new List<BalanceRoom>();
        var outlets=new List<BalanceOutlet>();
        FormCircuit? circuit=null;
        foreach(var level in levels)
        {
            var study=level.Study;
            var expected=parallel?project:project.Layout?.Project(project,level.Id)??project;
            if(!study.DesignAttempted)expected=expected with {CircuitObjective=study.Input.CircuitObjective};
            if(!ReferenceEquals(expected,study.Input) && JsonSerializer.Serialize(expected,Engine.Json)!=
                JsonSerializer.Serialize(study.Input,Engine.Json))
                throw new InvalidDataException("Abweichende Eingaben · Geschoss erneut berechnen.");
            foreach(var r in study.Rooms)
            {
                string roomLevel=r.NetworkLevel??level.Id;
                string name=roomLevel+" · "+r.Input.Name;
                rooms.Add(new(roomLevel,r.Input.Id,r.Input.Name,r.AreaM2,r.Input.SetpointC,r.DesignLoadW,
                    r.Input.ExternalLoad?.Reference,r.EmitterTargetW,study.DesignAttempted?r.DeficitW:null));
                if(r.EnvelopeWarning!=null)open.Add(name+" · "+r.EnvelopeWarning);
                if(r.MissingBridge || r.MissingPickup)open.Add(name+" · "+RoomDefaults.Missing(r.Input));
                if(r.Input.ExternalLoad!=null)open.Add(name+" · Externes Heizlastdokument prüfen.");
                if(study.DesignAttempted && (r.DeficitW>0 || r.RoutingIssue!=null || r.UnroutedM2>0 || r.Runs.Any(x=>!x.CorridorRouted)))
                    open.Add(name+" · Leistung und Verlegung prüfen.");
            }
            if(study.DistributionStudy is not {} solved)
            {
                open.Add(level.Id+" · "+(study.DistributionIssue??"Heizflächen und Zweirohrnetz auslegen."));
                continue;
            }
            if(levels.Length!=1)throw new InvalidDataException("Nur ein berechnetes Teilnetz je Abgleich.");
            var paths=DistributionPaths.Analyze(study);
            var flow=solved.Balance.Result.Links.ToDictionary(x=>x.Id);
            var before=solved.Balance.Baseline?.Links.ToDictionary(x=>x.Id);
            OperatingDelivery? prediction=null;
            try{prediction=TemperatureOperatingPoint.CheckedDelivery(study);}
            catch(Exception e) when(e is InvalidDataException or EngineeringException or ArgumentOutOfRangeException)
            {open.Add("Wärmeabgabe prüfen · "+e.Message);}
            var heat=prediction?.Heat.Links.ToDictionary(x=>x.Id);
            bool thermal=prediction!=null;
            bool feasible=thermal && solved.Balance.Status==Status.FEASIBLE;
            if(!feasible)open.Add("Hydraulik oder Energiebilanz unzulässig. Diagnosewerte nicht übernehmen.");
            if(!solved.Exhaustive)open.Add("Lokale Ventilsuche · Alternativen prüfen.");
            bool excessiveDrop=false;
            foreach(var b in TwoPipe.Branches(study))
            {
                string id=b.Id;
                var load=flow[id+"-load"];
                var valve=flow[id+"-valve"];
                double pipe=flow[id+"-in"].DropPa+flow[id+"-out"].DropPa+(b.Circuit!=null?flow[id+"-coil"].DropPa:0);
                if(b.Circuit!=null && pipe>study.Input.MaxDropKPa*1000)
                {
                    excessiveDrop=true;
                    open.Add(id+" · Rohrdruckverlust überschritten.");
                }
                // HYD-009, THM-002/003. Exclude common plant and header from local series losses.
                outlets.Add(new(b.RoomId,id,b.Header,b.Circuit!=null,b.Watts,
                    paths.Paths.Single(p=>p.BranchId==id).TargetM3S*3600000,load.FlowM3S*3600000,
                    before?[load.Id].FlowM3S*3600000,heat?[load.Id].OutletK-273.15,
                    pipe+valve.DropPa+load.DropPa,valve.DropPa,before?[valve.Id].Setting,feasible?valve.Setting:null)
                    {PredictedWaterW=-heat?[load.Id].HeatAddedW});
            }
            // One common pump and mixed return. A manifold outlet is not a separate pump circuit.
            if(study.CalculationState!="Calculated" || excessiveDrop)
            {
                outlets=outlets.Select(o=>o with {ProposedSetting=null}).ToList();
                open.Add("Keine Ventilübernahme vor Klärung von Verlegung, Leistung und Hydraulik.");
            }
            var pump=flow["pump"];
            double gain=-pump.DropPa;
            var density=solved.Network.Fluid.DensityKgM3;
            circuit=new(parallel?"Gesamt":level.Id,outlets.Any(b=>!b.Floor),outlets.Any(b=>b.Floor),study.Input.FlowC,
                heat?["plant"].InletK-273.15,outlets.Sum(x=>x.TargetLh),pump.FlowM3S*3600000,
                gain,HeadM(gain,density),density,paths.Critical.BranchId,paths.Critical.RequiredPa,
                solved.Balance.Status,thermal?Status.FEASIBLE:solved.Heat.Status==Status.FEASIBLE?Status.NOT_VERIFIED:solved.Heat.Status);
        }
        open.Add("Ausführung, Ventileinstellungen und Übergabe durch den Fachbetrieb vor Ort bestätigen.");
        return new(project.Name,form,project.Site?.Municipality,project.OutsideC,native?"Revit":"Project",
            [..rooms],[..outlets],circuit,assumed,sourced,reviewed,[..open]);
    }

    public static void Write(string directory,FloorBuilding project,BuildingFloorResult study,
        IReadOnlyDictionary<string,LeadPair>? nativeLengths=null)
    {
        var facts=InputEvidence.Inspect(project).ToList();
        if(nativeLengths!=null)
        {
            if(project.EnvelopeSource?.Frame==null || study.DistributionStudy==null)
                throw new InvalidDataException("Revit-Stand und berechnetes Netz fehlen.");
            var compiled=TwoPipe.Compile(study,nativeLengths);
            if(!compiled.Links.OfType<Pipe>().SequenceEqual(study.DistributionStudy.Network.Links.OfType<Pipe>()) ||
                nativeLengths.Count*2!=compiled.Links.OfType<Pipe>().Count(x=>x.Id.EndsWith("-in",StringComparison.Ordinal) ||
                    x.Id.EndsWith("-out",StringComparison.Ordinal)))
                throw new InvalidDataException("Revit-Anbindelängen und berechnetes Netz weichen ab.");
            // Capture measured model paths separately from manual leads. They are not field measurements.
            foreach(var (id,pair) in nativeLengths.OrderBy(x=>x.Key,StringComparer.Ordinal))
            {
                foreach(var (name,value) in new[]{("supplyM",pair.SupplyM),("returnM",pair.ReturnM)})
                {
                    string path="/revitLeads/"+id.Replace("~","~0").Replace("/","~1")+"/"+name;
                    var text=JsonSerializer.Serialize(value);
                    facts.Add(new(path,text,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path+"\n"+text))),
                        EvidenceStatus.Sourced,"Revit · "+project.SourceDocument+" · "+id,null,null,false));
                }
            }
        }
        Save(directory,project,[new(study.StoreyId??BuildingLayout.GroundId,"",0,study)],[..facts],nativeLengths!=null);
    }

    public static void Write(string directory,BuildingHeatLoadResult load)=>
        Save(directory,load.Input,load.Storeys,InputEvidence.Inspect(load.Input),false);

    static void Save(string directory,FloorBuilding project,StoreyHeatLoad[] levels,InputFact[] inputs,bool native)
    {
        var draft=Build(project,levels,inputs,native);
        InputEvidence.Write(directory,inputs);
        Engine.WriteNew(Path.Combine(directory,"verfahren-b.json"),JsonSerializer.Serialize(draft,Engine.Json));
        Engine.WriteNew(Path.Combine(directory,"verfahren-b.html"),Render(draft));
    }
}
