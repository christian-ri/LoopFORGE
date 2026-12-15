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
    Control NetworkPage()
    {
        var h=run.Hydraulic;var s=h.Result;var n=Model.Network;
        var chosen=n.Links.FirstOrDefault(e=>e.Id==selected)??n.Links.OfType<Emitter>().FirstOrDefault()??n.Links[0];
        var title=GridOf("*,Auto",TitleFor("Betriebspunkt"),ButtonFor(Model.Balance?"Abgleich ausschalten":"Hydraulisch abgleichen",
            async()=>await Guard(()=>Apply(Model with { Balance=!Model.Balance,AcceptedDiameterM=null },0)),!Model.Balance));
        var m=Metrics(Metric("Wärmebedarf",$"{run.Coverage.Sum(x=>x.RequestedW):N0} W",$"{run.Coverage.Length} Verbraucher"),
            Metric("Volumenstrom",$"{s.Links.Where(f=>n.Links.OfType<Pump>().Any(p=>p.Id==f.Id)).Sum(f=>f.FlowM3S)*3.6e6:N1} l/h","Summe der Pumpen"),
            Metric("Max. Zielabweichung",s.Links.Any(x=>x.TargetM3S!=null)?s.MaxRelativeError.ToString("P3"):"–",
                h.Baseline is {} initial && Model.Balance ? $"Ausgangswert  {initial.MaxRelativeError:P2}":"Bestand"),
            Metric("Ventilvarianten",$"{h.Candidates}",$"{h.Rejected} verworfen  ·  {h.Unresolved} offen"));
        const string widths="1.1*,1.4*,1.45*,1.15*,1.1*";
        string[] labels=["Volumenstrom","Eintritt","Austritt","Wärme","Knotendruck"];
        string[] units=["l/h","°C ein","°C aus","W","kPa ein"];
        var picker=new ComboBox {ItemsSource=labels,SelectedIndex=metric,Width=164,FontSize=13};
        picker.SelectionChanged+=(_,_)=>{if(picker.SelectedIndex>=0 && metric!=picker.SelectedIndex){metric=picker.SelectedIndex;Section(0);}};
        var states=run.Heat.Links.ToDictionary(t=>t.Id);
        var pressures=s.Nodes.ToDictionary(t=>t.Id);
        double? Value(Link edge,Flow flow)
        {
            var temp=states.GetValueOrDefault(edge.Id);
            return metric switch {1=>temp?.InletK-273.15,2=>temp?.OutletK-273.15,3=>temp?.HeatAddedW,
                4=>pressures[flow.FlowM3S>=0?edge.From:edge.To].PressurePa/1000,_=>flow.FlowM3S*3.6e6};
        }
        var cols=GridOf(widths,T("ID",12,Muted),T("Bauteil",12,Muted),T("Pfad",12,Muted),T(units[metric],12,Muted),T("Δp · kPa",12,Muted));
        cols.Margin=new(12,4,0,5);
        var rows=Stack(1,cols);
        var flows=s.Links.ToDictionary(f=>f.Id);
        double max=n.Links.Max(e=>Math.Abs(Value(e,flows[e.Id])??0));
        foreach(var e in n.Links)
        {
            var f=flows[e.Id];bool active=e.Id==chosen.Id;
            double? value=Value(e,f);
            var flow=Stack(3,T(value?.ToString("N1")??"–",13,Ink,true),new Border {Height=3,CornerRadius=new(2),
                Background=B(active?"#D46B23":"#3E93A7"),Width=42*Math.Abs(value??0)/Math.Max(max,1e-14),HorizontalAlignment=HorizontalAlignment.Left});
            var row=ButtonFor("",()=>{selected=e.Id;Section(0);});
            row.Content=GridOf(widths,T(e.Id,13,active?"#B84B0B":Blue,true),T(Kind(e),13),T(e.From+" → "+e.To,12,Muted),
                flow,T($"{f.DropPa/1000:N2}",13));
            row.Background=B(active?"#FFF0E3":"#FFFFFF");row.HorizontalAlignment=HorizontalAlignment.Stretch;
            row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Padding=new(12,7,0,7);row.BorderThickness=new(0);
            rows.Children.Add(row);
        }
        var left=Box(Stack(12,GridOf("*,Auto",T("Bauteile   /   "+n.Links.Length,16,Ink,true),picker),new ScrollViewer {Content=rows,MaxHeight=392}),pad:14);
        left.Margin=new(0,0,16,0);
        return Stack(16,title,m,GridOf("*,276",left,Editor(chosen,flows[chosen.Id])));
    }

    Control Editor(Link link,Flow f)
    {
        var heat=run.Heat.Links.FirstOrDefault(t=>t.Id==link.Id);
        var effective=run.Input.Links.Single(l=>l.Id==link.Id);
        var box=Stack(13,T($"{Kind(link)}   /   {link.Id}",17,Ink,true),
            T(link.From+"   →   "+link.To,13,Blue,true),
            Note(heat==null?"Temperatur offen":$"Eintritt     {heat.InletK-273.15:N1} °C\nAustritt   {heat.OutletK-273.15:N1} °C\nWärme    {heat.HeatAddedW:N1} W"));
        if(effective is Pipe effectivePipe && link is Pipe raw && raw.DiameterM!=effectivePipe.DiameterM)
            box.Children.Add(T($"Aktive Variante   {effectivePipe.DiameterM*1000:G4} mm",14,Blue,true));
        if(f.Setting!=null)box.Children.Add(T("Berechnet   "+f.Setting,14,Blue,true));
        if(run.Coverage.FirstOrDefault(c=>c.Emitter==link.Id) is {} c)
            box.Children.Add(Note(c.Product==null?"Produktleistung ungeprüft":$"{c.Room}   /   {c.Product}\nVerfügbar   {c.AvailableW:N1} W\nFehlleistung   {c.UnmetW:N1} W"));
        var fields=Stack(9);
        Func<double> Number(string label,double v)
        {
            var input=new TextBox {Text=v.ToString("G12"),FontSize=14};
            fields.Children.Add(Stack(4,T(label,12,Muted),input));
            return ()=>double.Parse(input.Text!.Replace('.',','),System.Globalization.NumberStyles.Float);
        }
        Func<Link>? update=null;
        switch(link)
        {
            case Pipe pipe:
                var length=Number("Länge in m",pipe.LengthM);var bore=Number("Ausgangsdurchmesser in mm",pipe.DiameterM*1000);
                if(pipe.Geometry is {} geo)fields.Children.Add(Note($"{geo.Drawing} · {geo.Layer} · {geo.SourceId}"));
                update=()=>pipe with {LengthM=length(),DiameterM=bore()/1000,
                    Geometry=Math.Abs(length()-pipe.LengthM)<1e-8?pipe.Geometry:null};break;
            case Emitter e when e.Design!=null:
                if(Model.Scenario?.Loads?.Any(l=>l.Emitter==e.Id)==true){fields.Children.Add(Note("Last aus Szenario"));break;}
                var load=Number("Heizlast in W",e.Design.LoadW);var delta=Number("Spreizung in K",e.Design.DeltaK);
                update=()=>e with {Design=new(load(),delta())};break;
            case Pump p:
                var speed=Number("Drehzahl in %",p.Speed*100);
                update=()=>p with {Speed=speed()/100};break;
            case Source src when src.SupplyK!=null:
                var temp=Number("Vorlauf in °C",src.SupplyK.Value-273.15);
                update=()=>src with {SupplyK=temp()+273.15};break;
            case Valve v:
                var select=new ComboBox {ItemsSource=v.Settings.Select(x=>x.Name).ToArray(),SelectedItem=v.Selected};
                fields.Children.Add(Stack(5,T("Ausgangsstellung",12,Muted),select));
                update=()=>v with {Selected=(string)select.SelectedItem!};break;
        }
        box.Children.Add(fields);
        if(update!=null)box.Children.Add(ButtonFor("Neu berechnen",async()=>await Guard(()=>
        {
            var n=Model.Network;
            return Apply(Model with {Network=n with {Links=n.Links.Select(e=>link==e?update():e).ToArray()},AcceptedDiameterM=null},0);
        }),true));
        if(Model.AcceptedDiameterM!=null)box.Children.Add(Note("Änderung setzt die Variantenwahl zurück."));
        if(link.Bim!=null)box.Children.Add(Note(link.Bim.Element));
        if(link.Bim is {Version:{} revision,LinkInstance:null} host)
            box.Children.Add(ButtonFor("Revit-Auswahl speichern",async()=>await Guard(async()=>
            {
                var file=await StorageProvider.SaveFilePickerAsync(new(){SuggestedFileName="selection.json",DefaultExtension="json"});
                if(file?.TryGetLocalPath() is string path)Engine.WriteNew(path,System.Text.Json.JsonSerializer.Serialize(
                    new Highlight(host.Document,host.Element,revision),Engine.Json));
            })));
        return Box(box);
    }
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
                Note(string.Join("   /   ",p.Links)),T($"Druckverlust   {p.PassivePa:N0} Pa     ·     Ventilautorität   {p.Authority:P1}"))));
        return body;
    }
    Control PanelPage()
    {
        var body=Stack(14,GridOf("*,Auto",TitleFor("Fußbodenheizung"),Import<FloorInput>("Fläche laden",p=>Apply(Model with {Panel=p},2))));
        body.Children.Add(Row(Import<Manifold>("Verteilernetz laden",m=>Apply(new(Headers.Compile(m),true),0)),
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
                ButtonFor("Heizfläche als Beispiel anzeigen",()=>{if(run.Panel!=null && run.Floor?.Preview is {} c){drawing=Drawing.Panel(run.Panel,c);Section(3);}else Section(2);}))));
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
            selected=id;
            await Apply(project,0);
            Tell("Rohrlänge aktualisiert. Anschlüsse, Höhen und Formstücke prüfen.");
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
            Row(Import<Measurements>("Messwerte laden",m=>Apply(Model,4,m)),Import<WorkPlan>("Arbeitsplan laden",p=>Apply(Model with {Plan=p},4)),
                Import<SiteScope>("Gewerke zuordnen",s=>Apply(Model with {Plan=AssemblyPlanning.Derive(Model.Network,s)},4)),ButtonFor("Beispiel laden",async()=>await Guard(()=>Apply(Demo(),0)))));
        foreach(var reason in run.Blockers)body.Children.Add(Box(Note(reason,"#80431A"),"#FFF4E7",12));
        foreach(var x in run.Inspection?.Comparisons??[])body.Children.Add(Note($"{x.Measured.Component}   ·   {x.Measured.FlowM3S*3.6e6:N1} l/h   ·   {x.RelativeError:P2} Abweichung"));
        foreach(var x in run.Work?.Items??[])body.Children.Add(Box(Stack(6,T($"{x.Stage}   /   {x.Definition.Title}",15,Ink,true),
            Note(string.Join(", ",x.Definition.Components)+"   ·   "+x.Inspection))));
        return body;
    }
}
