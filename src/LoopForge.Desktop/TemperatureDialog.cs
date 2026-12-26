using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        string? lastPairs;
        static string PairLabel(TemperaturePair? pair)=>pair==null?"offen":$"{pair.SupplyC:G}/{pair.ReturnC:G} °C";
        Control TemperaturePanel()=>Box(GridOf("*,12,Auto",Stack(6,T("Wärmepumpe",17,Ink,true),
            Note($"Auslegung {model.FlowC:G}/{model.ReturnC:G} °C · Vorlauf, Raumdeckung und Pumpenbedarf für alle Geschosse vergleichen.")),
            new Border(),StudioAction("Temperaturen vergleichen",()=>_=Try(CompareTemperatures),true)));

        async Task VerifyTemperatureDialog(string folder)
        {
            var pending=CompareTemperatures();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            var modal=owner.OwnedWindows.Single(w=>w.Title=="Vorlauftemperatur vergleichen");
            var body=(Control)modal.Content!;
            Button Action(string title)=>body.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string==title);
            var run=Action("Berechnen");
            run.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for(int i=0;!run.IsEnabled && i<1200;i++)await Task.Delay(50);
            if(!Action("Vergleich speichern").IsEnabled)
                throw new InvalidDataException("Temperature comparison missing.");
            body.UpdateLayout();
            using var image=new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)body.Bounds.Width,(int)body.Bounds.Height));
            image.Render(body);
            image.Save(Path.Combine(folder,"temperatures.png"));
            modal.Close();
            await pending;
            if(dirty)throw new InvalidDataException("Temperature preview changed the project.");
        }

        async Task CompareTemperatures()
        {
            var snapshot=project;
            var w=new Window{Title="Vorlauftemperatur vergleichen",Width=932,Height=660,MinWidth=740,MinHeight=500,
                Background=B(Paper),WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
            var input=new TextBox{Name="TemperaturePairs",Text=lastPairs??$"{project.FlowC:R}/{project.ReturnC:R}",
                Watermark="Vorlauf/Rücklauf · Temperaturpaare durch Semikolon trennen"};
            var compare=StudioAction("Berechnen",()=>{},true);
            var import=ButtonFor("Lokale Datei laden");
            var remove=ButtonFor("Kennfeld entfernen");remove.IsVisible=false;
            var exportRows=ButtonFor("Vergleich speichern");exportRows.IsEnabled=false;
            var message=Note("");
            var source=Note("Ohne Kennfeld werden nur die Auslegung und der hydraulische Pumpenbedarf geprüft.");
            var rows=Stack(7);
            var close=ButtonFor("Schließen");
            var buttons=Row(exportRows,close);buttons.HorizontalAlignment=HorizontalAlignment.Right;
            var limit=new TextBox{Watermark="Untergrenze VL · °C",Width=180};
            var step=new TextBox{Watermark="Schrittweite · K",Width=160};
            var generate=ButtonFor("Reihe mit gleicher Spreizung",()=>{
                try
                {
                    var pairs=TemperatureSearch.Range(new(snapshot.FlowC,snapshot.ReturnC),
                        ParseNumber(limit.Text,"Untergrenze"),ParseNumber(step.Text,"Schrittweite"));
                    input.Text=string.Join("; ",pairs.Select(x=>$"{x.SupplyC:R}/{x.ReturnC:R}"));
                }
                catch(Exception e){message.Text=Describe(e);}
            });
            var top=Stack(9,T("Wärmepumpe · Betriebspunkte",21,Ink,true),
                Note("Bis zu 32 Vorlauf/Rücklauf-Paare in °C, getrennt durch Semikolon. Der aktuelle Stand wird immer mitgerechnet."),
                Row(limit,step,generate),GridOf("*,10,Auto",input,new Border(),compare),Row(import,remove),source,message);
            top.Margin=new(0,0,0,12);buttons.Margin=new(0,10,0,0);
            var body=Vertical("Auto,*,Auto",top,new ScrollViewer{Content=rows},buttons);
            body.Margin=new(20);body.Background=B(Paper);w.Content=body;
            TemperatureComparison? comparison=null;
            HeatPumpMap? plant=null;
            CancellationTokenSource? active=null;
            void Clear()
            {
                rows.Children.Clear();comparison=null;exportRows.IsEnabled=false;message.Text="";
            }
            void GuardRevision()
            {
                if(!ReferenceEquals(project,snapshot))throw new InvalidDataException("Projekt geändert. Vergleich erneut öffnen.");
                ProjectFiles.CheckRevision(location,savedHash);
                ModelNotices.Local.Check(snapshot);
            }
            void Show(TemperatureComparison report)
            {
                comparison=report;exportRows.IsEnabled=true;
                var count=report.Trials.Count(x=>x.Eligible);
                message.Text=$"{count} von {report.Trials.Length} im geprüften Bereich · Niedrigster Vorlauf {PairLabel(report.LowestSupply)}"+
                    (report.LeastElectricity==null?"":" · Geringste elektrische Leistung "+PairLabel(report.LeastElectricity));
                rows.Children.Add(Note(string.Join(" ",report.Limitations),"#924515"));
                foreach(var trial in report.Trials.OrderByDescending(x=>x.Baseline).ThenBy(x=>x.Pair.SupplyC).ThenBy(x=>x.Pair.ReturnC))
                {
                    bool best=(report.LeastElectricity??report.LowestSupply)==trial.Pair;
                    var title=PairLabel(trial.Pair)+(trial.Baseline?" · Aktuell":"")+(best?" · Beste geprüfte Variante":"");
                    var item=Stack(4,T(title,15,trial.Eligible?StudioAccent:Ink,true));
                    foreach(var d in trial.Storeys)
                        item.Children.Add(Note($"{d.Level} · Rücklauf gemischt {d.MixedReturnC:N2} °C · {d.FlowM3S*3600000:N1} l/h · "+
                            $"Quelle {d.HeatW:N1} W · Pumpe hydraulisch {d.PumpHydraulicW:N3} W · Überschuss {d.ExcessW:N1} W"));
                    if(trial.Electricity is {} e)item.Children.Add(T($"Elektrisch {e.TotalW:N2} W · Wärmepumpe {e.GeneratorW:N2} W · Umwälzpumpe {e.CirculatorW:N2} W",14,Ink,true));
                    if(trial.Problem!=null)item.Children.Add(Note(trial.Problem,"#A44121"));
                    var apply=StudioAction("Übernehmen",()=>{
                        try
                        {
                            GuardRevision();
                            w.Close(TemperatureSearch.Select(snapshot,report,trial.Pair));
                        }
                        catch(Exception e){message.Text=Describe(e);}
                    },best);
                    apply.IsVisible=trial.Eligible && !trial.Baseline;
                    rows.Children.Add(Box(GridOf("*,10,Auto",item,new Border(),apply),best?StudioTint:"#ffffff",12));
                }
            }
            input.TextChanged+=(_,_)=>Clear();
            remove.Click+=(_,_)=>{
                Clear();plant=null;remove.IsVisible=false;source.Text="Kein Kennfeld · elektrische Bewertung offen.";
            };
            import.Click+=async(_,_)=>{
                try
                {
                    var picked=await w.StorageProvider.OpenFilePickerAsync(new(){Title="Lokale Temperaturstudie · *.heatpump.json",
                        FileTypeFilter=[new FilePickerFileType("Studie mit optionalem Kennfeld"){Patterns=["*.json"]}]});
                    if(picked.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
                    var request=Engine.Parse<TemperatureRequest>(Engine.Read(path));
                    if(request.Plant!=null)TemperatureOperatingPoint.Validate(request.Plant,snapshot.Fluid);
                    var list=string.Join("; ",request.Candidates.Select(p=>$"{p.SupplyC:R}/{p.ReturnC:R}"));
                    Clear();plant=request.Plant;input.Text=list;remove.IsVisible=plant!=null;
                    source.Text=plant==null?"Temperaturpaare ohne Kennfeld":plant.Reference+" · "+plant.Control+" · "+plant.Bands.Length+" Bereiche";
                }
                catch(Exception e){message.Text=Describe(e);}
            };
            close.Click+=(_,_)=>{if(active==null)w.Close();else active.Cancel();};
            w.Closing+=(_,e)=>{if(active!=null){active.Cancel();e.Cancel=true;}};
            compare.Click+=async(_,_)=>{
                using var running=new CancellationTokenSource();
                active=running;
                generate.IsEnabled=compare.IsEnabled=input.IsEnabled=import.IsEnabled=remove.IsEnabled=false;
                close.Content="Abbrechen";
                Clear();
                try
                {
                    GuardRevision();
                    var pairs=(input.Text??"").Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                        .Select(x=>x.Split('/') is [var flow,var ret]?new TemperaturePair(ParseNumber(flow,"Vorlauf"),
                            ParseNumber(ret,"Rücklauf")):throw new InvalidDataException("Temperaturen als Vorlauf/Rücklauf eingeben.")).ToArray();
                    var progress=new Progress<(int Done,int Total)>(x=>{
                        if(active==running)message.Text=$"Berechnet · {x.Done} von {x.Total}";
                    });
                    message.Text="Heizflächen und Netz werden neu berechnet …";
                    var report=await Task.Run(()=>TemperatureSearch.Compare(snapshot,new(pairs,plant),running.Token,progress));
                    running.Token.ThrowIfCancellationRequested();
                    GuardRevision();lastPairs=input.Text;Show(report);
                }
                catch(OperationCanceledException){message.Text="Vergleich abgebrochen.";}
                catch(Exception e){message.Text=Describe(e);}
                finally
                {
                    active=null;
                    generate.IsEnabled=compare.IsEnabled=input.IsEnabled=import.IsEnabled=remove.IsEnabled=true;
                    close.Content="Schließen";
                }
            };
            exportRows.Click+=async(_,_)=>{
                try
                {
                    if(comparison is not {} report)return;
                    var file=await w.StorageProvider.SaveFilePickerAsync(new(){Title="Neuen Prüfbericht speichern",
                        SuggestedFileName="Temperaturvergleich.json",DefaultExtension="json"});
                    if(file?.TryGetLocalPath() is not string path)return;
                    GuardRevision();Engine.WriteNew(path,JsonSerializer.Serialize(report,Engine.Json));
                    message.Text="Vergleich gespeichert · "+path;
                }
                catch(Exception e){message.Text=Describe(e);}
            };
            if(await w.ShowDialog<FloorBuilding?>(owner) is not {} selected)return;
            GuardRevision();
            Change(model with {FlowC=selected.FlowC,ReturnC=selected.ReturnC});
            await Calculate(true);
        }
    }
}
