using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LoopForge.Application;
using LoopForge.Core;
using Point = Avalonia.Point;

namespace LoopForge.Desktop;

internal enum NetworkView { Schematic, Plan, Critical, Pressure, Heat, Comparison }

internal sealed class BuildingNetworkCanvas : Control
{
    const string Ink="#16354B",Muted="#526D81",Sea="#00796E",Warm="#B64D22",Line="#DBE6EA",Tint="#E7F5F2";
    readonly BuildingGraph graph;
    readonly BuildingDiagram diagram;
    readonly GraphState state;
    readonly DistributionPath path;
    readonly NetworkView mode;
    readonly string selected;
    readonly Dictionary<string,Flow> flows;
    readonly Dictionary<string,Temperature> heat;
    readonly List<(Rect Bounds,string Id)> hits=[];
    readonly List<(Point Start,Point End,string Id)> strokes=[];
    public Action<string>? Pick;

    public BuildingNetworkCanvas(BuildingGraph graph,GraphState state,DistributionPath path,NetworkView mode,string selected)
    {
        this.graph=graph;this.state=state;this.path=path;this.mode=mode;this.selected=selected;
        diagram=new(graph);
        flows=state.Solution.Links.ToDictionary(x=>x.Id);
        heat=state.Heat.Links.ToDictionary(x=>x.Id);
        MinWidth=mode is NetworkView.Schematic or NetworkView.Heat?694:540;
        Height=mode switch {
            NetworkView.Schematic or NetworkView.Heat=>diagram.Height,
            NetworkView.Pressure=>355,
            _=>64+graph.Budget.Paths.Length*58
        };
        ClipToBounds=true;
        var hand=new Cursor(StandardCursorType.Hand);
        PointerMoved+=(_,e)=>Cursor=Hit(e.GetPosition(this))==null?Cursor.Default:hand;
        PointerPressed+=(_,e)=>{if(Hit(e.GetPosition(this)) is {} id)Pick?.Invoke(id);};
    }

    internal double FocusY=>mode switch {
        NetworkView.Schematic or NetworkView.Heat=>diagram.Items.Single(x=>x.Id==selected).Y,
        NetworkView.Critical or NetworkView.Comparison=>73+58*graph.Budget.Paths
            .OrderByDescending(x=>x.RequiredPa).TakeWhile(x=>x!=path).Count(),
        _=>0
    };

    internal string? Hit(Point point)
    {
        for(int i=hits.Count-1;i>=0;i--)if(hits[i].Bounds.Contains(point))return hits[i].Id;
        foreach(var (a,b,id) in strokes)
        {
            Vector ab=b-a,ap=point-a;
            double t=Math.Clamp((ap.X*ab.X+ap.Y*ab.Y)/Math.Max(1,ab.X*ab.X+ab.Y*ab.Y),0,1);
            if(((Vector)(point-(a+ab*t))).Length<7)return id;
        }
        return null;
    }

    static IBrush BrushFor(string color)=>Brush.Parse(color);
    static void Label(DrawingContext c,string value,double x,double y,string color=Ink,double size=12,bool bold=false,bool left=false)
    {
        var font=new Typeface(FontFamily.Default,FontStyle.Normal,bold?FontWeight.SemiBold:FontWeight.Normal);
        var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,font,size,BrushFor(color));
        c.DrawText(text,new Point(left?x:x-text.Width/2,y-text.Height/2));
    }
    static string Short(string text,int limit)=>text.Length>limit?text[..(limit-1)]+"…":text;
    public override void Render(DrawingContext c)
    {
        hits.Clear();strokes.Clear();
        c.FillRectangle(Brushes.White,new Rect(Bounds.Size));
        if(mode==NetworkView.Pressure)Pressure(c);
        else if(mode is NetworkView.Critical or NetworkView.Comparison)Bars(c);
        else Scheme(c);
    }

    void Scheme(DrawingContext c)
    {
        double scale=Bounds.Width/BuildingDiagram.Width;
        bool thermal=mode==NetworkView.Heat;
        foreach(var row in diagram.Rows)
            if(row.Key==path.BranchId)c.DrawRectangle(BrushFor("#EDF7F6"),null,new Rect(4,row.Value-32,Bounds.Width-8,64),6,6);
        foreach(var line in diagram.Lines)
        {
            var a=new Point(line.X1*scale,line.Y1);
            var b=new Point(line.X2*scale,line.Y2);
            var pen=new Pen(BrushFor(line.Color),line.EdgeId==selected?3:1.6);
            c.DrawLine(pen,a,b);
            if(line.EdgeId is not {} id)continue;
            strokes.Add((a,b,id));
            double direction=Math.Sign(line.X2-line.X1);
            var tip=b-new Vector(direction*8,0);
            c.DrawLine(pen,tip,tip-new Vector(direction*4,3));
            c.DrawLine(pen,tip,tip-new Vector(direction*4,-3));
        }
        foreach(var item in diagram.Items.OrderBy(x=>x.Node))
        {
            bool active=item.Id==selected;
            var at=new Point(item.X*scale,item.Y);
            if(item.Node)
            {
                if(active)c.DrawEllipse(BrushFor("#FFD7B4"),null,at,11,11);
                c.DrawEllipse(active?BrushFor(Warm):Brushes.White,new Pen(BrushFor(item.Color),2),at,5,5);
                hits.Add((new Rect(at.X-9,at.Y-10,18,20),item.Id));
                continue;
            }
            var flow=flows[item.Id];
            double width=Math.Min(110,scale*98);
            var rect=new Rect(at.X-width/2,at.Y-23,width,46);
            hits.Add((rect,item.Id));
            var color=active?Warm:item.Color;
            c.DrawRectangle(BrushFor(active?"#FFF0E1":"#FFFFFF"),new Pen(BrushFor(active?Warm:Line),active?2:1.2),rect,6,6);
            bool load=flow.TargetM3S.HasValue;
            string name=Short(item.Label,width<82?9:13);
            string value=flow.Setting!=null?"Stufe "+flow.Setting:load?$"{flow.FlowM3S*3600000:N1} l/h":
                $"{Math.Abs(flow.DropPa)/1000:N2} kPa";
            if(item.Id=="plant")value=heat.TryGetValue(item.Id,out var plant)?$"{plant.HeatAddedW:N0} W":"–";
            if(thermal)
            {
                value=heat.TryGetValue(item.Id,out var t)?$"{t.OutletK-273.15:N1} °C":"–";
                if(t!=null && (load || item.Id=="plant"))name=$"{t.HeatAddedW:+0;-0;0} W";
            }
            Label(c,name,at.X,at.Y-9,color,11,true);
            Label(c,Short(value,12),at.X,at.Y+9,Ink,11);
            if(load && (thermal || name!=item.Label))Label(c,Short(item.Label,18),at.X,at.Y+30,Muted,10);
        }
    }

    void Pressure(DrawingContext c)
    {
        var links=graph.Network.Links.ToDictionary(x=>x.Id);
        string[] ids=[links[path.Edges[0]].From,..path.Edges.Select(id=>links[id].To)];
        var pressure=state.Solution.Nodes.ToDictionary(x=>x.Id,x=>x.PressurePa/1000);
        double min=ids.Min(id=>pressure[id]),max=ids.Max(id=>pressure[id]);
        double step=(Bounds.Width-82)/(ids.Length-1);
        Point At(int i)=>new(41+step*i,264-207*(pressure[ids[i]]-min)/Math.Max(.000001,max-min));
        Label(c,"Knotendruck in kPa · Bezug Rücklauf",16,18,Muted,12,true,true);
        for(int i=0;i<5;i++)
        {
            double y=264-207*i/4;
            c.DrawLine(new Pen(BrushFor(Line)),new Point(30,y),new Point(Bounds.Width-30,y));
        }
        for(int i=0;i<path.Edges.Length;i++)
        {
            string key=path.Edges[i];
            var a=At(i);var b=At(i+1);
            c.DrawLine(new Pen(BrushFor(selected==key?Warm:Sea),selected==key?4:2.5),a,b);
            strokes.Add((a,b,key));
            string title=state.Details[key].Title switch {
                "Heizschleife"=>"Kreis","Fußbodenkreis"=>"FBH","Heizkörper"=>"HK",var label=>label};
            double x=(a.X+b.X)/2;
            Label(c,title,x,305,selected==key?Warm:Ink,11,true);
            Label(c,(flows[key].DropPa/1000).ToString("+0.00;-0.00;0"),x,323,Muted,11);
            hits.Add((new Rect(x-step/2,291,step,48),key));
        }
        for(int i=0;i<ids.Length;i++)
        {
            var p=At(i);
            c.DrawEllipse(BrushFor(selected==ids[i]?Warm:Sea),new Pen(Brushes.White,1),p,6,6);
            bool steep=(i>0 && At(i-1).Y<p.Y-35) || (i+1<ids.Length && At(i+1).Y<p.Y-35);
            double labelY=p.Y+(steep?16:-17);
            Label(c,pressure[ids[i]].ToString("N2"),p.X,labelY,Ink,11,true);
            hits.Add((new Rect(p.X-17,Math.Min(labelY,p.Y)-9,34,36),ids[i]));
        }
    }

    void Bars(DrawingContext c)
    {
        bool critical=mode==NetworkView.Critical;
        var paths=graph.Budget.Paths.OrderByDescending(x=>x.RequiredPa).ToArray();
        var before=graph.Before?.Solution.Links.ToDictionary(f=>f.Id);
        double max=critical?Math.Max(graph.Budget.PumpGainPa,paths[0].RequiredPa):
            paths.Max(p=>Math.Max(p.TargetM3S,Math.Max(before?[p.BranchId+"-load"].FlowM3S??0,flows[p.BranchId+"-load"].FlowM3S)));
        double span=Bounds.Width-307;
        Label(c,critical?"Sollbedarf · kPa":"Volumenstrom · l/h",14,24,Ink,13,true,true);
        Label(c,critical?"Strich = Pumpendruck bei Soll":"Grau vorher   /   Grün nachher   /   Strich = Soll",Bounds.Width-156,24,Muted,11);
        int row=0;
        foreach(var route in paths)
        {
            var id=route.BranchId+"-load";
            var y=73+58*row++;
            var rect=new Rect(5,y-26,Bounds.Width-10,52);
            hits.Add((rect,id));
            if(route==path)c.DrawRectangle(BrushFor(Tint),null,rect,6,6);
            Label(c,Short(route.BranchId,14),14,y,Ink,12,true,true);
            double reference=critical?graph.Budget.PumpGainPa:route.TargetM3S;
            double value=critical?route.RequiredPa:flows[id].FlowM3S;
            double? prior=before?[id].FlowM3S;
            void Bar(double length,double top,string color)=>c.DrawRectangle(BrushFor(color),null,
                new Rect(132,top,span*length/max,10),3,3);
            if(critical)Bar(value,y-5,value>reference?Warm:Sea);
            else
            {
                if(prior.HasValue)Bar(prior.Value,y-12,"#95AABC");
                Bar(value,y+2,Sea);
            }
            if(reference>=0)
            {
                double x=132+span*reference/max;
                c.DrawLine(new Pen(BrushFor(Ink),1.6),new Point(x,y-16),new Point(x,y+16));
            }
            Label(c,critical?$"{value/1000:N2} kPa":$"{(prior*3600000)?.ToString("N1")??"–"} → {value*3600000:N1}",
                Bounds.Width-85,y-9,Ink,13,true);
            Label(c,critical?$"Reserve {(reference-value)/1000:N2}":"Soll "+(reference*3600000).ToString("N1"),
                Bounds.Width-85,y+10,Muted,11);
        }
    }
}
