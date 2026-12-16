using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LoopForge.Application;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    static TextBlock Overline(string text,string color=Blue)
    {
        var t=T(text,11,color,true);t.LetterSpacing=1.5;return t;
    }

    void Home()
    {
        current=null;saved=null;drawing=null;filePath=null;originalHash=null;
        history.Clear();future.Clear();canvas=null;frame.Content=null;commitInputs=null;pending=false;
        Title="LoopFORGE   ·   Projekte";
        var start=IconButton(PlusIcon,"Neues Projekt",()=>CreatePage(),"Neues Projekt",true);
        var open=IconButton(FolderIcon,"Projekt öffnen",async()=>await Guard(Open),"Projekt öffnen");
        start.Padding=open.Padding=new(18,13);
        var hero=Stack(14,Overline("ARBEITSBEREICH","#89D8DF"),T("Meine Projekte",36,"White",true),
            T("Gebäude erfassen, Heizlast prüfen und Heizflächen auslegen.",16,"#C5DAE7"),Row(start,open));
        hero.Margin=new(34,28);
        var banner=Box(GridOf("*,410",hero,new Blueprint()),Navy,0,false);
        banner.ClipToBounds=true;
        var list=Stack(0);
        var recent=files.Read();
        if(recent.Length==0)
        {
            var empty=Stack(11,IconFor("M3 9A10 10 0 1 1 3 16M3 3V10H10M12 6V13L16 15",Blue,31),
                T("Noch keine Projekte",17,Ink,true),Note("Geöffnete und gespeicherte Projekte erscheinen hier."));
            foreach(var item in empty.Children)item.HorizontalAlignment=HorizontalAlignment.Center;
            empty.Margin=new(12,46);
            list.Children.Add(empty);
        }
        foreach(var entry in recent)
        {
            var available=File.Exists(entry.Path);
            var app=Stack(5,T(entry.Name,15,available?Ink:Muted,true),T(available?entry.Path:"Datei verschoben oder nicht verfügbar",12,Muted));
            var go=ButtonFor("",async()=>await Guard(()=>Load(entry.Path)));
            var columns=GridOf("40,*,126",IconFor(Icons[0],available?Blue:Muted,21),app,
                Stack(4,T(entry.Opened.LocalDateTime.ToString("dd.MM.yyyy  HH:mm"),12,Muted),
                    T(entry.Parts+" Bauteile",12,Muted)));
            go.Content=columns;
            go.Background=Brushes.White;go.BorderThickness=new(0);go.Padding=new(6,14);
            go.HorizontalAlignment=HorizontalAlignment.Stretch;go.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            ToolTip.SetTip(go,entry.Path);
            var remove=IconButton("M5 5L19 19M19 5L5 19","Nur aus der Liste entfernen",()=>{
                Remember(entry.Path,null);Home();
            });
            remove.BorderThickness=new(0);
            list.Children.Add(GridOf("*,Auto",go,remove));
            if(entry!=recent[^1])list.Children.Add(new Border{Height=1,Background=B(Line)});
        }
        var library=Stack(14,T("Zuletzt geöffnet",20,Ink,true),Box(list,pad:12));
        library.Margin=new(0,0,24,0);
        Control Starter(string title,string detail,string icon,Action action)
        {
            var b=ButtonFor("",action);
            b.Content=GridOf("44,*,22",IconFor(icon,Blue,23),Stack(6,T(title,15,Ink,true),Note(detail)),IconFor("M7 3L16 12L7 21",Muted,12));
            b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Padding=new(10,18);b.CornerRadius=new(9);
            return b;
        }
        var starters=Stack(14,T("Schnellstart",20,Ink,true),
            Starter("Heizkreis als Vorlage","Mit sechs Bauteilen beginnen",Icons[0],()=>CreatePage(true)),
            Starter("Bungalow planen","Heizlast und Fußbodenkreise im Grundriss",Icons[3],async()=>await Guard(()=>
                new FloorStudyWindow(Example<LoopForge.Core.FloorBuilding>("bungalow.floor")).ShowDialog(this))),
            Starter("Rohrnetz untersuchen","Ein unabhängiges hydraulisches Schema anlegen",Icons[0],()=>CreatePage(network:true)),
            Starter("Atelier 01 ansehen","Beispiel mit zwei Heizkörpern",Icons[4],async()=>await Guard(()=>ReplaceProject(Demo(),example:true))),
            Note("Vorlage und Beispiel verwenden synthetische Kennwerte."));
        var content=Stack(28,banner,GridOf("*,324",library,starters));
        StartFrame(content);
        Tell("Lokal auf diesem Gerät    ·    Projekte, Netze, IFC und DXF über „Projekt öffnen“ laden.");
    }

    void StartFrame(Control content)
    {
        var brand=Row(Logo(42),T("LoopFORGE",21,Ink,true));
        brand.Spacing=3;
        var header=GridOf("*,Auto",brand,T($"Vorschau  {PreviewVersion}     /     Keine Ausführungsfreigabe",13,Muted));
        var wrap=Stack(26,header,content);
        wrap.MaxWidth=1112;wrap.Margin=new(44,23,44,40);
        Mount(new ScrollViewer {Content=wrap});
    }

    void CreatePage(bool template=false,bool network=false)
    {
        current=null;saved=null;pending=false;commitInputs=null;canvas=null;frame.Content=null;drawing=null;
        history.Clear();future.Clear();filePath=null;originalHash=null;
        Title="LoopFORGE   ·   Neues Projekt";
        var name=new TextBox {Watermark="z. B. Wohnhaus Lindenstraße",MaxLength=120,Height=44,FontSize=16,VerticalContentAlignment=VerticalAlignment.Center};
        var building=new RadioButton {Content="Gebäude planen",GroupName="start",IsChecked=!template&&!network};
        var blank=new RadioButton {Content="Leeres Rohrnetz",GroupName="start",IsChecked=network&&!template};
        var circuit=new RadioButton {Content="Einfacher Heizkreis",GroupName="start",IsChecked=template};
        var create=ButtonFor("Projekt erstellen",async()=>await Guard(async()=>{
            var title=name.Text!.Trim();
            if(building.IsChecked==true)
            {
                Home();
                await new FloorStudyWindow(LoopForge.Core.BuildingFloor.Empty(title)).ShowDialog(this);
            }
            else await ReplaceProject(circuit.IsChecked==true?Drafts.Circuit(title):Drafts.Empty(title));
        }),true);
        create.Padding=new(18,12);create.IsEnabled=false;create.IsDefault=true;
        name.TextChanged+=(_,_)=>create.IsEnabled=!string.IsNullOrWhiteSpace(name.Text);
        var back=ButtonFor("Abbrechen",Home);back.IsCancel=true;
        var buttons=Row(back,create);buttons.HorizontalAlignment=HorizontalAlignment.Right;
        var editor=Stack(20,Overline("PROJEKTE  /  NEU"),T("Neues Projekt",28,Ink,true),
            Stack(7,T("Projektname",14,Ink,true),name),
            Stack(8,T("Ausgangspunkt",14,Ink,true),
                Box(Stack(4,building,Note("Mit Standort, Räumen, Heizlast und Heizflächen beginnen.")),Paper,14),
                Box(Stack(4,blank,Note("Bauteile selbst platzieren und verbinden.")),Paper,14),
                Box(Stack(4,circuit,Note("Erzeuger, Pumpe, zwei Rohre, Ventil und Heizkörper.")),Paper,14)),
            Note("Startwerte sind synthetische Annahmen und lassen sich im Projekt anpassen. Auch offene Netze können gespeichert werden."),buttons);
        var card=Box(editor,pad:32);card.MaxWidth=610;
        StartFrame(card);
        Dispatcher.UIThread.Post(()=>name.Focus());
        Tell("Neue Projekte werden erst beim Speichern als Datei angelegt.");
    }
}

// Axonometric two-branch sketch for the welcome surface. Never instantiates a project.
internal sealed class Blueprint : Control
{
    public Blueprint(){ClipToBounds=true;IsHitTestVisible=false;}
    public override void Render(DrawingContext c)
    {
        Point P(double x,double y,double z=0)=>new(Bounds.Width/2+(x-y)*.91,Bounds.Height/2+12+(x+y)*.39-z);
        Pen Line(string color,double width=1)=>new(Brush.Parse(color),width,lineCap:PenLineCap.Round);
        var grid=Line("#213F55");var fine=Line("#54829A");var edge=Line("#82B1C5",1.3);
        var hot=Line("#FF994C",3.3);var cold=Line("#55CCDA",3.3);
        for(int i=-500;i<=500;i+=25)
        {
            c.DrawLine(grid,P(i,-500),P(i,500));c.DrawLine(grid,P(-500,i),P(500,i));
        }
        void Box(double x,double y,double w,double d,double h)
        {
            var vertices=new[]{P(x,y),P(x+w,y),P(x+w,y+d),P(x,y+d)};
            for(int i=0;i<4;i++)
            {
                var a=vertices[i];var b=vertices[(i+1)%4];
                c.DrawLine(fine,a,b);c.DrawLine(edge,a-new Vector(0,h),b-new Vector(0,h));
                c.DrawLine(edge,a,a-new Vector(0,h));
            }
        }
        Box(-126,12,43,42,59);
        c.DrawEllipse(Brush.Parse("#18394F"),edge,P(-104,54,30),10,10);
        c.DrawLine(hot,P(-83,30,44),P(-48,30,44));
        c.DrawLine(hot,P(-48,30,44),P(-48,-96,44));
        c.DrawLine(cold,P(-83,42,7),P(130,42,7));
        c.DrawLine(cold,P(130,42,7),P(130,-96,7));
        foreach(int y in new[]{-96,0})
        {
            c.DrawLine(hot,P(-48,y,44),P(4,y,44));
            c.DrawLine(cold,P(83,y,7),P(130,y,7));
            Box(4,y-8,79,8,48);
            for(int i=8;i<83;i+=6)c.DrawLine(edge,P(i,y,4),P(i,y,44));
            foreach(var pair in new[]{(P(-48,y,44),hot),(P(130,y,7),cold)})
                c.DrawEllipse(Brush.Parse("#10283C"),pair.Item2,pair.Item1,4,4);
        }
    }
}
