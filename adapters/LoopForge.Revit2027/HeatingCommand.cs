using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using LoopForge.Application;
using LoopForge.Core;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

[Transaction(TransactionMode.ReadOnly)]
public sealed class HeatingCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData,ref string message,ElementSet elements)
    {
        var ui=commandData.Application.ActiveUIDocument;
        if(ui==null||ui.Document.IsFamilyDocument)return Result.Cancelled;
        try
        {
            var captured=BuildingCommand.Capture(ui);
            var window=new HeatingWindow(captured);
            new WindowInteropHelper(window).Owner=commandData.Application.MainWindowHandle;
            window.ShowDialog();
            return Result.Succeeded;
        }
        catch(Exception ex)
        {
            message=ex.Message;
            return Result.Failed;
        }
    }
}

internal sealed class HeatingWindow : Window
{
    readonly FloorBuilding captured;
    FloorBuilding project;
    BuildingFloorResult? result;
    BuildingHeatLoadResult? loadReport;
    readonly TextBlock notice=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,10,0,10)};
    readonly DataGrid rooms=new(){AutoGenerateColumns=true,IsReadOnly=true};
    readonly StackPanel actions=new(){Orientation=Orientation.Horizontal};
    readonly Button loads,emitters,export;
    bool running;

    public HeatingWindow(FloorBuilding snapshot)
    {
        captured=project=snapshot;
        Title="LoopFORGE · Heizlast und Heizflächen";
        Width=1050;Height=570;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new DockPanel{Margin=new(18)};
        DockPanel.SetDock(actions,Dock.Top);panel.Children.Add(actions);
        DockPanel.SetDock(notice,Dock.Top);panel.Children.Add(notice);
        panel.Children.Add(rooms);Content=panel;
        Add("Räume als Projekt speichern",Save);
        Add("Bearbeitetes Projekt laden",Open);
        loads=Add("Heizlast prüfen",()=>Calculate(false));
        emitters=Add("Heizflächen auslegen",()=>Calculate(true));
        export=Add("Bericht und Pläne exportieren",Export);
        Closing+=(_,e)=>e.Cancel=running;
        ShowProject();
    }

    Button Add(string label,Func<Task> work)
    {
        var button=new Button{Content=label,Padding=new(10,6,10,6),Margin=new(0,0,7,0)};
        actions.Children.Add(button);
        button.Click+=async(_,_)=>
        {
            if(running)return;
            running=true;actions.IsEnabled=false;
            try { await work(); }
            catch(Exception e){notice.Text=e.Message;}
            finally {actions.IsEnabled=true;running=false;}
        };
        return button;
    }

    void ShowProject()
    {
        var areas=ModelEnvelopeAnalysis.Analyze(project);
        bool ready=project.Site!=null && project.Rooms.All(r=>r.ExternalLoad!=null || project.ReviewedModelAssumptions && areas[r.Id].UnresolvedSegments==0);
        loads.IsEnabled=emitters.IsEnabled=ready;export.IsEnabled=false;
        rooms.ItemsSource=project.Rooms.Select(r=>new {Raum=r.Name,Achsfläche_m2=r.FloorAreaM2,Höhe_m=r.HeightM,
            Außenwand_m2=areas[r.Id].ExteriorM2,Innenwand_m2=areas[r.Id].SharedM2,
            Oben_erfasst_m2=areas[r.Id].TopM2,Unten_erfasst_m2=areas[r.Id].BottomM2,
            Ohne_Bauteil_m2=areas[r.Id].UnassignedM2,Außenwand_W_pro_K=areas[r.Id].ExteriorConductanceWK,
            Offene_Kanten=areas[r.Id].UnresolvedSegments}).ToArray();
        notice.Text=$"{project.Plan?.Walls.Length??0} Wandabschnitte · {project.EnvelopeSource?.Inserts.Length??0} Einbauten. "+
            "Wandaufbauten sind Annahmen. Öffnungen, Dach und Boden in LoopFORGE prüfen. "+
            (ready?"Vorplanung möglich.":"Standort und offene Grenzen ergänzen, dann Projekt erneut laden.");
    }

    Task Save()
    {
        var picker=new SaveFileDialog { Filter="LoopFORGE|*.lpfg",DefaultExt=".lpfg",AddExtension=true,FileName="Gebäude.lpfg" };
        if(picker.ShowDialog(this)==true)
            Engine.WriteNew(picker.FileName,System.Text.Json.JsonSerializer.Serialize(project,Engine.Json));
        return Task.CompletedTask;
    }

    Task Open()
    {
        var picker=new OpenFileDialog{Filter="LoopFORGE|*.lpfg"};
        if(picker.ShowDialog(this)!=true)return Task.CompletedTask;
        var incoming=Engine.Parse<FloorBuilding>(Engine.Read(picker.FileName));
        BuildingReview.MatchSnapshot(captured,incoming);
        if(incoming.Layout?.Levels.Length>1)throw new InvalidDataException("Revit unterstützt eine Geschossauswahl pro Projekt.");
        BuildingFloor.Preview(incoming);
        project=incoming;result=null;ShowProject();
        return Task.CompletedTask;
    }

    async Task Calculate(bool design)
    {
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
        export.IsEnabled=true;
        rooms.ItemsSource=result.Rooms.Select(r=>new { Raum=r.Input.Name,Abschätzung_W=r.EstimateAvailable?Math.Round(r.Loss.LoadW):(double?)null,Hinweis=r.EnvelopeWarning,
            Auslegung_W=Math.Round(r.DesignLoadW),Kreise=r.Runs.Length,
            Boden_W=design?Math.Round(r.AvailableW):(double?)null,
            Heizkörper_W=design?r.HeatingResult?.RadiatorAvailableW:null,
            Bodenanteil_W=design?r.FloorCreditedW:(double?)null,
            Heizkörperbeitrag_W=design?r.RadiatorContributionW:(double?)null,
            Deckung_Prozent=design?r.CoverageFraction*100:null,
            Reserve_W=design?r.CombinedReserveW:(double?)null,
            Fehlleistung_W=design?Math.Round(r.DeficitW):(double?)null }).ToArray();
        notice.Text=BuildingCalculation.StatusLabel(result)+" · Modellrevision geprüft · Berechnungsergebnisse dienen der Vorplanung.";
    }

    async Task Export()
    {
        if(result is not {} calculated)return;
        var picker=new OpenFolderDialog { Title="Übergeordneten Ordner für den Bericht wählen" };
        if(picker.ShowDialog(this)!=true)return;
        string folder=Path.Combine(picker.FolderName,"LoopFORGE-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
        if(loadReport is {} report)await Task.Run(()=>BuildingExport.WriteHeatLoad(report,folder));
        else await Task.Run(()=>BuildingExport.Write(calculated,folder,project));
        notice.Text=folder;
    }
}
