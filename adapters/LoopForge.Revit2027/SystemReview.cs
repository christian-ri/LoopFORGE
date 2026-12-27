using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using LoopForge.Core;
using LoopForge.Application;
using System.IO;
using System.Text.Json;

namespace LoopForge.Revit2027;

internal sealed partial class ModelSystem
{
    internal void Review(bool write,Action check)
    {
        var lengths=Lengths();
        var network=TwoPipe.Compile(design,lengths);
        var solved=TwoPipe.Solve(network);
        solved=solved with {Heat=BuildingDistribution.CheckReceivers(design,solved.Heat)};
        var bound=design with {Network=solved.Network,Hydraulics=solved.Balance.Result,
            DistributionStudy=solved,DistributionIssue=null};
        OperatingDelivery? delivery=null;
        var blockers=new List<string>();
        try{delivery=TemperatureOperatingPoint.CheckedDelivery(bound);}
        catch(Exception e) when(e is InvalidDataException or EngineeringException or ArgumentOutOfRangeException)
        {blockers.Add("Wärmeabgabe offen · "+e.Message);}
        var heat=delivery?.Heat??solved.Heat;
        double ReturnC(string id)=>(heat.Links.SingleOrDefault(x=>x.Id==id)?.OutletK??double.NaN)-273.15;
        var flows=solved.Balance.Result.Links.ToDictionary(x=>x.Id);
        var changes=new List<(Element Instance,string Field,string Old,string Value)>();
        var report=new List<string>();
        if(solved.Balance.Status!=Status.FEASIBLE)blockers.Add("Volumenstromtoleranz nicht erreicht.");
        if(solved.Heat.Status!=Status.FEASIBLE)blockers.Add("Energie- oder Erzeugerprüfung nicht bestanden.");
        if(design.Rooms.Any(r=>r.DeficitW>0 || r.UnroutedM2>0))blockers.Add("Fehlleistung oder unverlegte Fläche.");
        // Old manifests contain no separate pump or valve instances.
        foreach(var key in branches.Select(b=>b.Id+"-valve").Prepend("pump"))
        {
            if(!elements.TryGetValue(key,out var device))continue;
            var flow=flows[key];
            var proposal=new Dictionary<string,string>{
                ["Revision"]=revision,["Volumenstrom_l_h"]=(flow.FlowM3S*3600000).ToString("G10"),
                ["Druckverlust_Pa"]=flow.DropPa.ToString("G10"),["Status"]="Vorplanung · hydraulischer Vorschlag",
                ["Vorlauf_C"]=project.FlowC.ToString("G10")};
            if(flow.Setting!=null)proposal["Einstellung"]=flow.Setting;
            foreach(var pair in proposal)
            {
                string previous=Field(device,pair.Key).AsString()??"";
                if(previous!=pair.Value)changes.Add((device,pair.Key,previous,pair.Value));
            }
            report.Add($"{key} · {flow.FlowM3S*3600000:N2} l/h · Δp {flow.DropPa:N0} Pa · {flow.Setting}");
        }
        foreach(var id in Headers.Prepend("plant"))
        {
            var host=elements[id];
            foreach(var pair in new Dictionary<string,string>{
                ["Revision"]=revision,["Vorlauf_C"]=project.FlowC.ToString("G10"),["Ruecklauf_C"]=(id=="plant"?(heat.Links.SingleOrDefault(x=>x.Id=="plant")?.InletK??double.NaN)-273.15:ReturnC(id+"-out")).ToString("G10"),
                ["Volumenstrom_l_h"]=(flows[id=="plant"?"plant":id+"-in"].FlowM3S*3600000).ToString("G10"),
                ["Status"]="Vorplanung · hydraulischer Vorschlag"})
            {
                var old=Field(host,pair.Key).AsString()??"";
                if(old!=pair.Value)changes.Add((host,pair.Key,old,pair.Value));
            }
        }
        foreach(var b in branches)
        {
            var path=lengths[b.Id];
            var load=flows[b.Id+"-load"];
            var valve=flows[b.Id+"-valve"];
            double length=path.SupplyM+path.ReturnM+(b.Circuit?.Coil.LengthM??0);
            // HYD-009: sum only the pressure drops in series on this consumer branch.
            double pipes=flows[b.Id+"-in"].DropPa+flows[b.Id+"-out"].DropPa+(b.Circuit!=null?flows[b.Id+"-coil"].DropPa:0);
            double drop=pipes+load.DropPa+valve.DropPa;
            if(b.Circuit!=null && pipes>project.MaxDropKPa*1000)blockers.Add("Rohrdruckverlust überschritten · "+b.Id);
            var room=project.Rooms.Single(r=>r.Id==b.RoomId);
            if(heat.Links.SingleOrDefault(x=>x.Id==load.Id) is {} thermal && thermal.OutletK<=room.SetpointC+273.15)
                blockers.Add("Rücklauftemperatur prüfen · "+b.Id);
            var instance=elements[b.Id];
            void Change(string field,string value)
            {
                var old=Field(instance,field).AsString()??"";
                if(old!=value)changes.Add((instance,field,old,value));
            }
            Change("Vorlauf_C",project.FlowC.ToString("G10"));
            Change("Ruecklauf_C",ReturnC(load.Id).ToString("G10"));
            double watts=delivery==null?b.Watts:-heat.Links.Single(x=>x.Id==load.Id).HeatAddedW;
            Change("Leistung_W",watts.ToString("G10"));
            Change("Laenge_m",length.ToString("G10"));
            Change("Volumenstrom_l_h",(load.FlowM3S*3600000).ToString("G10"));
            Change("Druckverlust_Pa",drop.ToString("G10"));
            Change("Einstellung",valve.Setting!);
            Change("Revision",revision);
            Change("Status","Vorplanung · hydraulischer Vorschlag");
            report.Add($"{Name(b)} · {b.Id} · {length:N2} m · Soll {load.TargetM3S*3600000:N2} / Ist {load.FlowM3S*3600000:N2} l/h · {drop:N0} Pa · {valve.Setting}");
        }
        var header=$"{solved.Balance.Status} · {solved.Balance.Candidates} Varianten · "+
            $"{(solved.Exhaustive?"vollständige Suche":"lokale Suche")} · max. Abweichung {solved.Balance.Result.MaxRelativeError:P2}\n"+
            $"Energiebilanz {heat.Status} · "+(delivery==null?"Vorgabelasten. ":"Berechnete Wasserleistung am Betriebspunkt. Keine Messung. ")+
            "Rohrinnendurchmesser und Widerstände gemäß Projekt, Anschlusslängen aus Revit.\n"+string.Join("\n",blockers);
        var details=string.Join("\n",report);
        if(!write)
        {
            var dialog=new TaskDialog("LoopFORGE · Zweirohrnetz"){MainInstruction="Hydraulischer Abgleich",MainContent=header,
                ExpandedContent=details,CommonButtons=TaskDialogCommonButtons.Close};
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,"Netz und Prüfbericht als neue Dateien exportieren");
            if(dialog.Show()==TaskDialogResult.CommandLink1)
            {
                var picker=new Microsoft.Win32.OpenFolderDialog{Title="Zielordner wählen"};
                if(picker.ShowDialog()!=true)return;
                check();CheckEquipment();
                var folder=Path.Combine(picker.FolderName,"LoopFORGE-"+Guid.NewGuid().ToString("N")[..12]);
                Directory.CreateDirectory(folder);
                Engine.WriteNew(Path.Combine(folder,"Netz.lpfg"),JsonSerializer.Serialize(new Project(solved.Network,false),Engine.Json));
                Engine.WriteNew(Path.Combine(folder,"Abgleich.json"),JsonSerializer.Serialize(new {revision,project,solved,delivery,lengths,blockers,
                    equipment=elements.ToDictionary(x=>x.Key,x=>Fingerprint(x.Value))},Engine.Json));
                Engine.WriteNew(Path.Combine(folder,"Pruefbericht.txt"),header+"\n"+details);
                ProcedureB.Write(folder,project,bound,lengths);
                TaskDialog.Show("LoopFORGE",folder);
            }
            return;
        }
        if(blockers.Count>0)throw new InvalidDataException("Schreiben gesperrt.\n"+header);
        if(changes.Count==0){TaskDialog.Show("LoopFORGE","Keine Parameteränderungen.");return;}
        WriteField[] ReadPreview(bool original)=>changes.Select(c=>new WriteField(c.Instance.UniqueId,
            c.Instance.VersionGuid.ToString(),c.Field,original?c.Old:Field(c.Instance,c.Field).AsString()??"",c.Value)).ToArray();
        var preview=ReadPreview(true);
        string diff=string.Join("\n",changes.Select(c=>$"{c.Instance.UniqueId} · LF_{c.Field}: {c.Old} → {c.Value}"));
        if(!Confirm($"{changes.Count} Parameteränderungen übernehmen?",header+"\nNur erzeugte LoopFORGE-Bauteile. Keine Ventile am Gebäude einstellen.",details+"\n"+diff))return;
        check();
        Apply("LoopFORGE · Abgleich übernehmen",()=>{
            CheckEquipment();
            ModelSync.RequireUnchanged(preview,ReadPreview(false));
            foreach(var change in changes)Set(change.Instance,change.Field,change.Value);
        },()=>ModelSync.RequireWritten(preview,ReadPreview(false)));
        TaskDialog.Show("LoopFORGE","Berechnungsvorschläge in LF-Parameter übernommen.");
    }
}
