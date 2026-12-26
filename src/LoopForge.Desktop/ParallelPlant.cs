using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task CheckParallelPlant()
        {
            var snapshot=project;
            if(!await Form("Gemeinsame Anlage prüfen",Stack(12,
                Note("Eine Pumpe, ein Erzeuger und ein Vorlauf für alle Geschosse. Jeder Verteiler oder direkte Heizkörper hat eigene Leitungen ab der Anlage."),
                Note("Alle Längen einschließlich des Höhenwegs eingeben. Bei gemeinsamen Steigleitungen, Mischkreisen oder weiteren Pumpen ist diese Verschaltung ungeeignet.","#945017")),
                ()=>Task.FromResult(true),"Parallele Anlage berechnen"))return;
            void Guard()
            {
                if(!ReferenceEquals(project,snapshot))throw new InvalidDataException("Projekt geändert. Erneut prüfen.");
                ProjectFiles.CheckRevision(location,savedHash);
                ModelNotices.Local.Check(snapshot);
            }
            Guard();
            var design=await Task.Run(()=>BuildingDistribution.Parallel(BuildingCalculation.Calculate(snapshot)));
            Guard();
            var system=design.DistributionStudy??throw new InvalidDataException(design.DistributionIssue);
            var graph=new BuildingGraph(design);
            var pump=system.Balance.Result.Links.Single(l=>l.Id=="pump");
            var list=Stack(10,T("Alle Geschosse · parallele Anbindungen",20,Ink,true),
                Note(BuildingCalculation.DistributionLabel(system)),
                GridOf("*,10,*",Metric("Gemeinsame Pumpe",$"{pump.FlowM3S*3600000:N1} l/h",$"{-pump.DropPa/1000:N2} kPa"),new Border(),
                    Metric("Kritischer Strang",graph.Budget.Critical.BranchId,$"{graph.Budget.Critical.RequiredPa/1000:N2} kPa · ohne Regelreserve")));
            foreach(var issue in system.Heat.Diagnostics)list.Children.Add(Note(BuildingCalculation.HeatWarning(issue,system),"#945017"));
            try
            {
                var point=TemperatureOperatingPoint.Evaluate(design);
                list.Children.Add(Note($"Am Betriebspunkt · {point.HeatW:N1} W · gemeinsamer Rücklauf {point.MixedReturnC:N2} °C",Blue));
            }
            catch(InvalidDataException e){list.Children.Add(Note("Wärmeabgabe offen · "+e.Message,"#945017"));}
            list.Children.Add(Note("Die Tabelle zeigt rechnerische Ventilstufen. Die Einzelansichten der Geschosse bleiben getrennte Vergleichsrechnungen. Keine Freigabe."));
            const string widths="2*,*,*,*,*";
            list.Children.Add(GridOf(widths,new[]{"Geschoss · Strang","Soll l/h","Vorher","Nachher","Stufe"}.Select(x=>(Control)T(x,12,Muted,true)).ToArray()));
            foreach(var path in graph.Budget.Paths)
            {
                var load=system.Balance.Result.Links.Single(l=>l.Id==path.BranchId+"-load");
                var before=system.Balance.Baseline?.Links.Single(l=>l.Id==load.Id);
                var valve=system.Balance.Result.Links.Single(l=>l.Id==path.BranchId+"-valve");
                list.Children.Add(GridOf(widths,T(path.BranchId,13,Ink,true),T($"{path.TargetM3S*3600000:N2}",13),
                    T((before?.FlowM3S*3600000)?.ToString("N2")??"–",13),T($"{load.FlowM3S*3600000:N2}",13),T(valve.Setting??"–",13)));
            }
            var window=new Window{Title="Gesamtanlage · Vorplanung",Width=800,Height=580,MinWidth=650,MinHeight=400,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=B(Paper)};
            list.Margin=new(20);
            window.Content=new ScrollViewer{Content=list};
            await window.ShowDialog(owner);
        }
    }
}
