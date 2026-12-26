global using Drawing = LoopForge.Exchange.Drawing;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LoopForge.Application;
using LoopForge.Core;
using Point = Avalonia.Point;

namespace LoopForge.Desktop;

public sealed class App : Avalonia.Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
    }

    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new Workspace(desktop.Args is ["--smoke",var dir] ? Path.Combine(dir,"preferences"):null);
            desktop.MainWindow = window;
            if (desktop.Args is ["--smoke",var folder])
            {
                window.Opened += (_,_) => Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        Directory.CreateDirectory(folder);
                        await window.Smoke(folder);
                        desktop.Shutdown(0);
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(Path.Combine(folder,"error.txt"),ex.ToString());
                        desktop.Shutdown(1);
                    }
                },DispatcherPriority.Background);
            }
            else if (desktop.Args is [var path] && File.Exists(path)) window.Opened += async (_,_) => await window.OpenPath(path);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed partial class Workspace
{
    public async Task Smoke(string folder)
    {
        async Task Shot(string name)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { },DispatcherPriority.Background);
            var view = (Control)Content!;
            view.UpdateLayout();
            using var image = new RenderTargetBitmap(new PixelSize((int)view.Bounds.Width,(int)view.Bounds.Height),new Vector(96,96));
            image.Render(view);
            using var file = File.Open(Path.Combine(folder,name+".png"),FileMode.CreateNew);
            image.Save(file);
        }
        closing=true;
        if(current!=null)throw new InvalidDataException("A project was opened at startup.");
        await Shot("home");
        await VerifyIfc(folder,Shot);
        string recoveryFolder=Path.Combine(folder,"preferences","recovery");
        var original=Path.Combine(folder,"recovery-source.lpfg");
        var draft=BuildingFloor.Empty("Recovery test");
        var recoveryHash=ProjectFiles.Save(original,draft,null);
        files.Capture(draft with {Name="Changed building"},null,original,recoveryHash);
        var snapshot=Directory.GetFiles(recoveryFolder,"*.json").Single();
        var version=Engine.Parse<RecoveryDraft>(File.ReadAllBytes(snapshot));
        File.WriteAllText(Path.Combine(recoveryFolder,".loopforge-interrupted.tmp"),"{");
        if(files.Recoverable().Any())throw new Exception("Active recovery offered.");
        files.Forget();
        File.WriteAllText(original,"external revision");
        File.WriteAllBytes(snapshot,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            version with { SavedAt=DateTimeOffset.UnixEpoch },Engine.Json));
        var recovered=files.Recoverable().Single();
        await RestoreDraft(recovered.File,recovered.Draft);
        if(buildingWorkspace?.Dirty!=true || File.ReadAllText(original)!="external revision" ||
            recovered.Draft.Building?.Name!="Changed building")throw new Exception("Unsafe recovery.");
        files.Forget();
        Home();
        if(Directory.GetFiles(recoveryFolder,"*.json").Length!=0)throw new Exception("Discarded snapshot retained.");
        CreatePage();
        await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
        ((Control)Content!).UpdateLayout();
        if(!((Control)Content!).GetVisualDescendants().OfType<RadioButton>()
            .Any(r=>Equals(r.Content,"Gebäude planen")&&r.IsChecked==true))
            throw new InvalidDataException("A new project must default to building planning.");
        await Shot("new");
        await ReplaceProject(Drafts.Empty("Testprojekt"));
        await Shot("blank");
        var networkDraft=Engine.Parse<RecoveryDraft>(File.ReadAllBytes(Directory.GetFiles(recoveryFolder,"*.json").Single()));
        if(networkDraft.Network?.Network.Name!="Testprojekt")throw new Exception("New network recovery missing.");
        async Task Draw(PartKind part,Point a,Point b)
        {
            tool=part;
            Section(0);
            await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
            int before=Model.Network.Links.Length;
            var plot=canvas!;
            plot.Start(a);plot.Finish(a);plot.Start(b);plot.Finish(b);
            while(working)await Task.Delay(20);
            if(Model.Network.Links.Length!=before+1)throw new Exception("Connection failed: "+message.Text);
        }
        var mid=new Point(canvas!.Bounds.Width/2,canvas.Bounds.Height/2);
        var a=mid+new Point(-180,-80);var b=mid+new Point(0,-80);
        var c=mid+new Point(180,-80); var d=mid+new Point(180,80);var e=mid+new Point(0,80);
        await Draw(PartKind.Source,a,b);
        await Draw(PartKind.Pump,b,c);
        await Draw(PartKind.Pipe,c,d);
        var path=Path.GetFullPath(Path.Combine(folder,"draft.lpfg"));
        await Store(path,null);
        Home();await Shot("recent");
        if(files.Read().Single().Path!=path)throw new Exception("Missing recent project.");
        await Load(path);
        if(current?.Result!=null || export.IsEnabled)throw new Exception("Unexpected result for an open circuit.");
        await Shot("draft");
        var zoomFocus=new Point(113,170);
        var center=camera.Center;var scale=camera.Scale;
        canvas!.Zoom(1.25,zoomFocus);canvas.Zoom(.8,zoomFocus);
        if(Math.Abs(camera.Center.X-center.X)+Math.Abs(camera.Center.Y-center.Y)>1e-8 ||
            Math.Abs(camera.Scale-scale)>1e-8)throw new Exception("Zoom drift");
        canvas.Start(new(14,14));canvas.Finish(new(74,54));
        if(camera.Center==center)throw new Exception("Panning failed.");
        canvas.Fit();
        Point At(Spot p)=>new(mid.X+(p.X-camera.Center.X)*camera.Scale,mid.Y+(p.Y-camera.Center.Y)*camera.Scale);
        var end=At(Model.Layout!.Nodes["N-04"]);
        var start=At(Model.Layout.Nodes["N-01"]);
        var joint=At(new(0,80));
        await Draw(PartKind.Valve,end,joint);
        await Draw(PartKind.Emitter,joint,start);
        if(current?.Result==null)throw new Exception("Open circuit: "+message.Text);
        await Shot("joined");
        var plot=canvas!;
        var position=At(Model.Layout!.Nodes["N-02"]);
        plot.Start(position);plot.Finish(position+new Point(0,-40));
        if(Model.Layout!.Nodes["N-02"]==new Spot(0,-80) || selected!="N-02")throw new Exception("Node drag failed.");
        Undo(false);
        await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
        var symbol=At(Model.Layout!.Center(Model.Network.Links[0]));
        canvas!.Start(symbol);canvas.Finish(symbol);
        if(selected!=Model.Network.Links[0].Id)throw new Exception("Pick failed.");
        Select("E-01");
        var completed=Model;
        await RemoveSelected();
        if(current?.Result!=null || export.IsEnabled)throw new Exception("Stale result.");
        Undo(false);
        if(!ReferenceEquals(completed,Model))throw new Exception("Undo failed.");
        Undo(true);
        if(current?.Result!=null)throw new Exception("Redo failed.");
        Undo(false);
        var unchanged=File.ReadAllText(path);
        try { ProjectFiles.Save(path,Model,"wrong-hash");throw new Exception("Stale save allowed."); }
        catch(IOException) {}
        if(File.ReadAllText(path)!=unchanged)throw new Exception("Original file lost.");
        await Store(path,originalHash);
        if(files.Read().Length!=1 || files.Read()[0].Parts!=5)throw new Exception("Duplicate recent file.");
        await Store(Path.Combine(folder,"circuit.lpfg"),null);
        Home();
        await ReplaceProject(Drafts.Circuit("Heizkreis"));
        await Shot("circuit");
        await Store(Path.Combine(folder,"template.lpfg"),null);
        Home();
        await ReplaceProject(Demo(),example:true);
        if(Dirty)throw new Exception("Unmodified example marked dirty.");
        await Shot("desktop");
        Width=MinWidth;Height=MinHeight;
        await Task.Delay(150);
        await Shot("compact");
        Width=1320;Height=844;
        await Task.Delay(150);
        metric=1;Section(0);await Shot("temperature");metric=0;
        mode=2;camera.Fit();Section(0);
        await Shot("split");
        Select("S-11",true);
        await Shot("pipe");
        var input=frame.GetVisualDescendants().OfType<TextBox>().First(t=>t.Text=="6");
        input.Text="7,5";
        if(!pending || export.IsEnabled)throw new Exception("Pending changes not detected.");
        await commitInputs!();
        if(((Pipe)Model.Network.Links.Single(l=>l.Id=="S-11")).LengthM!=7.5 || pending)
            throw new Exception("Inspector failed to update.");
        Undo(false);
        mode=1;metric=1;Section(0);await Shot("schedule");
        mode=0;metric=0;camera.Fit();Section(0);
        var root = Path.Combine(folder,"report");
        EngineExport(root);
        foreach (var ext in new[] {"ifc","dxf"})
        {
            await Load(Path.Combine(root,"panel."+ext));
            if (drawing?.Lines.Length != 2) throw new InvalidDataException(ext);
            await Shot(ext);
        }
        saved=Model;
        var legacy=Path.Combine(root,"legacy.loopforge");
        File.Copy(Path.Combine(root,"project.lpfg"),legacy);
        await Load(legacy);
        if(filePath!=null)throw new InvalidDataException("A legacy project should be saved as a new .lpfg file.");
        if (run.DesignSha256!=LoopForge.Application.Engine.Calculate(Demo()).DesignSha256)throw new InvalidDataException("Project replay changed the design.");
        await Apply(Model with {AcceptedDiameterM=.019},1);
        if (!run.Input.Links.OfType<LoopForge.Core.Pipe>().Any(p=>p.DiameterM==.019))
            throw new InvalidDataException("Size selection failed.");
        await Shot("design");
        Section(2);
        await Shot("floor");
        Section(4);
        await Shot("work");
        ShowBuilding(Example<FloorBuilding>("bungalow.floor"));
        if(!ReferenceEquals(host.Content,buildingWorkspace))throw new InvalidDataException("Building project left the main shell.");
        await buildingWorkspace!.VerifyGuide(Shot);
        ShowBuilding(Example<FloorBuilding>("bungalow.floor"));
        await buildingWorkspace!.Verify(folder);
        // Synthetic Revit hand-off. Exercise the same project writer and revision guard as SaveStudy.
        var box=new PlanBox(0,0,4,3);
        var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
            { ModelElement="R",ModelRevision="1",ExternalLoad=new(800,"Synthetic") };
        var originalStudy=BuildingFloor.Empty("Synthetic") with {SourceDocument="Test",
            Rooms=[room],EnvelopeSource=new("Level",[],[],[]){Constructions=[]},
            Distribution=new("Synthetic",16000,1e10,1e10,5000,.1,.02,0,0,0,1e10,[new("A",1)],[new("B",1)])};
        var exchangePath=Path.Combine(folder,"roundtrip.lpfg");
        var priorHash=ProjectFiles.Save(exchangePath,originalStudy,null);
        var fromRevit=Engine.Parse<FloorBuilding>(Engine.Read(exchangePath));
        var edited=fromRevit with {Rooms=[room with {Heating=new RoomHeating(0,
            new("HK","Synthetic",1000,50,1,1,60,1e12)){Layout=new(2,true,1,.6,.1)}}]};
        ProjectFiles.Save(exchangePath,edited,priorHash);
        var replay=Engine.Parse<FloorBuilding>(Engine.Read(exchangePath));
        BuildingReview.MatchSnapshot(originalStudy,replay);
        if(replay.Rooms[0].Heating!=edited.Rooms[0].Heating || replay.Distribution?.RadiatorSettings.Single().Name!="A")
            throw new InvalidDataException("Revit hand-off lost sizing inputs.");
        try { ProjectFiles.Save(exchangePath,originalStudy,priorHash); }
        catch(IOException){return;}
        throw new InvalidDataException("External edit was overwritten.");
    }
}
