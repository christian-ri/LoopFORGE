using System.Text.Json;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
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
}
