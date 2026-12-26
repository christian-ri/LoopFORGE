using System.Text.Json;
using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;
using LoopForge.Exchange;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace : Window
{
    const string Ink = "#14293C", Muted = "#52677D", Accent = "#00786E", Blue = "#086E82", Line = "#DAE3EC";
    static readonly string PreviewVersion=typeof(Workspace).Assembly.GetName().Version!.ToString(2);
    static readonly string[] Titles = ["Rohrnetz","Varianten","Heizfläche","IFC & DXF","Nachweise"];
    static readonly string[] Icons = [
        "M3 3H9V9H3ZM15 15H21V21H15ZM3 15H9V21H3ZM6 9V15M9 6H18V15",
        "M3 5H8M12 5H21M3 12H14M18 12H21M3 19H6M10 19H21M8 3H12V7H8ZM14 10H18V14H14ZM6 17H10V21H6Z",
        "M3 21V5Q3 2 6 2T9 5V18Q9 21 12 21T15 18V5Q15 2 18 2T21 5V21",
        "M12 2L22 7L12 12L2 7ZM2 12L12 17L22 12M2 17L12 22L22 17",
        "M4 2H15L20 7V22H4ZM14 2V8H20M8 12H16M8 17H14"];
    static IBrush B(string color) => Brush.Parse(color);
    static TextBlock T(string? text,double font=14,string color=Ink,bool bold=false) => new()
    {
        Text=text,FontSize=font,Foreground=B(color),FontWeight=bold ? FontWeight.SemiBold : FontWeight.Normal,
        VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis
    };
    static TextBlock Note(string? text,string color=Muted)
    {
        var t=T(text,13,color); t.TextWrapping=TextWrapping.Wrap; t.TextTrimming=TextTrimming.None; return t;
    }
    static StackPanel Stack(double gap,params Control[] controls)
    {
        var s=new StackPanel {Spacing=gap};
        foreach (var c in controls) s.Children.Add(c);
        return s;
    }
    static StackPanel Row(params Control[] controls)
    {
        var s=Stack(10,controls); s.Orientation=Orientation.Horizontal; return s;
    }
    static Grid GridOf(string columns,params Control[] items)
    {
        var g=new Grid {ColumnDefinitions=new ColumnDefinitions(columns)};
        for(int i=0;i<items.Length;i++){ Grid.SetColumn(items[i],i);g.Children.Add(items[i]); }
        return g;
    }
    static Border Box(Control c,string bg="#FFFFFF",int pad=18,bool outlined=true) => new()
    {
        Child=c,Background=B(bg),Padding=new Thickness(pad),CornerRadius=new CornerRadius(9),
        BorderBrush=B(Line),BorderThickness=new Thickness(outlined ? 1 : 0)
    };
    static Button ButtonFor(string label,Action? action=null,bool primary=false)
    {
        var button=new Button { Content=label,Foreground=primary?Brushes.White:B(Ink),Background=B(primary ? Accent : "#FFFFFF"),
            BorderBrush=B(primary ? Accent : Line),FontSize=13,FontWeight=FontWeight.SemiBold,CornerRadius=new(6),
            Padding=new(14,9),VerticalContentAlignment=VerticalAlignment.Center };
        button.Resources["ButtonBackgroundPointerOver"]=B(primary?"#00675D":"#E8F3F6");
        button.Resources["ButtonBackgroundPressed"]=B(primary?"#005B53":"#DAE9EF");
        if(action!=null)button.Click+=(_,_)=>action();
        return button;
    }
    static Stream Resource(string name)
    {
        var a=typeof(Workspace).Assembly;
        return a.GetManifestResourceStream(typeof(Workspace).Namespace+"."+name)
            ?? throw new InvalidDataException("Missing desktop resource: "+name);
    }
    static T Example<T>(string name) where T:class
    {
        using var s=Resource(name+".json");using var m=new MemoryStream();s.CopyTo(m);return Engine.Parse<T>(m.ToArray());
    }
    static Project Demo() => new(Example<Network>("two-pipe"),true,Example<DesignInput>("products"),
        Example<FloorInput>("floor"),Example<WorkPlan>("work"));

    sealed record Revision(Project Project,Run? Result,string? Selection,string? Error=null);
    Revision? current;
    FloorStudyWindow? buildingWorkspace;
    Project? saved;
    string? filePath,originalHash;
    Run run=>current?.Result ?? throw new InvalidOperationException("Bitte zuerst das Netz berechnen.");
    Project Model=>current!.Project;
    string? selected
    {
        get=>current?.Selection;
        set=>current=current! with { Selection=value };
    }
    readonly EditHistory<Revision> history=new();
    bool Dirty=>current!=null && (!ReferenceEquals(saved,Model) || pending);
    readonly ProjectFiles files;
    Drawing? drawing;
    int page,metric,mode;
    bool working,closing,pending,dialog;
    readonly TextBlock message=T("",13,Muted);
    readonly ContentControl frame=new() {HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    readonly StackPanel menu=Stack(4);
    readonly TextBlock projectTitle=T("",16,Ink,true),status=T("",12,Muted);
    readonly Button undo,redo,export;
    readonly Control shell;
    readonly Camera camera=new();
    PartKind? tool;
    NetworkCanvas? canvas;
    Func<Task>? commitInputs;
    const string Paper="#F2F6F9";
    const string HomeIcon="M2 11L12 2L22 11M5 9V21H10V14H14V21H19V9";
    const string FolderIcon="M2 6Q2 4 4 4H10L12 7H20Q22 7 22 9V19Q22 21 20 21H4Q2 21 2 19ZM2 10H22";
    const string PlusIcon="M12 3V21M3 12H21";
    static Control IconFor(string path,string color=Ink,double size=17)=>new Avalonia.Controls.Shapes.Path {
        Data=Geometry.Parse(path),Stroke=B(color),StrokeThickness=1.65,Width=size,Height=size,
        VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.Uniform};
    static Button IconButton(string path,string tip,Action action,string text="",bool primary=false)
    {
        var b=ButtonFor("",action,primary);
        var icon=IconFor(path,primary?"White":Ink,16);
        b.Content=text.Length==0?icon:Row(icon,T(text,13,primary?"White":Ink,true));
        b.Padding=new(10,8);
        ToolTip.SetTip(b,tip);
        Avalonia.Automation.AutomationProperties.SetName(b,tip);
        return b;
    }
    static Grid Vertical(string heights,params Control[] children)
    {
        var g=new Grid {RowDefinitions=new RowDefinitions(heights)};
        for(int i=0;i<children.Length;i++){ Grid.SetRow(children[i],i);g.Children.Add(children[i]); }
        return g;
    }
    static Control Logo(double size)
    {
        using var image=Resource("Mark.png");
        return new Image {Source=new Bitmap(image),Width=size,Height=size};
    }

    public Workspace(string? settingsDirectory=null)
    {
        files=new(settingsDirectory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LoopFORGE"));
        var preferences=files.ReadStudio();
        studioCollapsed=preferences.SidebarCollapsed;inspectorHidden=preferences.InspectorHidden;inspectorWidth=preferences.InspectorWidth;
        preferGuide=preferences.Guided;
        studioGeometryMode=Math.Clamp(preferences.GeometryMode,0,2);
        Width=1320;Height=844;MinWidth=1060;MinHeight=680;Background=B(Paper);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        using var ico=Resource("App.ico"); Icon=new WindowIcon(ico);
        var side=new DockPanel {Margin=new(8,15)};
        var info=T(PreviewVersion,12,Muted);info.HorizontalAlignment=HorizontalAlignment.Center;
        DockPanel.SetDock(info,Dock.Bottom);side.Children.Add(info);
        var home=Nav("Projekte",HomeIcon,async()=>await Guard(async()=>{if(await Leave())Home();}),false);
        var rule=new Border{Background=B(Line),Height=1,Margin=new(6,5)};
        side.Children.Add(Stack(10,Logo(43),home,rule,menu));
        undo=IconButton("M9 4L2 11L9 18M2 11H15Q22 11 22 19","Rückgängig",()=>Undo(false));
        redo=IconButton("M15 4L22 11L15 18M22 11H9Q2 11 2 19","Wiederholen",()=>Undo(true));
        export=IconButton("M12 3V16M6 9L12 3L18 9M3 15V21H21V15","Bericht exportieren",async()=>await Guard(Export),"Bericht");
        var tools=Row(undo,redo,IconButton(FolderIcon,"Projekt oder Zeichnung öffnen",async()=>await Guard(Open)),
            ButtonFor("Speichern",async()=>await Guard(async()=>await SaveProject())),
            ButtonFor("Speichern als …",async()=>await Guard(async()=>await SaveProject(true))),export);
        tools.Spacing=7;
        var top=GridOf("*,Auto",Row(StudioBrand(),Stack(3,projectTitle,status)),tools);
        var header=new Border {Child=top,Padding=new(20,12),Background=Brushes.White,BorderBrush=B(Line),BorderThickness=new(0,0,0,1)};
        shell=GridOf("100,*",new Border {Child=side,Background=B("#F2F6F7"),BorderBrush=B(Line),BorderThickness=new(0,0,1,0)},Vertical("Auto,*",header,frame));
        AddHandler(KeyDownEvent,Shortcuts,RoutingStrategies.Tunnel);
        Closing+=async (_,e)=>
        {
            if(closing)return;
            if(working || dialog || buildingWorkspace?.Busy==true){e.Cancel=true;return;}
            if(!Dirty && buildingWorkspace?.Dirty!=true)return;
            e.Cancel=true;
            await Guard(async()=>{
                if(!await Leave())return;
                closing=true;Dispatcher.UIThread.Post(Close);
            });
        };
        Closed+=(_,_)=>ReleaseBuilding();
        Home();
    }

    static Button Nav(string text,string path,Action go,bool active)
    {
        var icon=IconFor(path,active?Accent:Muted,19);
        var label=T(text,12,active?Accent:Ink,active);
        label.HorizontalAlignment=HorizontalAlignment.Center;
        var b=ButtonFor("",go);
        b.Content=Stack(6,icon,label);
        b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Center;
        b.Resources["ButtonBackgroundPointerOver"]=B(StudioTint);
        b.Resources["ButtonBackgroundPressed"]=B("#D1E9E5");
        b.Height=63;b.Padding=new(1);b.Background=active?B(StudioTint):Brushes.Transparent;b.BorderThickness=new(0);
        return b;
    }

    readonly ContentControl host=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    void Mount(Control body)
    {
        host.Content=body;
        if(Content!=null)return;
        var foot=new Border{Child=message,Padding=new(18,9),Background=Brushes.White,BorderBrush=B(Line),BorderThickness=new(0,1,0,0)};
        var root=Vertical("*,Auto",host,foot);root.Background=B(Paper);Content=root;
    }

    void Refresh()
    {
        if(current==null)return;
        undo.IsEnabled=history.CanUndo || pending; redo.IsEnabled=!pending && history.CanRedo;
        export.IsEnabled=current.Result!=null && !pending;
        string name=Model.Network.Name+(Dirty?"  •":"");
        Title=name+"  ·  LoopFORGE";
        projectTitle.Text=name+"     /     "+Titles[page];
        status.Text=(pending?"Eingabe übernehmen":current.Result==null?"Entwurf":run.Status switch {
            Status.FEASIBLE=>"Berechnet",Status.REVIEW_REQUIRED=>"Berechnet · Prüfung offen",_=>"Prüfen · "+run.Status})+
            "    ·    "+(filePath==null?"Nicht gespeichert":Dirty?"Geändert":"Gespeichert")+"    ·    Keine Freigabe";
        status.Foreground=B(current.Result==null||pending?"#93501C":Blue);
        ToolTip.SetTip(projectTitle,filePath??Model.Network.Name);
    }

    void Section(int i)
    {
        page=i;menu.Children.Clear();pending=false;commitInputs=null;canvas=null;
        if(i!=0)tool=null;
        Refresh();
        for (int k=0;k<Titles.Length;k++)
        {
            int target=k;
            menu.Children.Add(Nav(Titles[k],Icons[k],()=>{if(Ready())Section(target);},i==k));
        }
        var body=i switch {
            0=>NetworkPage(),3=>CadPage(),
            _ when current?.Result==null=>Box(Stack(14,TitleFor(Titles[i]),Note("Hierfür braucht das Projekt einen berechneten Betriebspunkt."),
                ButtonFor("Zum Rohrnetz",()=>Section(0),true))),
            1=>DesignPage(),2=>PanelPage(),_=>ReportPage()};
        body.Margin=i==0?new Thickness(16,12):new Thickness(24,20);
        frame.Content=i==0?body:new ScrollViewer {Content=body};
        Tell(current?.Error ?? (tool!=null?DrawHint:Model.StartingValues is {Length:>0}
            ?"Synthetische Startwerte prüfen   ·   "+string.Join(", ",Model.StartingValues)
            :Model.Network.Origin.StartsWith("Synthetic",StringComparison.Ordinal)
            ?"Synthetische Beispieldaten · Kennwerte und Einstellungen vor der Verwendung prüfen."
            :Model.Network.Origin.StartsWith("User draft",StringComparison.Ordinal)
            ?"Entwurf · Startwerte sind synthetische Annahmen. Kennwerte und Einheiten prüfen.":Model.Network.Origin),current?.Error!=null);
    }

    void Tell(string text,bool error=false)
    {
        message.Text=text;message.Foreground=B(error?"#AC3527":Muted);ToolTip.SetTip(message,text);
    }

    bool Ready()
    {
        if(working||dialog)return false;
        if(!pending)return true;
        Tell("Geänderte Eigenschaften erst übernehmen oder mit Esc verwerfen.",true);
        return false;
    }

    void Shortcuts(object? sender,KeyEventArgs e)
    {
        if(working||dialog)return;
        bool cmd=(e.KeyModifiers & (KeyModifiers.Meta|KeyModifiers.Control))!=0;
        bool shift=e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool typing=FocusManager?.GetFocusedElement() is TextBox;
        if(cmd && e.Key==Key.O) _=Guard(Open);
        else if(cmd && e.Key==Key.N) _=Guard(async()=>{if(await Leave())CreatePage();});
        else if(buildingWorkspace is {} study)
        {
            if(cmd && e.Key==Key.S){study.SaveFromShell();e.Handled=true;}
            else if(cmd && !typing && e.Key is Key.Z or Key.Y){study.UndoFromShell(shift || e.Key==Key.Y);e.Handled=true;}
            return;
        }
        else if(current==null)return;
        else if(cmd && e.Key==Key.S) _=Guard(async()=>await SaveProject(shift));
        else if(cmd && !typing && e.Key is Key.Z or Key.Y)Undo(shift || e.Key==Key.Y);
        else if(e.Key==Key.Escape && page==0){tool=null;Section(0);}
        else if(page==0 && !typing && e.Key is Key.Delete or Key.Back && selected!=null && Ready()) _=Guard(RemoveSelected);
        else return;
        e.Handled=true;
    }

    async Task Guard(Func<Task> work)
    {
        if(working||dialog||buildingWorkspace?.Busy==true)return;
        working=true;
        var root=Content as Control;
        if(root!=null)root.IsHitTestVisible=false;
        try
        {
            string? before=message.Text;
            Tell("Wird verarbeitet …");await work();
            if(message.Text=="Wird verarbeitet …")Tell(before??"");
        }
        catch(Exception ex){ Tell(Describe(ex),true); }
        finally {if(root!=null)root.IsHitTestVisible=true;working=false;Refresh();}
    }

    static string Describe(Exception e)=> e switch
    {
        EngineeringException ex => (ex.Issue.Component is {} id?id+" · ":"")+(ex.Issue.Code switch {
            "graph.disconnected"=>"Getrennte Teilnetze verbinden und erneut berechnen.",
            "graph.cycles"=>"Ein geschlossenes Netz mit 1 bis 64 unabhängigen Kreisen ist erforderlich.",
            "graph.bridge"=>"Für diesen Abschnitt fehlt der Rückweg.",
            "edge.endpoint"=>"Zwei unterschiedliche Anschlüsse wählen.",
            "edge.characteristic"=>"Kennwerte, Durchmesser, Längen und Höhenunterschied prüfen.",
            "balance.targets"=>"Für den Abgleich werden Ventile, Heizlast, Spreizung und Toleranz benötigt.",
            "balance.limit"=>"Zu viele Ventilvarianten. Bitte auf höchstens 4.096 Kombinationen reduzieren.",
            "case.size"=>"Bis zu 256 Knoten und 384 Bauteile sind möglich.",
            _=>ex.Message}),
        FileNotFoundException=>"Datei nicht gefunden. Bitte den neuen Speicherort über „Öffnen“ wählen.",
        JsonException=>"Das Dateiformat ist ungültig oder unvollständig. Bitte die Projektdatei prüfen.",
        _=>e.Message
    };

    static async Task<Revision> Evaluate(Project p,string? selection,Measurements? field=null)
    {
        if(p.Network.Links.Length==0)return new(p,null,null);
        var open=Drafts.OpenEnds(p.Network);
        if(open.Length>0)return new(p,null,selection);
        try{return new(p,await Task.Run(()=>Engine.Calculate(p,field)),selection);}
        catch(EngineeringException ex) when(field==null){return new(p,null,selection,Describe(ex));}
    }

    void Push(Revision revision,int target)
    {
        history.Record(current!);
        current=revision;Section(target);SaveNetworkRecovery();
    }

    void Undo(bool forward)
    {
        if(working || dialog || current==null)return;
        if(pending){Section(page);Tell("Eingabe verworfen.");return;}
        if(history.Move(current,forward) is not {} next)return;
        current=next;tool=null;
        Section(page);
        SaveNetworkRecovery();
        Tell(forward?"Wiederhergestellt.":"Rückgängig gemacht.");
    }

    async Task Apply(Project project,int target,Measurements? field=null)
    {
        var result=await Task.Run(()=>Engine.Calculate(project,field));
        Push(new(project,result,selected),target);
    }

    async Task Change(Project project,string? selection)
    {
        var before=Model;
        project=Drafts.Prepare(project);
        var losses=new List<string>();
        if(before.Catalog!=null && project.Catalog==null)losses.Add("Katalogzuordnung");
        if(before.Scenario!=null && project.Scenario==null)losses.Add("Szenario");
        if(before.Plan!=null && project.Plan==null)losses.Add("Arbeitsplan");
        if(losses.Count>0 && await Ask("Zuordnungen lösen?",
            "Diese Änderung macht folgende Daten ungültig und entfernt sie aus dem Entwurf: "+string.Join(", ",losses)+".",
            "Ändern")!=1)return;
        var next=await Evaluate(project,selection);
        Push(next,0);
    }

    void Reposition(Schematic layout,string? id)
    {
        if(!Ready())return;
        layout.Check(Model.Network);
        Push(current! with {Project=Model with {Layout=layout},Selection=id},0);
    }

    async Task<int> Ask(string title,string text,string yes,string? discard=null)
    {
        dialog=true;
        try
        {
            var w=new Window{Title=title,CanResize=false,Width=480,SizeToContent=SizeToContent.Height,
                Background=Brushes.White,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
            var buttons=Row(ButtonFor("Abbrechen",()=>w.Close(0)));
            if(discard!=null)buttons.Children.Add(ButtonFor(discard,()=>w.Close(2)));
            buttons.Children.Add(ButtonFor(yes,()=>w.Close(1),true));
            buttons.HorizontalAlignment=HorizontalAlignment.Right;
            var content=Stack(20,TitleFor(title),Note(text),buttons);
            content.Margin=new(24);
            w.Content=content;
            w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)w.Close(0);};
            return await w.ShowDialog<int>(this);
        }
        finally {dialog=false;}
    }

    async Task<bool> Leave()
    {
        if(buildingWorkspace is {} study)return await study.LeaveStudy();
        if(!Dirty)return true;
        var choice=await Ask("Änderungen speichern?",Model.Network.Name+" enthält ungespeicherte Änderungen.","Speichern","Verwerfen");
        if(choice==2){files.Forget();return true;}
        return choice==1 && await SaveProject();
    }

    async Task<bool> SaveProject(bool copy=false)
    {
        if(pending && commitInputs!=null){await commitInputs();if(pending)return false;}
        string? path=copy?null:filePath;
        string? expected=copy?null:originalHash;
        if(path==null)
        {
            var name=string.Concat(Model.Network.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Projekt speichern",
                SuggestedFileName=name+(copy?" – Kopie":"")+"."+ProjectFormat.Extension,DefaultExtension=ProjectFormat.Extension,ShowOverwritePrompt=true,
                FileTypeChoices=[new FilePickerFileType("LoopFORGE"){Patterns=[ProjectFormat.Pattern]}]});
            if(file?.TryGetLocalPath() is not string destination)return false;
            path=destination;
            if(File.Exists(path))expected=path==filePath?originalHash:ProjectFiles.Fingerprint(Engine.Read(path));
        }
        await Store(path,expected);
        return true;
    }

    async Task Store(string path,string? expected)
    {
        var model=Model;
        originalHash=await Task.Run(()=>ProjectFiles.Save(path,model,expected));
        filePath=path;saved=model;SaveNetworkRecovery();
        Tell("Gespeichert   ·   "+path);
        Remember(path,model);
        Refresh();
    }

    void Remember(string path,Project? project)
    {
        try{files.Remember(path,project);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { Tell("Liste der letzten Projekte konnte nicht aktualisiert werden.",true); }
    }

    async Task ReplaceProject(Project p,string? path=null,byte[]? source=null,bool example=false)
    {
        p=Drafts.Prepare(p);
        var first=p.Network.Links.OfType<Emitter>().FirstOrDefault()?.Id??p.Network.Links.FirstOrDefault()?.Id;
        var revision=await Evaluate(p,first);
        var oldHash=originalHash;
        if(!await Leave())return;
        if(path!=null && filePath==path && oldHash!=originalHash && originalHash!=ProjectFiles.Fingerprint(source!))
        {
            Tell("Die Datei wurde zwischenzeitlich geändert. Bitte nochmals öffnen.",true);
            return;
        }
        ReleaseBuilding();
        current=revision;drawing=null;
        saved=path!=null || example?p:null;
        filePath=path!=null && ProjectFormat.IsCurrent(path)?path:null;
        originalHash=filePath==null?null:ProjectFiles.Fingerprint(source!);
        history.Clear();tool=null;metric=BranchView;mode=0;camera.Fit();
        Mount(shell);Section(0);SaveNetworkRecovery();
        if(path!=null)Remember(path,p);
    }

    async Task Open()
    {
        if (await Pick(ProjectFormat.Extension,"loopforge","json","ifc","dxf","dwg") is string path)await Load(path);
    }

    public Task OpenPath(string path)=>Guard(()=>Load(path));

    async Task Load(string path,double? scale=null,bool importBuilding=false)
    {
        path=Path.GetFullPath(path);
        if(Path.GetExtension(path).ToLowerInvariant() is ".ifc" or ".dxf" or ".dwg")
        {
            if(pending){Tell("Bitte Änderungen an den Eigenschaften übernehmen oder verwerfen.",true);return;}
            if(Path.GetExtension(path).Equals(".ifc",StringComparison.OrdinalIgnoreCase) && await OpenIfc(path,importBuilding))return;
            var input=await Task.Run(()=>Drawing.Open(path,scale));
            if(current==null)await ReplaceProject(Drafts.Empty(Path.GetFileNameWithoutExtension(path)));
            if(current==null)return;
            drawing=input;Section(3);return;
        }
        var bytes=await Task.Run(()=>Engine.Read(path));
        using var doc=ProjectFormat.ReadObject(bytes);
        if(ProjectFormat.ContainsBuilding(doc.RootElement))
        {
            var building=Engine.Parse<FloorBuilding>(bytes);
            if(await Leave())ShowBuilding(building,path,ProjectFiles.Fingerprint(bytes));
        }
        else if(doc.RootElement.TryGetProperty("network",out _))await ReplaceProject(Engine.Parse<Project>(bytes),path,bytes);
        else if(doc.RootElement.TryGetProperty("ports",out _))await Compile(Engine.Parse<Snapshot>(bytes));
        else await ReplaceProject(new Project(Engine.Parse<Network>(bytes),false),path,bytes);
    }

    void ShowBuilding(FloorBuilding building,string? path=null,string? hash=null)
    {
        var next=new FloorStudyWindow(this,building,path,hash);
        ReleaseBuilding();
        current=null;saved=null;pending=false;commitInputs=null;canvas=null;drawing=null;
        buildingWorkspace=next;
        Mount(next);
        if(path!=null)RememberBuilding(path,building);
    }

    void ReleaseBuilding()
    {
        buildingWorkspace?.Release();
        buildingWorkspace=null;
    }

    void RememberBuilding(string path,FloorBuilding building)
    {
        try{files.RememberBuilding(path,building);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {Tell("Liste der letzten Projekte konnte nicht aktualisiert werden.",true);}
    }

    async Task Compile(Snapshot snapshot)
    {
        Tell("Geprüfte Zuordnung für "+snapshot.Document+" wählen.");
        if(await Pick("json") is not string path)return;
        var compiled=Mapping.Compile(snapshot,Engine.Parse<Enrichment>(Engine.Read(path)));
        if(compiled.Network==null)throw new InvalidDataException(string.Join(" ",compiled.Issues.Select(x=>x.Message)));
        await ReplaceProject(new(compiled.Network,true));
    }
}
