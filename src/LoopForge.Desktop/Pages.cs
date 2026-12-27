using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;
using LoopForge.Exchange;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    static TextBlock TitleFor(string name)=>T(name,21,Ink,true);
    static Border Metric(string label,string value,string detail)=>Box(Stack(7,T(label,13,Muted),T(value,24,Ink,true),T(detail,12,Blue)),pad:15);
    static Grid Metrics(params Control[] metrics)
    {
        foreach(var c in metrics.SkipLast(1))c.Margin=new(0,0,12,0);
        return GridOf(string.Join(",",metrics.Select(_=>"*")),metrics);
    }
    static string Kind(Link e)=>e switch{Emitter=>"Heizkörper",Source=>"Erzeuger",Pipe=>"Rohr",Pump=>"Pumpe",_=>"Ventil"};
    Button Import<T>(string name,Func<T,Task> apply) where T:class=>ButtonFor(name,async()=>await Guard(async()=>
    {
        if(await Pick("json") is string file)await apply(Engine.Parse<T>(await Task.Run(()=>Engine.Read(file))));
    }));
    Control DesignPage()
    {
        var body=Stack(16,TitleFor("Rohrdimensionierung"),
            Row(Import<DesignInput>("Katalog laden",d=>Apply(Model with {Catalog=d,Balance=true,AcceptedDiameterM=null},1)),
                Import<Scenario>("Szenario laden",d=>Apply(Model with {Scenario=d,AcceptedDiameterM=null},1)),
                ButtonFor("Ausgangsmaß",async()=>await Guard(()=>Apply(Model with {AcceptedDiameterM=null},1)))));
        if(run.Design==null){body.Children.Add(Note("Für den Vergleich werden ein Katalog und der hydraulische Abgleich benötigt."));return body;}
        body.Children.Add(Note("Gemeinsamer Innendurchmesser für "+string.Join(", ",Model.Catalog!.SizePipes)+". Die Auswahl löst das gesamte Netz neu."));
        foreach(var a in run.Design.Candidates)
        {
            var choose=ButtonFor(a.DiameterM==Model.AcceptedDiameterM?"Ausgewählt":"Übernehmen",
                async()=>await Guard(()=>Apply(Model with {AcceptedDiameterM=a.DiameterM},1)),true);
            choose.IsEnabled=a.Rejections.Length==0 && Model.AcceptedDiameterM!=a.DiameterM;
            body.Children.Add(Box(GridOf("*,*,*,1.5*,Auto",T($"{a.DiameterM*1000:G4} mm",18,Ink,true),
                T($"{a.PipeCost:N2} {Model.Catalog.Currency}"),T($"{a.PeakGradientPaM:F1} Pa/m"),
                Note(choose.IsEnabled?$"{a.MaxFlowError:P3} Abweichung":string.Join(", ",a.Rejections)),choose)));
        }
        foreach(var p in run.Review.Paths)
            body.Children.Add(Box(Stack(6,T($"{p.Pump}   →   {p.Emitter}     {(p.Critical?"·   Kritischer Pfad":"")}",15,Blue,true),
                Note(string.Join("   /   ",p.Links)),T($"Druckverlust   {p.PassivePa:N0} Pa     ·     Ventilanteil   {p.OperatingValveShare:P1}"))));
        return body;
    }
    Control PanelPage()
    {
        var body=Stack(14,GridOf("*,Auto",TitleFor("Fußbodenheizung"),Import<FloorInput>("Fläche laden",p=>Apply(Model with {Panel=p},2))));
        body.Children.Add(Row(Import<Manifold>("Verteilernetz laden",m=>ReplaceProject(new(Headers.Compile(m),true))),
            Import<SlabInput>("Bodenaufbau prüfen",async s=>
            {
                var result=await Task.Run(()=>Slab.Evaluate(s));
                Tell($"{s.Panel.Room}   ·   {result.Status}   ·   Raum {result.Fine.UpW:N1} W   ·   unten {result.Fine.DownW:N1} W   ·   Spitze {result.Fine.PeakK-273.15:F2} °C   ·   Netzänderung {result.DeltaW:F2} W");
            })));
        if(run.Panel is not {} p || run.Floor?.Preview is not {} circuit)
        {
            body.Children.Add(Note(run.Floor==null?"Eine Flächendefinition als JSON laden.":string.Join(" ",run.Floor.Rejections)));return body;
        }
        body.Children.Add(Metrics(Metric("Raum",p.Room,$"{p.WidthM} × {p.HeightM} m"),Metric("Rohrlänge",$"{circuit.LengthM:F2} m",$"{circuit.SpacingM*1000:F0} mm Abstand"),
            Metric("Druckverlust",$"{circuit.DropPa/1000:F2} kPa",$"{circuit.FlowM3S*3.6e6:F1} l/h")));
        body.Children.Add(Preview(Drawing.Panel(p,circuit)));body.Children.Add(Note("Einzelner Kreis ohne Anbindeleitungen. Montageprüfung offen."));
        return body;
    }
    Control CadPage()
    {
        var units=new ComboBox {ItemsSource=new[]{"Dateieinheit","Einheitenlos · mm","Einheitenlos · m"},SelectedIndex=0,Width=170};
        var body=Stack(14,GridOf("*,Auto",TitleFor("Referenzzeichnung"),Row(units,ButtonFor("IFC oder DXF öffnen",async()=>await Guard(async()=>
        {
            if(await Pick("ifc","dxf") is string file)await Load(file,units.SelectedIndex switch{1=>.001,2=>1,_=>(double?)null});
        }),true))),Note("Modellkoordinaten in Metern. Die Zeichnung bleibt vom Rechennetz getrennt und wird separat gespeichert."));
        if(drawing is not {} d)
        {
            body.Children.Add(Box(Stack(12,T("Zeichnung laden",18,Ink,true),Note("IFC-Objekte, Achsen und Anschlüsse oder DXF-Linien, Polylinien und Kreisbögen prüfen."),
                ButtonFor("Heizfläche als Beispiel anzeigen",()=>{if(current?.Result?.Panel!=null && run.Floor?.Preview is {} c){drawing=Drawing.Panel(run.Panel!,c);Section(3);}else Section(2);}))));
            return body;
        }
        var view = new PlanView(d) {Height=305};
        body.Children.Add(Preview(d,view));
        var lines = new ComboBox { ItemsSource=d.Lines.Select((l,i)=>$"{i+1}    {l.Layer}    {l.Id}     {l.LengthM:N2} m").ToArray(),
            PlaceholderText="Linienzug wählen", HorizontalAlignment=HorizontalAlignment.Stretch, MaxDropDownHeight=180 };
        var pipes = new ComboBox { ItemsSource=Model.Network.Links.OfType<Pipe>().Select(p=>p.Id).ToArray(),
            PlaceholderText="Zielrohr",Width=125,Margin=new(12,0) };
        var adopt = ButtonFor("Länge übernehmen",async()=>await Guard(async()=>
        {
            var id=(string)pipes.SelectedItem!;
            var project=Engine.AdoptLength(Model,d,lines.SelectedIndex+1,id);
            await Change(project,id);
            if(current?.Error==null)Tell("Rohrlänge aktualisiert. Anschlüsse, Höhen und Formstücke prüfen.");
        }),true);
        adopt.IsEnabled=false;
        void Enable()=>adopt.IsEnabled=lines.SelectedIndex>=0 && pipes.SelectedItem!=null;
        lines.SelectionChanged+=(_,_)=>{view.Highlight(lines.SelectedIndex);Enable();};
        pipes.SelectionChanged+=(_,_)=>Enable();
        body.Children.Add(GridOf("*,Auto,Auto",lines,pipes,adopt));
        body.Children.Add(Note("Nur offene Mittellinien. Die Übernahme ändert die Länge, setzt die Variantenwahl zurück und berechnet das Netz neu."));
        body.Children.Add(Row(Import<RouteSpec>("Trasse aus Vorgaben",async spec=>
        {
            var proposal=await Task.Run(()=>Routing.Find(d,spec));
            drawing=proposal.Drawing;Section(3);
            Tell($"Vorschlag   ·   {proposal.Route.LengthM:F2} m   ·   {proposal.Bends} Richtungswechsel   ·   {proposal.MinDistanceM:F3} m Mindestabstand");
        }),T("Kurvennummern in Dateireihenfolge",12,Muted)));
        if(d.Ports!=null)body.Children.Add(Row(ButtonFor("Anschlüsse exportieren",async()=>await Guard(()=>Save("json",d))),
            ButtonFor("Zuordnung laden",async()=>await Guard(()=>Compile(d.Ports)))));
        body.Children.Add(Note(string.Join("   ·   ",d.Assets.GroupBy(x=>x.Type).Select(g=>$"{g.Count()} {g.Key}"))));
        foreach(var w in d.Warnings)body.Children.Add(Note(w,"#964316"));
        return body;
    }
    Control Preview(Drawing d,PlanView? view=null)
    {
        var plot=view??new PlanView(d){Height=340};
        var header=GridOf("*,Auto",Stack(4,T(d.Name,17,Ink,true),T($"{d.Lines.Length} Linienzüge   ·   {d.Assets.Length} Objekte   ·   {d.Ports?.Ports.Length??0} Anschlüsse",12,Muted)),
            Row(ButtonFor("Einpassen",plot.Fit),ButtonFor("IFC speichern",async()=>await Guard(()=>Save("ifc",d))),
                ButtonFor("DXF speichern",async()=>await Guard(()=>Save("dxf",d)))));
        return Box(Stack(12,header,plot,Note("Draufsicht XY   ·   Mausrad zum Zoomen, ziehen zum Verschieben   ·   Export als Referenzgeometrie")));
    }
    Control ReportPage()
    {
        var body=Stack(14,TitleFor("Prüfprotokoll"),Note("Revision   "+run.DesignSha256),
            ButtonFor("Eingabebelege prüfen",()=>_=Guard(ReviewNetworkInputs)),
            Row(Import<Measurements>("Messwerte laden",m=>Apply(Model,4,m)),Import<WorkPlan>("Arbeitsplan laden",p=>Apply(Model with {Plan=p},4)),
                Import<SiteScope>("Gewerke zuordnen",s=>Apply(Model with {Plan=AssemblyPlanning.Derive(Model.Network,s)},4))));
        foreach(var reason in run.Blockers)body.Children.Add(Box(Note(reason,"#80431A"),"#FFF4E7",12));
        foreach(var x in run.Inspection?.Comparisons??[])body.Children.Add(Note($"{x.Measured.Component}   ·   {x.Measured.FlowM3S*3.6e6:N1} l/h   ·   {x.RelativeError:P2} Abweichung"));
        foreach(var x in run.Work?.Items??[])body.Children.Add(Box(Stack(6,T($"{x.Stage}   /   {x.Definition.Title}",15,Ink,true),
            Note(string.Join(", ",x.Definition.Components)+"   ·   "+x.Inspection))));
        return body;
    }
}
