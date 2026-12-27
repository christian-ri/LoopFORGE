using System.IO;
using System.Windows;
using System.Windows.Controls;
using LoopForge.Application;
using LoopForge.Core;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

internal sealed partial class HeatingWindow
{
    async Task Calculate(bool design)
    {
        if(design)CheckZones();
        if(!ready)return;
        CheckFile();
        notice.ClearValue(TextBlock.ForegroundProperty);
        notice.Text="LoopFORGE berechnet das Projekt …";
        var snapshot=project;
        rooms.ItemsSource=null;
        result=null;
        loadReport=null;
        export.IsEnabled=false;
        var loadsResult=await Task.Run(()=>BuildingCalculation.Calculate(snapshot));
        result=design?await Task.Run(()=>BuildingCalculation.Design(loadsResult,null)):
            BuildingCalculation.Select(loadsResult,null).Study;
        if(!design)loadReport=loadsResult;
        CheckFile();
        Display(result,design);
    }

    void Display(BuildingFloorResult result,bool design)
    {
        export.IsEnabled=true;
        var prediction=PlanningGuide.Delivery(result);
        rooms.ItemsSource=result.Rooms.Select(r=>new { Raum=r.Input.Name,Abschätzung_W=r.EstimateAvailable?Math.Round(r.Loss.LoadW):(double?)null,Hinweis=r.EnvelopeWarning,
            Heizlast_W=Math.Round(r.DesignLoadW),Ziel_W=Math.Round(r.EmitterTargetW),Bedarf_HK_W=design?r.RadiatorTargetW:(double?)null,Kreise=r.Runs.Length,
            Boden_W=design?Math.Round(r.AvailableW):(double?)null,
            Zuschläge=RoomDefaults.Missing(r.Input),Auslegung_HK_W=design?r.HeatingResult?.RadiatorDutyW:null,
            Überschuss_HK_W=design?r.HeatingResult?.RadiatorExcessW:null,
            Hinweis_HK=design?r.HeatingResult?.Issue:null,Heizkörper_W=design?r.HeatingResult?.RadiatorAvailableW:null,
            Bodenanteil_W=design?r.FloorCreditedW:(double?)null,
            Heizkörperbeitrag_W=design?r.RadiatorContributionW:(double?)null,
            Deckung_Prozent=design?r.CoverageFraction*100:null,
            Betriebspunkt_W=prediction.Find(r.Input.Id)?.UsefulW,
            Betriebspunkt_Fehlleistung_W=prediction.Find(r.Input.Id)?.DeficitW,
            Reserve_W=design?r.CombinedReserveW:(double?)null,
            Fehlleistung_W=design?Math.Round(r.DeficitW):(double?)null }).ToArray();
        notice.Text=(prediction.Problem??BuildingCalculation.StatusLabel(result))+" · Berechnungsergebnisse dienen der Vorplanung.";
    }

    async Task CompareTemperature()
    {
        CheckFile();CheckZones();
        var picker=new OpenFileDialog{Title="Temperaturpaare und optionales lokales Kennfeld",
            Filter="Temperaturstudie|*.heatpump.json|JSON|*.json"};
        if(picker.ShowDialog(this)!=true)return;
        var request=Engine.Parse<TemperatureRequest>(Engine.Read(picker.FileName));
        var input=project;
        notice.Text="Temperaturen und Netz mit den Anbindelängen des Projekts prüfen …";
        var report=await Task.Run(()=>TemperatureSearch.Compare(input,request));
        CheckFile();
        var dialog=new Window{Owner=this,Title="Vorlauftemperaturen · Vorplanung",Width=800,Height=510,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new DockPanel{Margin=new(16)};
        var note=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,12),
            Text="Anbindelängen aus der Projektdatei. Native Leitungen nach der Auswahl erneut prüfen. "+string.Join(" ",report.Limitations)};
        DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);
        var list=new ListBox();
        foreach(var trial in report.Trials)
        {
            string label=$"{trial.Pair.SupplyC:G}/{trial.Pair.ReturnC:G} °C"+(trial.Baseline?" · Aktuell":"")+
                (trial.Pair==report.LowestSupply?" · Niedrigster Vorlauf":"")+
                (trial.Pair==report.LeastElectricity?" · Geringste elektrische Leistung":"");
            string details=trial.Problem??string.Join(" · ",trial.Storeys.Select(d=>
                $"{d.Level} · {d.FlowM3S*3600000:N1} l/h · Rücklauf {d.MixedReturnC:N2} °C · hydraulisch {d.PumpHydraulicW:N3} W"));
            if(trial.Electricity is {} watts)details+=$" · elektrisch {watts.TotalW:N2} W";
            list.Items.Add(new ListBoxItem{Content=new TextBlock{Text=label+"\n"+details,TextWrapping=TextWrapping.Wrap},
                Tag=trial,IsEnabled=trial.Eligible && !trial.Baseline,Padding=new(8)});
        }
        var accept=new Button{Content="Temperaturen in Planung übernehmen",Padding=new(10),IsEnabled=false};
        list.SelectionChanged+=(_,_)=>accept.IsEnabled=list.SelectedItem!=null;
        accept.Click+=(_,_)=>dialog.DialogResult=true;
        DockPanel.SetDock(accept,Dock.Bottom);panel.Children.Add(accept);panel.Children.Add(list);
        dialog.Content=panel;
        if(dialog.ShowDialog()!=true || list.SelectedItem is not ListBoxItem {Tag:TemperatureTrial selected})return;
        CheckFile();
        project=TemperatureSearch.Select(project,report,selected.Pair);
        ShowProject();
        await Calculate(true);
    }

    async Task Export()
    {
        CheckFile();
        if(result is not {} calculated)throw new InvalidDataException("Vor dem Export zuerst die Heizlast berechnen und offene Eingaben prüfen.");
        var picker=new OpenFolderDialog { Title="Übergeordneten Ordner für den Bericht wählen" };
        if(picker.ShowDialog(this)!=true)return;
        CheckFile();
        string folder=Path.Combine(picker.FolderName,"LoopFORGE-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
        if(loadReport is {} report)await Task.Run(()=>BuildingExport.WriteHeatLoad(report,folder));
        else await Task.Run(()=>BuildingExport.Write(calculated,folder,project));
        notice.ClearValue(TextBlock.ForegroundProperty);
        notice.Text=folder;
    }
}
