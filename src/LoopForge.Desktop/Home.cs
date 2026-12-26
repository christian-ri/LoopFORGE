using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    static TextBlock Overline(string text,string color=Blue)
    {
        var t=T(text,11,color,true);t.LetterSpacing=1.5;return t;
    }

    void Home()
    {
        ReleaseBuilding();
        current=null;saved=null;drawing=null;filePath=null;originalHash=null;
        history.Clear();canvas=null;frame.Content=null;commitInputs=null;pending=false;
        Title="LoopFORGE · Projekte";
        var actions=Row(StudioAction("Neues Projekt",()=>CreatePage(),true),
            StudioAction("Projekt öffnen",()=>_=Guard(Open)),
            StudioAction("Grundriss importieren",()=>CreatePage(import:true)),
            StudioAction("IFC-Gebäude",()=>_=Guard(async()=>{
                if(await Pick("ifc") is {} path)await Load(path,importBuilding:true);
            })));
        var list=Stack(0);
        foreach(var (file,draft) in files.Recoverable())
        {
            var restore=StudioAction("Wiederherstellen",()=>_=Guard(()=>RestoreDraft(file,draft)),true);
            var discard=StudioAction("Verwerfen",()=>_=Guard(async()=>{
                if(await Ask("Sicherung löschen?",draft.Name(),"Verwerfen")==1){File.Delete(file);Home();}
            }));
            list.Children.Add(Box(Stack(6,T("Ungesicherter Entwurf · "+draft.Name(),15,Ink,true),
                Note($"{draft.SavedAt.LocalDateTime:g} · {draft.Original??"Neues Projekt"}"),
                Note("Wiederherstellung als Kopie"),Row(restore,discard))));
        }
        var recent=files.Read();
        if(recent.Length==0)list.Children.Add(PaddedNote("Hier erscheinen deine geöffneten und gespeicherten Projekte."));
        foreach(var entry in recent)
        {
            bool available=File.Exists(entry.Path);
            var app=Stack(4,T(entry.Name,15,available?Ink:Muted,true),T(available?entry.Path:"Datei verschoben oder nicht verfügbar",12,Muted));
            var go=ButtonFor("",()=>_=Guard(()=>Load(entry.Path)));
            go.Content=GridOf("34,*,140",IconFor(entry.Kind=="Gebäude"?HomeIcon:Icons[0],StudioAccent,19),app,
                Stack(4,T(entry.Opened.LocalDateTime.ToString("dd.MM.yyyy  HH:mm"),12,Muted),
                    T(entry.Kind=="Gebäude"?$"{entry.Parts} Räume":$"{entry.Parts} Bauteile",12,Muted)));
            go.HorizontalAlignment=HorizontalAlignment.Stretch;go.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            go.BorderThickness=new(0);go.Padding=new(10,11);
            ToolTip.SetTip(go,entry.Path);
            Avalonia.Automation.AutomationProperties.SetName(go,entry.Name);
            var remove=IconButton("M5 5L19 19M19 5L5 19","Nur aus der Liste entfernen",()=>{Remember(entry.Path,null);Home();});
            remove.BorderThickness=new(0);
            list.Children.Add(GridOf("*,Auto",go,remove));
            if(entry!=recent[^1])list.Children.Add(new Border{Height=1,Background=B(Line)});
        }
        var side=Stack(10,T("Projektvorlagen",17,Ink,true),
            StudioAction("Leeres Gebäude",()=>CreatePage()),
            StudioAction("Einfamilienhaus",()=>CreatePage(storeys:2)),
            StudioAction("Mehrfamilienhaus",()=>CreatePage(storeys:3)),
            StudioAction("Rohrnetz anlegen",()=>CreatePage(network:true)));
        var recentPanel=Stack(9,T("Zuletzt geöffnet",17,Ink,true),Box(list,pad:7));
        recentPanel.Margin=new(0,0,14,0);
        var main=Stack(19,T("Projekte",28,Ink,true),actions,GridOf("*,260",recentPanel,Box(side,pad:13)));
        main.Margin=new(24,18);
        Mount(StudioFrame(StudioBrand(),new ScrollViewer{Content=main},
            [StudioItem("Projekte",HomeIcon,Home,true)], [StudioItem("Hilfe und Beispiele",Icons[4],Examples,false)],Home));
        Tell("Projekte und Planunterlagen öffnen oder ein neues Projekt anlegen.");
    }

    static Control PaddedNote(string text)
    {
        var note=Note(text);note.Margin=new(12,18);return note;
    }

    void Examples()
    {
        var panel=Stack(14,T("Hilfe und Beispiele",25,Ink,true),
            Note("Die Beispiele enthalten synthetische Geometrie und Kennwerte."),
            StudioAction("Bungalow öffnen",()=>_=Guard(()=>{ShowBuilding(Example<LoopForge.Core.FloorBuilding>("bungalow.floor"));return Task.CompletedTask;})),
            StudioAction("Atelier 01 öffnen",()=>_=Guard(()=>ReplaceProject(Demo(),example:true))),
            StudioAction("Einfacher Heizkreis als Übung",()=>CreatePage(template:true)));
        panel.Margin=new(24);
        Mount(StudioFrame(StudioBrand(),panel,[StudioItem("Projekte",HomeIcon,Home,false)],
            [StudioItem("Hilfe und Beispiele",Icons[4],Examples,true)],Examples));
    }

    void StartFrame(Control content,Action refresh)
    {
        var scroll=new ScrollViewer{Content=content};
        Mount(StudioFrame(StudioBrand(),scroll,[StudioItem("Projekte",FolderIcon,Home,false)],
            [StudioItem("Hilfe und Beispiele",Icons[4],Examples,false)],refresh));
    }

    void CreatePage(bool template=false,bool network=false,bool import=false,string? draftName=null,int storeys=1)
    {
        ReleaseBuilding();
        current=null;saved=null;pending=false;commitInputs=null;canvas=null;frame.Content=null;drawing=null;
        history.Clear();filePath=null;originalHash=null;
        Title="LoopFORGE   ·   Neues Projekt";
        var name=new TextBox {Text=draftName,Watermark="z. B. Wohnhaus Lindenstraße",MaxLength=120,Height=44,FontSize=16,VerticalContentAlignment=VerticalAlignment.Center};
        var building=new RadioButton {Content="Gebäude planen",GroupName="start",IsChecked=!template&&!network};
        var blank=new RadioButton {Content="Leeres Rohrnetz",GroupName="start",IsChecked=network&&!template};
        var circuit=new RadioButton {Content="Einfacher Heizkreis",GroupName="start",IsChecked=template};
        var create=ButtonFor("Projekt erstellen",async()=>await Guard(async()=>{
            var title=name.Text!.Trim();
            if(building.IsChecked==true)
            {
                var draft=BuildingFloor.Empty(title);
                if(storeys>1)
                {
                    var layout=BuildingLayout.Default();
                    draft=draft with {Layout=layout with {Levels=[..layout.Levels,..
                        Enumerable.Range(1,storeys-1).Select(i=>new BuildingStorey($"OG-{i}",$"{i}. Obergeschoss",StoreyKind.Upper,2.5*i,2.5))]}};
                }
                ShowBuilding(draft);
                buildingWorkspace!.MarkUnsaved();
                if(import)Dispatcher.UIThread.Post(()=>buildingWorkspace?.BeginImport());
            }
            else await ReplaceProject(circuit.IsChecked==true?Drafts.Circuit(title):Drafts.Empty(title));
        }),true);
        create.Padding=new(18,12);create.IsEnabled=!string.IsNullOrWhiteSpace(name.Text);create.IsDefault=true;
        name.TextChanged+=(_,_)=>create.IsEnabled=!string.IsNullOrWhiteSpace(name.Text);
        var back=ButtonFor("Abbrechen",Home);back.IsCancel=true;
        var buttons=Row(back,create);buttons.HorizontalAlignment=HorizontalAlignment.Right;
        var editor=Stack(20,T(import?"Gebäude mit Grundriss beginnen":"Neues Projekt",25,Ink,true),
            Stack(7,T("Projektname",14,Ink,true),name),
            Stack(8,T("Ausgangspunkt",14,Ink,true),
                Box(Stack(4,building,Note(storeys>1?$"Mit {storeys} leeren Geschossen und editierbaren Höhen beginnen.":"Mit Standort, Räumen, Heizlast und Heizflächen beginnen.")),Paper,14),
                Box(Stack(4,blank,Note("Bauteile selbst platzieren und verbinden.")),Paper,14),
                Box(Stack(4,circuit,Note("Erzeuger, Pumpe, zwei Rohre, Ventil und Heizkörper.")),Paper,14)),
            Note("Startwerte sind synthetische Annahmen und lassen sich im Projekt anpassen. Auch offene Netze können gespeichert werden."),buttons);
        var card=Box(editor,pad:22);card.MaxWidth=610;card.Margin=new(22);
        StartFrame(card,()=>CreatePage(circuit.IsChecked==true,blank.IsChecked==true,import,name.Text,storeys));
        Dispatcher.UIThread.Post(()=>name.Focus());
        Tell("Neue Projekte werden erst beim Speichern als Datei angelegt.");
    }
}
