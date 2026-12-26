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
        => Show(commandData,ref message,PlanningStep.Review);

    internal static Result Show(ExternalCommandData commandData,ref string message,PlanningStep step)
    {
        var ui=commandData.Application.ActiveUIDocument;
        if(ui==null||ui.Document.IsFamilyDocument)return Result.Cancelled;
        try
        {
            var captured=BuildingCommand.Capture(ui);
            var window=new HeatingWindow(captured,step){OnVerified=p=>ModelWatch.Track(ui.Document,p)};
            try {window.Regions=ZoneReader.Read(ui.Document);}
            catch(Exception e){window.RegionError=e.Message;}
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

internal sealed partial class HeatingWindow : Window
{
    internal Action<FloorBuilding>? OnVerified {get;init;}
    internal ZoneSnapshot? Regions {get;set;}
    internal string? RegionError {get;set;}
    readonly FloorBuilding captured;
    FloorBuilding project;
    BuildingFloorResult? result;
    BuildingHeatLoadResult? loadReport;
    readonly TextBlock notice=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,10,0,10)};
    readonly DataGrid rooms=new(){AutoGenerateColumns=true,IsReadOnly=true};
    readonly WrapPanel actions=new();
    readonly Button loads,emitters,export;
    bool running, ready;
    string? path;
    byte[]? lastFile;
    string? lastInput;
    string Snapshot()=>System.Text.Json.JsonSerializer.Serialize(project,Engine.Json);
    bool Dirty=>lastInput!=null && lastInput!=Snapshot();
    static string? desktopExe;

    public HeatingWindow(FloorBuilding snapshot, PlanningStep step)
    {
        captured=project=snapshot;
        Title="LoopFORGE · Heizlast und Heizflächen";
        Width=1120;Height=570;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        rooms.Language=System.Windows.Markup.XmlLanguage.GetLanguage("de-DE");
        rooms.HeadersVisibility=DataGridHeadersVisibility.Column;
        rooms.GridLinesVisibility=DataGridGridLinesVisibility.Horizontal;
        rooms.HorizontalGridLinesBrush=System.Windows.Media.Brushes.LightGray;
        rooms.RowHeight=29;
        rooms.ColumnHeaderHeight=32;
        rooms.FrozenColumnCount=1;
        rooms.AutoGeneratingColumn+=(_,e)=>
        {
            e.Column.Header=e.PropertyName.Replace("_m2"," (m²)").Replace("_W_pro_K"," (W/K)")
                .Replace("_W"," (W)").Replace("_m"," (m)").Replace("_Prozent"," (%)").Replace('_',' ');
            if(e.Column is DataGridTextColumn column && (Nullable.GetUnderlyingType(e.PropertyType)??e.PropertyType)==typeof(double))
                column.Binding.StringFormat="N2";
        };
        var panel=new DockPanel{Margin=new(18)};
        DockPanel.SetDock(guide,Dock.Top);panel.Children.Add(guide);
        DockPanel.SetDock(actions,Dock.Top);panel.Children.Add(actions);
        Add("Assistent",()=>{SelectStep(PlanningStage.Building);return AutoUpdate();});
        DockPanel.SetDock(notice,Dock.Top);panel.Children.Add(notice);
        panel.Children.Add(rooms);Content=panel;
        Add("Projekt laden",()=> { Open(); return Task.CompletedTask; });
        Add("Standort und Hülle",()=>
        {
            ReviewSite();
            return Task.CompletedTask;
        });
        Add("Kopie speichern",Save);
        Add("Desktop öffnen",Desktop);
        Add("Synchronisieren",()=>{Open(true);return Task.CompletedTask;});
        Add("Bauteildaten",Import);
        Add("Zonen einlesen",ImportZones).ToolTip=ZoneTransfer.Help;
        loads=Add("Heizlast prüfen",()=>Calculate(false));
        Add("Heizsysteme je Raum",Edit);
        Add("Anlagendaten",Distribution);
        Add("Vorlauf vergleichen",CompareTemperature);
        emitters=Add("Heizflächen auslegen",()=>Calculate(true));
        export=Add("Bericht und Pläne exportieren",Export);
        Closing+=(_,e)=>e.Cancel=running || Dirty && MessageBox.Show(this,"Ungespeicherte Eingaben verwerfen?","LoopFORGE",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes;
        lastInput=Snapshot();
        ShowProject();
        if(step==PlanningStep.Review)
        {
            SelectStep(PlanningStage.Building);
            ContentRendered+=async (_,_)=>await Run(AutoUpdate);
        }
        if(step!=PlanningStep.Review)
            ContentRendered+=async (_,_)=>await Run(async ()=>
            {
                if(step==PlanningStep.Import){await Import();return;}
                if(!Open() || step==PlanningStep.Load)return;
                if(step==PlanningStep.Desktop){await Desktop();return;}
                if(step==PlanningStep.Profile){await Distribution();return;}
                if(step==PlanningStep.Edit){await Edit();return;}
                if(!ready)return;
        CheckFile();
                await Calculate(step==PlanningStep.Design);
                if(step==PlanningStep.Schedule && result is {} study)
                    rooms.ItemsSource=study.Rooms.Select(r=>new {Raum=r.Input.Name,
                        Auslegung_W=Math.Round(r.DesignLoadW),Zuschläge=RoomDefaults.Missing(r.Input),Hinweis=r.EnvelopeWarning}).ToArray();
            });
    }

    Button Add(string label,Func<Task> work)
    {
        var button=new Button{Content=label,Padding=new(10,6,10,6),Margin=new(0,0,7,0)};
        actions.Children.Add(button);
        button.Click+=async(_,_)=>await Run(work);
        return button;
    }

    async Task Run(Func<Task> work)
    {
        if(running)return;
        running=true;actions.IsEnabled=guide.IsEnabled=false;
        var before=project;
        try
        {
            await work();
            if(guide.IsVisible && result==null && !ReferenceEquals(before,project))await AutoUpdate();
        }
        catch(Exception e){notice.Foreground=System.Windows.Media.Brushes.Firebrick;notice.Text=e.Message;}
        finally
        {
            actions.IsEnabled=guide.IsEnabled=true;running=false;
        }
    }

    void ShowProject()
    {
        result=null;loadReport=null;export.IsEnabled=false;
        var areas=ModelEnvelopeAnalysis.Analyze(project);
        var missing=new List<string>();
        if(project.Site==null)missing.Add("Standort wählen");
        var internalRooms=project.Rooms.Where(r=>r.ExternalLoad==null).ToArray();
        if(internalRooms.Length>0 && !project.ReviewedModelAssumptions)missing.Add("Hüllannahmen prüfen");
        var open=internalRooms.Where(r=>areas[r.Id].UnresolvedSegments>0).Select(r=>r.Name).ToArray();
        if(missing.Count>0)missing[0]="Unter „Standort und Hülle“ "+missing[0];
        if(open.Length>0)missing.Add("Offene Raumkanten in LoopFORGE Desktop ergänzen ("+string.Join(", ",open)+")");
        ready=missing.Count==0;
        notice.Foreground=ready?System.Windows.Media.Brushes.SeaGreen:System.Windows.Media.Brushes.SaddleBrown;
        loads.IsEnabled=emitters.IsEnabled=ready;
        rooms.ItemsSource=project.Rooms.Select(r=>new {Raum=r.Name,Achsfläche_m2=r.FloorAreaM2,Höhe_m=r.HeightM,
            Außenwand_m2=areas[r.Id].ExteriorM2,Innenwand_m2=areas[r.Id].SharedM2,
            Oben_erfasst_m2=areas[r.Id].TopM2,Unten_erfasst_m2=areas[r.Id].BottomM2,
            Ohne_Bauteil_m2=areas[r.Id].UnassignedM2,Außenwand_W_pro_K=areas[r.Id].ExteriorConductanceWK,
            Offene_Kanten=areas[r.Id].UnresolvedSegments}).ToArray();
        int drafts=project.Rooms.Sum(r=>r.Heating?.Groups().Count(g=>g.Input.Resolve(0).Draft!=null)??0);
        notice.Text=(drafts==0?"":$"{drafts} Heizkörperentwürfe · für diese Positionen keine Leistung angerechnet. Kopie speichern oder Desktop öffnen. ")+$"{project.Plan?.Walls.Length??0} Wandabschnitte · {project.EnvelopeSource?.Inserts.Length??0} Einbauten. "+
            (ready?$"{project.Site!.Municipality} · {project.OutsideC:G} °C · Vorplanung möglich.":
                string.Join(" · ",missing)+".");
    }

    Task Distribution()
    {
        var dialog=new ProfileWindow(project.Distribution){Owner=this};
        if(dialog.ShowDialog()==true){project=project with {Distribution=dialog.Profile};ShowProject();}
        return Task.CompletedTask;
    }

    void ReviewSite()
    {
        var dialog=new SiteReviewWindow(project){Owner=this};
        if(dialog.ShowDialog()==true){project=dialog.Project;ShowProject();}
    }

    Task Edit()
    {
        CheckZones();
        if(project.Site==null || (!project.ReviewedModelAssumptions && project.Rooms.Any(r=>r.ExternalLoad==null)))
            ReviewSite();
        var dialog=new EmitterWindow(project,result){Owner=this};
        if(dialog.ShowDialog()==true){project=dialog.Project;ShowProject();}
        return Task.CompletedTask;
    }

    void CheckZones()
    {
        if(project.Plan?.ZoneViewId==null && project.Plan?.Zones.Any(x=>x.Region!=null)!=true)return;
        if(Regions==null || !ZoneTransfer.Current(project,Regions))
            throw new InvalidDataException(RegionError??"Zonen geändert. Vor der Auslegung „Zonen einlesen“ wählen.");
    }

    Task ImportZones()
    {
        if(Regions==null)throw new InvalidDataException(RegionError??ZoneTransfer.Help);
        var previous=project.Plan?.Zones.Count(z=>z.Region!=null)??0;
        if(Regions.Regions.Length==0 && previous==0)
            throw new InvalidDataException(ZoneTransfer.Help);
        var candidate=ZoneTransfer.Propose(project,Regions);
        var linked=candidate.Plan!.Zones.Where(z=>z.Region!=null).ToArray();
        var summary=linked.GroupBy(z=>z.Kind).Select(group=>{
            string title=group.Key switch {FloorZoneKind.Heating=>"Heizfläche",FloorZoneKind.Perimeter=>"Randzone",
                FloorZoneKind.Corridor=>"Zuleitung",_=>"Blindfläche"};
            return $"{title} · {group.Count()} Bereiche · {group.Sum(z=>z.AreaM2):N2} m²";
        });
        var text=$"Zonen aus diesem Grundriss einschließlich ausgeblendeter Bereiche: {linked.Length}\n"+
            string.Join("\n",summary)+$"\n\nBisherige Revit-Zonen ersetzen ({previous})? Desktop-Zonen bleiben erhalten. "+
            "Bei expliziten Heizflächen zählen im Raum nur diese und die Randzonen. Die Übernahme ändert nur die Planung.";
        if(MessageBox.Show(this,text,"FBH-Zonen prüfen",MessageBoxButton.YesNo,MessageBoxImage.Question,
            MessageBoxResult.No)==MessageBoxResult.Yes)
        {
            project=candidate;OnVerified?.Invoke(project);ShowProject();
            notice.Text=$"{linked.Length} Zonen übernommen. Kopie speichern und Heizflächen neu auslegen. "+notice.Text;
        }
        return Task.CompletedTask;
    }

    Task Import()
    {
        var proposal=BuildingImport.Propose(project);
        var window=new Window{Owner=this,Title="Revit-Bauteildaten prüfen",Width=720,Height=540,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var dock=new DockPanel{Margin=new(16)};
        var apply=new Button{Content="Vorschlag übernehmen und Hüllprüfung zurücksetzen",Padding=new(10)};
        apply.Click+=(_,_)=>window.DialogResult=true;
        DockPanel.SetDock(apply,Dock.Bottom);dock.Children.Add(apply);
        dock.Children.Add(new System.Windows.Controls.TextBox{IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            TextWrapping=TextWrapping.Wrap,Text="Bisherige Zuordnungen für Wände, Boden und Dach können ersetzt werden. "+
            "Horizontale Zuordnung und Öffnungen vor der Berechnung prüfen. Abbruch über Schließen.\n\n"+
            string.Join("\n",proposal.Notes)});
        window.Content=dock;
        if(window.ShowDialog()==true){project=proposal.Candidate;ShowProject();}
        return Task.CompletedTask;
    }

    async Task Desktop()
    {
        if(path==null || Dirty){await Save();if(path==null || Dirty)return;}
        CheckFile();
        if(desktopExe==null)
        {
            var dir=Path.GetDirectoryName(typeof(HeatingWindow).Assembly.Location)!;
            var local=Path.GetFullPath(Path.Combine(dir,"../../../artifacts/desktop/catalog/LoopFORGE.Desktop.exe"));
            if(!File.Exists(local))local=Path.GetFullPath(Path.Combine(dir,"../../../src/LoopForge.Desktop/bin/Release/net10.0/LoopFORGE.Desktop.exe"));
            if(File.Exists(local) && MessageBox.Show(this,"Diese Desktop-Anwendung öffnen?\n"+local,"LoopFORGE",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)desktopExe=local;
        }
        if(desktopExe==null || !File.Exists(desktopExe))
        {
            var choose=new OpenFileDialog{Title="Einmalig die lokale LoopFORGE Desktop-Anwendung wählen",
                Filter="LoopFORGE Desktop|LoopFORGE.Desktop.exe",FileName="LoopFORGE.Desktop.exe"};
            if(choose.ShowDialog(this)!=true)return;
            desktopExe=choose.FileName;
        }
        var start=new System.Diagnostics.ProcessStartInfo(desktopExe){UseShellExecute=false};
        start.ArgumentList.Add(path);
        System.Diagnostics.Process.Start(start);
        notice.Text="Im Desktop speichern, dann hier „Synchronisieren“ wählen · "+path;
    }

    void CheckFile()
    {
        try
        {
            ModelNotices.Local.Check(project);
            if(path!=null && !Engine.Read(path).SequenceEqual(lastFile!))
                throw new InvalidDataException("Datei extern geändert. Erst synchronisieren oder eigenen Stand separat speichern.");
        }
        catch
        {
            result=null;loadReport=null;export.IsEnabled=false;rooms.ItemsSource=null;
            throw;
        }
    }

    Task Save()
    {
        var picker=new SaveFileDialog { Filter="LoopFORGE|*.lpfg",DefaultExt=".lpfg",AddExtension=true,
            Title="Neuen Projektstand speichern · bisherigen Stand behalten",
            FileName=path==null?"Gebäude.lpfg":Path.GetFileNameWithoutExtension(path)+"-neu.lpfg" };
        if(picker.ShowDialog(this)==true)
        {
            if(File.Exists(picker.FileName))throw new InvalidDataException("Datei existiert bereits. Neuen Dateinamen wählen.");
            var text=Snapshot();
            Engine.WriteNew(picker.FileName,text);
            path=picker.FileName;lastInput=text;lastFile=Engine.Read(path);
            Title="LoopFORGE · "+Path.GetFileName(path);
            notice.Text="Gespeichert · "+path;
        }
        return Task.CompletedTask;
    }

    bool Open(bool refresh=false)
    {
        var picker=new OpenFileDialog{Filter="LoopFORGE|*.lpfg"};
        if(Dirty)throw new InvalidDataException("Vor dem Wechsel die eigenen Eingaben als neue Datei speichern.");
        string file;
        if(refresh && path!=null)file=path;
        else {if(picker.ShowDialog(this)!=true)return false;file=picker.FileName;}
        var bytes=Engine.Read(file);
        var incoming=Engine.Parse<FloorBuilding>(bytes);
        bool migration=false;
        try {BuildingReview.MatchSnapshot(captured,incoming);}
        catch(InvalidDataException)
        {
            result=null;loadReport=null;export.IsEnabled=false;rooms.ItemsSource=null;
            notice.Text="Modell geändert · bisherige Ergebnisse veraltet.";
            var update=ModelSync.Propose(captured,incoming);
            string prompt="Betroffene Räume · "+string.Join(", ",update.AffectedRooms)+"\n\n"+
                string.Join("\n",update.Changes)+"\n\nAktuelle Revit-Geometrie als neue Arbeitskopie übernehmen?";
            if(MessageBox.Show(this,prompt,"Synchronisation prüfen",MessageBoxButton.YesNo,
                MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
            if(!Engine.Read(file).SequenceEqual(bytes))throw new InvalidDataException("Datei während der Vorschau geändert.");
            incoming=update.Candidate;
            BuildingReview.MatchSnapshot(captured,incoming);
            migration=true;
        }
        if(incoming.Layout?.Levels.Length>1)throw new InvalidDataException("Revit unterstützt eine Geschossauswahl pro Projekt.");
        BuildingFloor.Preview(incoming);
        ModelEnvelopeAnalysis.Analyze(incoming);
        project=incoming;result=null;ShowProject();
        try {CheckZones();OnVerified?.Invoke(project);} catch(Exception e){
            ModelNotices.Local.Mark(ModelSync.Revision(project),project.Rooms.Select(x=>x.Id));
            notice.Text=e.Message;notice.Foreground=System.Windows.Media.Brushes.SaddleBrown;}
        path=file;lastInput=migration?"":Snapshot();lastFile=bytes;Title="LoopFORGE · "+Path.GetFileName(path);
        if(migration)notice.Text="Arbeitskopie mit aktueller Revit-Geometrie · Hülle, Anbindungen und Zonen prüfen. Separat speichern.";
        return true;
    }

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
        rooms.ItemsSource=result.Rooms.Select(r=>new { Raum=r.Input.Name,Abschätzung_W=r.EstimateAvailable?Math.Round(r.Loss.LoadW):(double?)null,Hinweis=r.EnvelopeWarning,
            Heizlast_W=Math.Round(r.DesignLoadW),Ziel_W=Math.Round(r.EmitterTargetW),Bedarf_HK_W=design?r.RadiatorTargetW:(double?)null,Kreise=r.Runs.Length,
            Boden_W=design?Math.Round(r.AvailableW):(double?)null,
            Zuschläge=RoomDefaults.Missing(r.Input),Auslegung_HK_W=design?r.HeatingResult?.RadiatorDutyW:null,
            Überschuss_HK_W=design?r.HeatingResult?.RadiatorExcessW:null,
            Hinweis_HK=design?r.HeatingResult?.Issue:null,Heizkörper_W=design?r.HeatingResult?.RadiatorAvailableW:null,
            Bodenanteil_W=design?r.FloorCreditedW:(double?)null,
            Heizkörperbeitrag_W=design?r.RadiatorContributionW:(double?)null,
            Deckung_Prozent=design?r.CoverageFraction*100:null,
            Reserve_W=design?r.CombinedReserveW:(double?)null,
            Fehlleistung_W=design?Math.Round(r.DeficitW):(double?)null }).ToArray();
        notice.Text=BuildingCalculation.StatusLabel(result)+" · Berechnungsergebnisse dienen der Vorplanung.";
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
