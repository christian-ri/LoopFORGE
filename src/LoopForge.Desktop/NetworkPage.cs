using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    const string DrawHint="Start und Ende anklicken oder ziehen · An Kreisen einrasten · Rechtsklick bricht ab · Esc zur Auswahl";
    const int BranchView=7;
    const string Supply="#BC4519",Return="#1765A1",Shared="#7D52A3";
    static readonly string[] MetricsList=["Volumenstrom","Eintritt","Austritt","Wärme","Knotendruck","Druckverlust","Geschwindigkeit","Vor- / Rücklauf"];
    static readonly string[] Units=["l/h","°C","°C","W","kPa","kPa","m/s","l/h"];
    static readonly string[] Palette=["#225898","#00718C","#007B70","#A4640A","#BD451B"];
    static readonly string[] Tools=["Rohr","Erzeuger","Pumpe","Ventil","Heizkörper"];
    static readonly string[] Symbols=[
        "M1 7H23V17H1ZM5 7V17M19 7V17",
        "M2 3H22V21H2ZM5 14L9 8L15 16L19 10",
        "M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12M7 4L20 12L7 20",
        "M2 4L22 20V4L2 20Z",
        "M1 4H23V20H1ZM6 7V17M10 7V17M14 7V17M18 7V17"];
    static string SettingFor(Link e)=>e switch
    {
        Pipe p=>$"{p.LengthM:G4} m", Pump p=>$"{p.Speed:P0}", Source s when s.SupplyK is {} k=>$"{k-273.15:G4} °C",
        Valve v=>v.Selected, Emitter {Design:{} d}=>$"{d.LoadW:N0} W", _=>"–"
    };

    Dictionary<string,Readout> Readouts()
    {
        var result=current?.Result;
        var values=new Dictionary<string,Readout>();
        foreach(var link in Model.Network.Links)
        {
            var f=result?.Hydraulic.Result.Links.Single(l=>l.Id==link.Id);
            var temp=result?.Heat.Links.FirstOrDefault(l=>l.Id==link.Id);
            double? v=f==null?null:metric switch {
                1=>temp?.InletK-273.15,2=>temp?.OutletK-273.15,3=>temp?.HeatAddedW,
                4=>result!.Hydraulic.Result.Nodes.Single(s=>s.Id==(f.FlowM3S>=0?link.From:link.To)).PressurePa/1000,
                5=>f.DropPa/1000,6=>f.VelocityMS,_=>f.FlowM3S*3.6e6};
            values[link.Id]=new(v,f==null?SettingFor(link):v==null?"–":v.Value.ToString(metric is 5 or 6?"N2":"N1")+" "+Units[metric],Muted,f?.FlowM3S);
        }
        if(metric==BranchView && result!=null)
        {
            foreach(var (id,side) in Schematic.Branches(result.Input,result.Hydraulic.Result))
                values[id]=values[id] with {Color=side switch {
                    Branch.Supply=>Supply,Branch.Return=>Return,Branch.Mixed=>Shared,Branch.Boundary=>Ink,_=>Muted }};
            return values;
        }
        var range=values.Values.Where(x=>x.Value!=null).Select(x=>x.Value!.Value).ToArray();
        if(range.Length==0)return values;
        double min=range.Min(),max=range.Max();
        foreach(var (id,item) in values)
            if(item.Value is {} v)values[id]=item with { Color=Palette[max==min?1:(int)Math.Round((v-min)/(max-min)*4)] };
        return values;
    }

    Control NetworkPage()
    {
        var n=Model.Network;
        var result=current?.Result;
        var open=Drafts.OpenEnds(n);
        var data=Readouts();
        var summary=Stack(4,T("Rohrnetz",21,Ink,true),T($"{n.Links.Length} Bauteile   ·   {n.Nodes.Length} Knoten",12,Muted));
        var calculate=ButtonFor("Berechnen",async()=>{if(Ready())await Guard(()=>Recalculate(Model.Balance));},true);
        calculate.IsEnabled=n.Links.Length>0;
        var balance=ButtonFor(Model.Balance?"Abgleich aus":"Abgleichen",async()=>{
            if(Ready())await Guard(()=>Recalculate(!Model.Balance));
        });
        balance.IsEnabled=n.Links.Length>0 && (Model.Balance || n.Links.OfType<Valve>().Any());
        ToolTip.SetTip(calculate,"Betriebspunkt mit den aktuellen Einstellungen berechnen");
        ToolTip.SetTip(balance,"Ventilstellungen optimieren oder zu den Ausgangsstellungen zurückkehren");
        Control kpis;
        if(result!=null)
        {
            var h=result.Hydraulic;
            var flow=h.Result.Links.Where(f=>n.Links.OfType<Pump>().Any(p=>p.Id==f.Id)).Sum(f=>f.FlowM3S)*3.6e6;
            Control Stat(string label,string value)=>Stack(3,T(label,12,Muted),T(value,17,Ink,true));
            var err=Stat("Max. Zielabweichung",h.Result.Links.Any(x=>x.TargetM3S!=null)?h.Result.MaxRelativeError.ToString("P3"):"–");
            ToolTip.SetTip(err,$"{h.Candidates} Ventilvarianten · {h.Rejected} verworfen · {h.Unresolved} offen"+
                (h.Baseline is {} b && Model.Balance?$" · Ausgangswert {b.MaxRelativeError:P2}":""));
            kpis=GridOf("*,*,1.2*,*",Stat("Wärmebedarf",$"{result.Coverage.Sum(x=>x.RequestedW):N0} W"),
                Stat("Volumenstrom",$"{flow:N1} l/h"),err,Stat("Abgleich",Model.Balance?$"{h.Candidates} Varianten":"Aus"));
        }
        else kpis=Stack(4,T(n.Links.Length==0?"Leerer Entwurf":open.Length>0?$"{open.Length} offene Anschlüsse":"Berechnung prüfen",15,"#925024",true),
            T(current?.Error??(open.Length==0?"Bauteil wählen und auf der Zeichenfläche beginnen.":string.Join("    ·    ",open)),13,Muted));
        var overview=GridOf("182,*,Auto",summary,kpis,Row(balance,calculate));
        overview.Margin=new(4,2,2,14);
        var modes=Row();modes.Spacing=3;
        foreach(var (text,index) in new[]{"Schema","Tabelle","Beides"}.Select((t,i)=>(t,i)))
        {
            var b=ButtonFor(text,()=>{
                if(!Ready())return;
                mode=index;tool=null;camera.Fit();Section(0);
            });
            b.Padding=new(11,7);b.BorderThickness=new(0);
            if(mode==index){b.Background=B("#DFF1F3");b.Foreground=B("#055E70");}
            modes.Children.Add(b);
        }
        var picker=new ComboBox {ItemsSource=MetricsList,SelectedIndex=metric,Width=164,FontSize=13,IsEnabled=result!=null};
        picker.SelectionChanged+=(_,_)=>{
            if(picker.SelectedIndex<0||metric==picker.SelectedIndex)return;
            if(!Ready()){picker.SelectedIndex=metric;return;}
            metric=picker.SelectedIndex;Section(0);
        };
        var settings=IconButton("M2 7H8M13 7H22M2 17H12M17 17H22M8 4H13V10H8ZM12 14H17V20H12Z","Netzeinstellungen",()=>Select(null));
        var toolbar=GridOf("*,Auto",modes,Row(picker,settings));
        toolbar.Margin=new(12,10);
        Control center;
        if(mode==1)center=Schedule(data);
        else
        {
            var diagram=Diagram(data);
            if(mode==0)center=diagram;
            else
            {
                var resize=new GridSplitter{Background=B(Line),ResizeDirection=GridResizeDirection.Rows,Height=5,HorizontalAlignment=HorizontalAlignment.Stretch};
                var combo=Vertical("2*,5,*",diagram,resize,Schedule(data));
                combo.RowDefinitions[0].MinHeight=206;combo.RowDefinitions[2].MinHeight=110;
                center=combo;
            }
        }
        var main=Box(Vertical("Auto,1,*",toolbar,new Border{Background=B(Line)},center),pad:0);
        main.Margin=new(0,0,14,0);
        var inspector=Inspector();inspector.Margin=new(16,16,16,20);
        var detail=Box(new ScrollViewer {Content=inspector},pad:0);
        return Vertical("Auto,*",overview,GridOf("*,284",main,detail));
    }

    async Task Recalculate(bool balanced)
    {
        var ends=Drafts.OpenEnds(Model.Network);
        if(ends.Length>0)
        {
            Tell("Diese Anschlüsse brauchen noch einen Rückweg: "+string.Join(", ",ends),true);
            canvas?.Reveal(ends[0]);return;
        }
        var input=balanced==Model.Balance?Model:Model with { Balance=balanced,AcceptedDiameterM=null };
        if(input==Model)
        {
            current=current! with {Result=await Task.Run(()=>Engine.Calculate(input)),Error=null};Section(0);
        }
        else await Apply(input,0);
        Tell("Betriebspunkt berechnet. Prüfhinweise unter „Nachweise“ beachten.");
    }

    void Select(string? id,bool reveal=false)
    {
        if(!Ready())return;
        selected=id;tool=null;
        Section(0);
        if(id!=null && reveal && canvas is {} plot)Dispatcher.UIThread.Post(()=>plot.Reveal(id),DispatcherPriority.Background);
    }

    Control Diagram(Dictionary<string,Readout> data)
    {
        var plot=canvas=new NetworkCanvas(Model,camera,selected,tool,data);
        plot.Hint+=s=>Tell(s);
        plot.Join+=async(end,target)=>{
            if(!Ready())return;
            await Guard(async()=>{
                var before=Model;
                await Change(Drafts.Join(before,end,target),target);
                if(!ReferenceEquals(before,Model) && current?.Error==null)
                    Tell($"{end} an {target} angeschlossen · Höhe des Zielknotens übernommen.");
            });
        };
        plot.Select+=id=>Select(id);
        plot.MoveObject+=Reposition;
        plot.Connect+=async(a,b)=>{
            if(tool is not {} kind||!Ready())return;
            await Guard(async()=>{
                var updated=Drafts.Connect(Model,kind,a,b);
                tool=null;
                await Change(updated,updated.Network.Links[^1].Id);
            });
        };
        var tools=Row();
        tools.Spacing=3;
        void Tool(string label,string path,PartKind? kind)
        {
            bool active=kind==tool;
            var button=ButtonFor("",()=>{
                if(!Ready())return;
                tool=active?null:kind;Section(0);
            });
            button.Padding=new(6,7);button.BorderThickness=new(0);
            var icon=IconFor(path,active?"#035D69":Muted,15);
            if(kind==PartKind.Pipe)icon.Height=8;
            var content=Row(icon,T(label,12,active?"#035D69":Ink,true));
            content.Spacing=5;button.Content=content;button.Background=B(active?"#DFF1F3":"#FFFFFF");
            ToolTip.SetTip(button,kind==null?"Auswählen, ziehen, verschieben · Esc":label+" zwischen zwei Anschlüssen platzieren");
            tools.Children.Add(button);
        }
        Tool("Auswahl","M3 2L5 20L10 15L15 22L19 19L14 12L21 10Z",null);
        for(int i=0;i<Tools.Length;i++)Tool(Tools[i],Symbols[i],(PartKind)i);
        tools.Margin=new(9,7);
        var zoom=T(camera.Scale.ToString("P0"),12,Muted);zoom.Width=46;zoom.TextAlignment=TextAlignment.Center;
        plot.ZoomChanged+=s=>zoom.Text=s.ToString("P0");
        var fit=IconButton("M2 9V2H9M15 2H22V9M22 15V22H15M9 22H2V15","Einpassen",plot.Fit);
        var auto=IconButton(Icons[0],"Netz automatisch anordnen",()=>{
            if(!Ready())return;
            camera.Fit();Reposition(Schematic.Arrange(Model.Network),selected);
        });
        var minus=ButtonFor("−",()=>plot.Zoom(1/1.25));var plus=ButtonFor("+",()=>plot.Zoom(1.25));
        foreach(var b in new[]{fit,auto,minus,plus}){b.Padding=new(7,4);b.Height=29;b.Width=32;b.HorizontalContentAlignment=HorizontalAlignment.Center;}
        var ctrl=Row(minus,zoom,plus,fit,auto);ctrl.Spacing=4;
        var range=data.Values.Where(d=>d.Value!=null).OrderBy(d=>d.Value).ToArray();
        Control legend;
        if(tool!=null)legend=T(Tools[(int)tool.Value]+"   ·   Start und Ende setzen",12,Blue,true);
        else if(range.Length==0)legend=T(current?.Result==null?"Orange Kreise markieren offene Anschlüsse":"Keine Werte für diese Größe",12,Muted);
        else if(metric==BranchView)
        {
            legend=Row(T("━  Vorlauf",12,Supply,true),T("━  Rücklauf",12,Return,true),T("━  Gemischt",12,Shared,true));
            ToolTip.SetTip(legend,"Berechnete Flussrichtung ab und bis Erzeuger · Gemeinsame Abschnitte violett · Ruhende oder unklare Abschnitte grau");
        }
        else if(range[0].Value==range[^1].Value)legend=T(range[0].Label,12,Blue,true);
        else
        {
            var ramp=Row();ramp.Spacing=2;
            foreach(string color in Palette)ramp.Children.Add(new Border {Background=B(color),Width=15,Height=6,CornerRadius=new(1)});
            legend=Row(T(range[0].Label,12,Muted),ramp,T(range[^1].Label,12,Muted));
        }
        var bar=GridOf("*,Auto",legend,ctrl);bar.Margin=new(14,7);
        return Vertical("Auto,*,Auto",tools,plot,bar);
    }

    Control Schedule(Dictionary<string,Readout> data)
    {
        const string widths="1.1*,1.4*,1.5*,1.35*,1.1*";
        var cols=GridOf(widths,T("ID",12,Muted),T("Bauteil",12,Muted),T("Von → Nach",12,Muted),
            T(current?.Result==null?"Vorgabe":Units[metric],12,Muted),T("Δp · kPa",12,Muted));
        cols.Margin=new(14,9,14,8);
        var rows=Stack(1);var scroll=new ScrollViewer{Content=rows};
        var n=Model.Network;
        if(n.Links.Length==0)rows.Children.Add(Box(Note("Im Schema ein Bauteil platzieren, um es hier zu bearbeiten."),outlined:false));
        foreach(var e in n.Links)
        {
            var f=current?.Result?.Hydraulic.Result.Links.Single(t=>t.Id==e.Id);bool active=e.Id==selected;
            var row=ButtonFor("",()=>Select(e.Id,true));
            row.Content=GridOf(widths,T(e.Id,13,active?"#B84B0B":Blue,true),T(Kind(e),13),T(e.From+" → "+e.To,12,Muted),
                T(current?.Result==null?data[e.Id].Label:data[e.Id].Value?.ToString(metric is 5 or 6?"N2":"N1")??"–",13,data[e.Id].Color,true),
                T(f==null?"–":(f.DropPa/1000).ToString("N2"),13));
            row.Background=B(active?"#FFF0E3":"#FFFFFF");row.HorizontalAlignment=HorizontalAlignment.Stretch;
            row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Padding=new(14,8);row.BorderThickness=new(0);
            rows.Children.Add(row);
            if(active)Dispatcher.UIThread.Post(()=>row.BringIntoView(),DispatcherPriority.Background);
        }
        return Vertical("Auto,*",cols,scroll);
    }
}
