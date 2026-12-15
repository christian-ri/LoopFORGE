using System.Text.Json;
using Avalonia;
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
    const string Ink = "#14293C", Muted = "#52677D", Accent = "#F48A43", Blue = "#176F87", Line = "#DAE3EC";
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
    static Button ButtonFor(string label,Action action,bool primary=false)
    {
        var button=new Button { Content=label,Foreground=B(Ink),Background=B(primary ? Accent : "#FFFFFF"),
            BorderBrush=B(primary ? Accent : Line),FontSize=13,FontWeight=FontWeight.SemiBold,CornerRadius=new(6),
            Padding=new(14,9),VerticalContentAlignment=VerticalAlignment.Center };
        button.Click+=(_,_)=>action();return button;
    }
    static Stream Resource(string name)
    {
        var a=typeof(Workspace).Assembly;
        return a.GetManifestResourceStream(a.GetManifestResourceNames().Single(x=>x.EndsWith(name,StringComparison.Ordinal)))!;
    }
    static T Example<T>(string name) where T:class
    {
        using var s=Resource(name+".json");using var m=new MemoryStream();s.CopyTo(m);return Engine.Parse<T>(m.ToArray());
    }
    static Project Demo() => new(Example<Network>("two-pipe"),true,Example<DesignInput>("products"),
        Example<FloorInput>("floor"),Example<WorkPlan>("work"));

    Run run=Engine.Calculate(Demo());
    Project Model=>run.Original;
    Drawing? drawing;
    int page, metric;
    string? selected;
    bool working;
    readonly TextBlock message=T("",13,Muted);
    readonly ContentControl frame=new() {HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    readonly StackPanel menu=Stack(5);
    readonly TextBlock projectTitle=T("",16,Ink,true),status=T("",12,"#834613",true);
    readonly Button undo;
    readonly Stack<Run> history=new();

    public Workspace()
    {
        Title="LoopFORGE   ·   Flow Optimization, Routing and Graph Engineering";
        Width=1220;Height=816;MinWidth=1030;MinHeight=680;Background=B("#F2F5F9");
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        using var ico=Resource("App.ico"); Icon=new WindowIcon(ico);
        using var image=Resource("Mark.png");
        var mark=new Image { Source=new Bitmap(image),Width=44,Height=44 };
        var logo=Row(mark,T("LoopFORGE",20,"White",true));logo.Spacing=4;
        var category=T("PLANUNG",11,"#A6B6C5",true);category.LetterSpacing=1.6;category.Margin=new(12,26,0,0);
        var side=new DockPanel {Margin=new(14,19)};
        var info=Stack(6,T("VORSCHAU   /   0.2",11,"#A6B6C5",true),Note("Keine Ausführungsfreigabe","#F9B47D"));
        info.Margin=new(10,0);DockPanel.SetDock(info,Dock.Bottom);side.Children.Add(info);
        side.Children.Add(Stack(15,logo,category,menu));
        undo=ButtonFor("Zurück",()=>{run=history.Pop();Section(page);});
        var tools=Row(undo,ButtonFor("Öffnen",async()=>await Guard(Open)),
            ButtonFor("Speichern als …",async()=>await Guard(()=>Save("loopforge",null))),
            ButtonFor("Bericht exportieren",async()=>await Guard(Export),true));
        var top=GridOf("*,Auto",Stack(3,projectTitle,status),tools);
        top.VerticalAlignment=VerticalAlignment.Center;
        var area=new DockPanel {Background=B("#F2F5F9")};
        var header=new Border {Child=top,Padding=new(24,14),Background=Brushes.White,BorderBrush=B(Line),BorderThickness=new(0,0,0,1)};
        DockPanel.SetDock(header,Dock.Top);area.Children.Add(header);
        var footer=new Border{Child=message,Padding=new(24,10),Background=Brushes.White,BorderBrush=B(Line),BorderThickness=new(0,1,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);area.Children.Add(footer);
        area.Children.Add(frame);
        Content=GridOf("196,*",new Border {Child=side,Background=B("#112337")},area);
        Section(0);
    }

    void Section(int i)
    {
        page=i;menu.Children.Clear();undo.IsEnabled=history.Count>0;
        for (int k=0;k<Titles.Length;k++)
        {
            int target=k;
            var icon=new Avalonia.Controls.Shapes.Path { Data=Geometry.Parse(Icons[k]),Stroke=B(i==k ? Accent : "#B9CAD9"),
                StrokeThickness=1.7,Width=19,Height=19,Stretch=Stretch.Uniform };
            var b=ButtonFor("",()=>Section(target));b.Content=Row(icon,T(Titles[k],14,i==k?"White":"#CDDBE6",i==k));
            b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Resources["ButtonBackgroundPointerOver"]=B("#304C69");
            b.Resources["ButtonBackgroundPressed"]=B("#263F58");
            b.Height=45;b.Background=B(i==k?"#263F58":"#112337");b.BorderThickness=new(0);
            menu.Children.Add(b);
        }
        projectTitle.Text=Model.Network.Name+"    /    "+Titles[i];
        status.Text=run.Status+"    ·    Keine Freigabe";
        Tell(Model.Network.Origin);
        var body=i switch {0=>NetworkPage(),1=>DesignPage(),2=>PanelPage(),3=>CadPage(),_=>ReportPage()};
        body.Margin=new Thickness(24,20);
        frame.Content=new ScrollViewer {Content=body};
    }

    void Tell(string text,bool error=false)
    {
        message.Text=text;message.Foreground=B(error?"#B43B2C":Muted);ToolTip.SetTip(message,text);
    }
    async Task Guard(Func<Task> work)
    {
        if(working)return;
        working=true;undo.IsEnabled=false;
        try {Tell("Wird verarbeitet …");await work();if(message.Text=="Wird verarbeitet …")Tell(Model.Network.Origin);}
        catch(Exception ex){Tell(ex.Message,true);}
        finally {working=false;undo.IsEnabled=history.Count>0;}
    }
    async Task Apply(Project project,int target,Measurements? field=null)
    {
        var calculated=await Task.Run(()=>Engine.Calculate(project,field));
        history.Push(run);run=calculated;Section(target);
    }
    async Task<string?> Pick(params string[] types)
    {
        var files=await StorageProvider.OpenFilePickerAsync(new() {AllowMultiple=false,Title="Datei öffnen",
            FileTypeFilter=[new FilePickerFileType(string.Join(", ",types)){Patterns=types.Select(t=>"*."+t).ToArray()}]});
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    async Task Open()
    {
        if (await Pick("loopforge","json","ifc","dxf") is string path) await Load(path);
    }
    public Task OpenPath(string path)=>Guard(()=>Load(path));
    async Task Load(string path,double? scale=null)
    {
        if(Path.GetExtension(path).ToLowerInvariant() is ".ifc" or ".dxf")
        {
            drawing=await Task.Run(()=>Drawing.Open(path,scale));Section(3);return;
        }
        var bytes=await Task.Run(()=>Engine.Read(path));
        using var doc=JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble)?3:0));
        if(doc.RootElement.TryGetProperty("network",out _)) await Apply(Engine.Parse<Project>(bytes),0);
        else if(doc.RootElement.TryGetProperty("ports",out _)) await Compile(Engine.Parse<Snapshot>(bytes));
        else await Apply(new Project(Engine.Parse<Network>(bytes),false),0);
    }
    async Task Compile(Snapshot snapshot)
    {
        Tell("Geprüfte Zuordnung für "+snapshot.Document+" wählen.");
        if(await Pick("json") is not string path)return;
        var solved=Mapping.Compile(snapshot,Engine.Parse<Enrichment>(await File.ReadAllBytesAsync(path)));
        if(solved.Network==null) throw new InvalidDataException(string.Join(" ",solved.Issues.Select(x=>x.Message)));
        await Apply(new(solved.Network,true),0);
    }
    async Task Save(string extension,Drawing? data)
    {
        var f=await StorageProvider.SaveFilePickerAsync(new(){Title="Neue Datei erstellen",SuggestedFileName="LoopFORGE."+extension,
            DefaultExtension=extension,FileTypeChoices=[new FilePickerFileType(extension){Patterns=["*."+extension]}]});
        if(f?.TryGetLocalPath() is not string path)return;
        if(!path.EndsWith("."+extension,StringComparison.OrdinalIgnoreCase))throw new IOException("Dateiendung prüfen.");
        if(data==null)Engine.WriteNew(path,JsonSerializer.Serialize(Model,Engine.Json));
        else if(extension=="json" && data.Ports!=null)Engine.WriteNew(path,JsonSerializer.Serialize(data.Ports,Engine.Json));
        else await Task.Run(()=>Engine.ExportDrawing(data,path));
        Tell("Gespeichert   ·   "+path);
    }
    void EngineExport(string folder)=>Engine.Export(run,folder,true);
    async Task Export()
    {
        var folders=await StorageProvider.OpenFolderPickerAsync(new(){Title="Ziel für neuen Berichtsordner"});
        if(folders.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
        string folder=Path.Combine(path,"LoopFORGE-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        await Task.Run(()=>EngineExport(folder));Tell("Bericht   ·   "+Path.Combine(folder,"report.html"));
    }
}
