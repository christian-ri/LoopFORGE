using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LoopForge.Application;
using LoopForge.Core;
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
}
