using Avalonia.Controls;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task CheckPlantDuty()
        {
            var snapshot=project;
            var files=await owner.StorageProvider.OpenFilePickerAsync(new(){
                Title="Lokales Anlagenprofil wählen · Steigleitungen, Mischer und Lastfälle",
                FileTypeFilter=[new FilePickerFileType("Anlagenprofil"){Patterns=["*.json"]}]});
            if(files.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
            var report=await Task.Run(()=>Engine.LocalPlant(Engine.PlantNetwork(snapshot),path));
            if(!ReferenceEquals(project,snapshot))throw new InvalidDataException("Projekt wurde geändert. Erneut prüfen.");
            ProjectFiles.CheckRevision(location,savedHash);
            ModelNotices.Local.Check(snapshot);
            var view=Stack(10,T("Anlage · alle Geschosse",20,Ink,true),Note(report.Evidence?.VerificationReference??"Projektkennwerte · ohne Geräteprüfung"),
                Note("Vorgegebene Wärmeentnahme je Lastfall. Die Prüfung verändert keine Einstellungen im Projekt. Keine Freigabe."),
                Note(report.Status==Status.INFEASIBLE?"Mindestens ein Grenzwert oder Sollwert wurde verfehlt.":"Vorplanung · Betriebsgrenzen und Leistung prüfen.","#945017"));
            if(report.Status==Status.INSUFFICIENT_DATA)view.Children.Add(Note("Thermische Daten oder Betriebszustand fehlen.","#945017"));
            foreach(var b in report.Budgets)
                view.Children.Add(Note($"{b.ValveId} · {b.Preset} · Autorität {b.DesignAuthority?.ToString("P1")??"offen"} · verfügbar {b.AvailableForValvePa:N0} Pa · Rest {b.ResidualPa:N0} Pa"));
            foreach(var point in report.Partial.Prepend(report.Design))
            {
                view.Children.Add(T(point==report.Design?"Auslegung":point.Name,17,Ink,true));
                foreach(var pump in report.Network.Links.OfType<Pump>())
                {
                    var q=point.Solution.Links.Single(l=>l.Id==pump.Id);
                    string power=point.PumpInputW.TryGetValue(pump.Id,out var watts)?$" · {watts:N2} W elektrisch":"";
                    view.Children.Add(Note($"{pump.Id} · {q.FlowM3S*3600000:N1} l/h · {-q.DropPa/1000:N2} kPa{power}"));
                }
                foreach(var m in point.Mixing)
                    view.Children.Add(Note($"{m.Id} · Mischtemperatur {m.MixedK-273.15:N2} °C · Soll {m.TargetK-273.15:N2} °C",m.WithinTolerance?Blue:"#945017"));
                foreach(var f in point.Solution.Links.Where(f=>f.TargetM3S.HasValue))
                    view.Children.Add(Note($"{f.Id} · Soll {f.TargetM3S*3600000:N1} l/h · Ist {f.FlowM3S*3600000:N1} l/h · Abweichung {f.RelativeError:P1}"));
                foreach(var issue in point.Violations)
                    view.Children.Add(Note($"{issue.Component} · {issue.Quantity} · {issue.Actual:G5} · Grenze {issue.Limit:G5} · Differenz {issue.Difference:G5}","#945017"));
                foreach(var issue in point.Violations)
                    view.Children.Add(Note(issue.Quantity switch {
                        "bypassM3S"=>"Kurzschlussstrecken und erforderlichen Mindestumlauf prüfen.",
                        "targetFlowM3S" or "availablePa"=>"Ventilstufe und Differenzdruck am Strang prüfen.",
                        "velocityMS" or "gradientPaM"=>"Rohrdurchmesser und Leitungsverluste prüfen.",
                        "flowM3S" or "speedRatio" or "hydraulicPowerW"=>"Drehzahl, Pumpenrichtung und Mindeststrom prüfen.",
                        _=>"Betriebsgrenzen und gewählte Regelung prüfen."}));
                foreach(var issue in point.Heat.Diagnostics)view.Children.Add(Note(issue.Message,"#945017"));
            }
            await Form("Steigleitungen und Teillast",view,()=>Task.FromResult(true),"Schließen");
        }
    }
}
