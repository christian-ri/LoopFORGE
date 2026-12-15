using Point = Avalonia.Point;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed class Camera
{
    internal double Scale;
    internal Spot Center;
    internal bool AutoFit=true;
    public void Fit(){Scale=0;AutoFit=true;}
}

internal sealed record Readout(double? Value,string Label,string Color,double? Flow);

internal sealed class NetworkCanvas : Control
{
    readonly Project model;
    readonly Camera camera;
    readonly string? selected;
    readonly PartKind? tool;
    readonly IReadOnlyDictionary<string,Readout> values;
    readonly HashSet<string> open;
    Schematic layout;
    Point? press;
    Spot startCenter;
    Anchor? first,hover;
    string? hit;
    string? joinTarget;
    bool dragged,pan;
    double zoom=>camera.Scale;
    Point origin=>new(Bounds.Width/2,Bounds.Height/2);
    Point Screen(Spot p)=>origin+new Vector((p.X-camera.Center.X)*zoom,(p.Y-camera.Center.Y)*zoom);
    Spot World(Point p)=>new(camera.Center.X+(p.X-origin.X)/zoom,camera.Center.Y+(p.Y-origin.Y)/zoom);
    public event Action<string?>? Select;
    public event Action<Anchor,Anchor>? Connect;
    public event Action<string,string>? Join;
    public event Action<Schematic,string>? MoveObject;
    public event Action<string>? Hint;
    public event Action<double>? ZoomChanged;

    public NetworkCanvas(Project project, Camera view, string? selection, PartKind? active,IReadOnlyDictionary<string,Readout> data)
    {
        ClipToBounds=true;Focusable=true;
        model=project;layout=project.Layout!;camera=view;selected=selection;tool=active;values=data;
        open=[..Drafts.OpenEnds(project.Network)];
        Cursor=new Cursor(active==null?StandardCursorType.Arrow:StandardCursorType.Cross);
        PointerWheelChanged+=(_,e)=>{Zoom(Math.Pow(1.16,Math.Clamp(e.Delta.Y,-5,5)),e.GetPosition(this));e.Handled=true;};
        PointerPressed+=(_,e)=>{
            Focus();
            var mouse=e.GetCurrentPoint(this);
            if(mouse.Properties.IsRightButtonPressed){Cancel();return;}
            var pt=mouse.Position;
            Start(pt,mouse.Properties.IsMiddleButtonPressed);
            e.Pointer.Capture(this);e.Handled=true;
        };
        PointerMoved+=(_,e)=>MovePointer(e.GetPosition(this));
        PointerExited+=(_,_)=>{hover=null;InvalidateVisual();};
        PointerReleased+=(_,e)=>{
            if(press==null)return;
            Finish(e.GetPosition(this));
            e.Pointer.Capture(null);e.Handled=true;
        };
        PointerCaptureLost+=(_,_)=>{press=null;layout=model.Layout!;InvalidateVisual();};
        SizeChanged+=(_,e)=>{if(zoom==0 || e.PreviousSize.Width>0 && e.PreviousSize.Height>0 && camera.AutoFit)Fit();};
    }

    public void Fit()
    {
        if(Bounds.Width<20 || Bounds.Height<20)return;
        camera.AutoFit=true;
        var points=layout.Nodes.Values.Concat(layout.Symbols.Values).ToArray();
        if(points.Length==0){camera.Scale=1;camera.Center=new(0,0);}
        else
        {
            double left=points.Min(p=>p.X), right=points.Max(p=>p.X), top=points.Min(p=>p.Y), bottom=points.Max(p=>p.Y);
            camera.Center=new((left+right)/2,(top+bottom)/2);
            camera.Scale=Math.Clamp(Math.Min((Bounds.Width-110)/Math.Max(1,right-left),
                (Bounds.Height-116)/Math.Max(1,bottom-top)),.001,1.55);
        }
        ZoomChanged?.Invoke(zoom);InvalidateVisual();
    }

    public void Zoom(double factor,Point? point=null)
    {
        if(zoom==0)Fit();
        if(zoom==0)return;
        camera.AutoFit=false;
        var at=point??origin;var before=World(at);
        camera.Scale=Math.Clamp(zoom*factor,.001,8);
        var delta=at-origin;
        camera.Center=new(before.X-delta.X/zoom,before.Y-delta.Y/zoom);
        ZoomChanged?.Invoke(zoom);InvalidateVisual();
    }

    public void Reveal(string id)
    {
        var link=model.Network.Links.FirstOrDefault(e=>e.Id==id);
        var p=link==null?layout.Nodes[id]:layout.Center(link);
        var here=Screen(p);
        if(here.X<55 || here.X>Bounds.Width-55 || here.Y<54 || here.Y>Bounds.Height-54)
        { camera.Center=p;camera.AutoFit=false;InvalidateVisual(); }
    }

    static double Snap(double d)=>Math.Round(d/20)*20;
    Anchor Target(Point p)
    {
        var nearest=layout.Nodes.OrderBy(n=>((Vector)(Screen(n.Value)-p)).Length).FirstOrDefault();
        if(nearest.Key!=null && ((Vector)(Screen(nearest.Value)-p)).Length<=16)return new(nearest.Value,nearest.Key);
        var w=World(p);
        return new(new(Snap(w.X),Snap(w.Y)));
    }

    Point[] PathFor(Link edge)
    {
        var a=Screen(layout.Nodes[edge.From]);var b=Screen(layout.Nodes[edge.To]);
        var m=Screen(layout.Center(edge));
        if(!layout.Symbols.ContainsKey(edge.Id))return [a,m,b];
        // Draw the two header risers to the selected level, keeping the symbol on the branch.
        if(Math.Abs(a.X-b.X)<20)return [a,new(m.X,a.Y),m,new(m.X,b.Y),b];
        return [a,new(a.X,m.Y),m,new(b.X,m.Y),b];
    }

    static double Distance(Point p,Point a,Point b)
    {
        var d=b-a;var v=p-a;
        double t=Math.Clamp((v.X*d.X+v.Y*d.Y)/Math.Max(1e-8,d.X*d.X+d.Y*d.Y),0,1);
        return ((Vector)(a+d*t-p)).Length;
    }

    string? Hit(Point pt)
    {
        var target=Target(pt);
        if(target.Node!=null && ((Vector)(Screen(target.Position)-pt)).Length<=10)return target.Node;
        foreach(var e in model.Network.Links.Reverse())
        {
            Vector v=Screen(layout.Center(e))-pt;
            if(v.Length<19 || (Math.Abs(v.X)<36 && Math.Abs(v.Y)<39 && zoom>.57))return e.Id;
        }
        foreach(var e in model.Network.Links.Reverse())
        {
            var line=PathFor(e);
            for(int i=1;i<line.Length;i++)if(Distance(pt,line[i-1],line[i])<6)return e.Id;
        }
        return null;
    }

    void Cancel(){first=null;hover=null;press=null;layout=model.Layout!;InvalidateVisual();Hint?.Invoke("Verbindung abgebrochen. Esc beendet das Zeichenwerkzeug.");}

    internal void Start(Point p,bool middle=false)
    {
        if(zoom<=0)Fit();
        press=p;dragged=false;startCenter=camera.Center;joinTarget=null;
        hit=Hit(p);pan=middle || (tool==null && hit==null);
        if(tool!=null && !pan && first==null) first=Target(p);
        InvalidateVisual();
    }

    internal void MovePointer(Point p)
    {
        if(zoom<=0)return;
        if(press is {} at)
        {
            Vector v=p-at;
            if(v.Length>4)dragged=true;
            if(dragged && pan){camera.AutoFit=false;camera.Center=new(startCenter.X-v.X/zoom,startCenter.Y-v.Y/zoom);}
            else if(dragged && tool==null && hit!=null)
            {
                var old=model.Layout!;
                var initial=old.Nodes.TryGetValue(hit,out var n)?n:old.Center(model.Network.Links.Single(e=>e.Id==hit));
                var move=new Spot(Snap(initial.X+v.X/zoom),Snap(initial.Y+v.Y/zoom));
                if(open.Contains(hit))
                {
                    joinTarget=old.Nodes.Where(pair=>pair.Key!=hit && ((Vector)(Screen(pair.Value)-p)).Length<=14)
                        .OrderBy(pair=>((Vector)(Screen(pair.Value)-p)).Length).Select(pair=>pair.Key).FirstOrDefault();
                    if(joinTarget!=null)move=old.Nodes[joinTarget];
                }
                if(move.InBounds())layout=old.Move(hit,move);
            }
        }
        if(tool!=null)hover=Target(p);
        if(press!=null || tool!=null)InvalidateVisual();
    }

    internal void Finish(Point p)
    {
        if(press==null)return;
        MovePointer(p);press=null;
        if(tool!=null && !pan && first is {} from)
        {
            var to=Target(p);
            if(from.Position==to.Position)
            {
                Hint?.Invoke("Endpunkt wählen · Am Kreis einrasten oder auf eine freie Stelle klicken · Esc beendet das Werkzeug");
                return;
            }
            if(((Vector)(Screen(from.Position)-Screen(to.Position))).Length<45)
            {
                Hint?.Invoke("Die Anschlüsse liegen zu dicht beieinander. Vergrößern oder einen weiter entfernten Punkt wählen.");
                return;
            }
            first=null;hover=null;Connect?.Invoke(from,to);
        }
        else if(tool==null && dragged && hit!=null && !pan)
        {
            if(joinTarget!=null)
            {
                var target=joinTarget;
                joinTarget=null;layout=model.Layout!;InvalidateVisual();
                Join?.Invoke(hit,target);return;
            }
            if(layout.Nodes.Values.Distinct().Count()!=layout.Nodes.Count)
            {
                layout=model.Layout!;
                Hint?.Invoke("Knoten bleiben getrennt. Zum Umstecken die Anschlüsse in den Eigenschaften wählen.");
                InvalidateVisual();return;
            }
            MoveObject?.Invoke(layout,hit);
        }
        else if(!dragged && tool==null)Select?.Invoke(hit);
    }

    static readonly IBrush Ink=Brush.Parse("#18394D"),Muted=Brush.Parse("#526E82"),Paper=Brush.Parse("#FBFDFE"),
        Highlight=Brush.Parse("#E97722"),Blue=Brush.Parse("#007687");
    static readonly Typeface Normal=new(FontFamily.Default),Bold=new(FontFamily.Default,FontStyle.Normal,FontWeight.SemiBold);
    static void Label(DrawingContext c,Point p,string text,double size,IBrush brush,bool bold=false,IBrush? fill=null)
    {
        var f=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,bold?Bold:Normal,size,brush);
        var pos=p-new Vector(f.Width/2,f.Height/2);
        if(fill!=null)c.DrawRectangle(fill,null,new Rect(pos.X-4,pos.Y-1,f.Width+8,f.Height+2),3,3);
        c.DrawText(f,pos);
    }

    static void Arrow(DrawingContext c,Point at,Vector direction,Pen pen)
    {
        if(direction.Length<.001)return;
        var d=direction/direction.Length; var side=new Vector(-d.Y,d.X);
        c.DrawLine(pen,at-d*6+side*4,at);c.DrawLine(pen,at,at-d*6-side*4);
    }

    static void Symbol(DrawingContext c,Point m,Link link,IBrush color,Vector forward,bool active)
    {
        var pen=new Pen(color,2,lineCap:PenLineCap.Round,lineJoin:PenLineJoin.Round);
        void Stroke(double x,double y,double x2,double y2)=>c.DrawLine(pen,m+new Vector(x,y),m+new Vector(x2,y2));
        if(active)c.DrawEllipse(Brush.Parse("#FFEFDF"),new Pen(Highlight,1.5),m,21,21);
        var fill=active?Brush.Parse("#FFF7F0"):Brushes.White;
        switch(link)
        {
            case Pump:
                c.DrawEllipse(fill,pen,m,14,14);
                var d=forward.Length<1e-6?new Vector(1,0):forward/forward.Length;
                var side=new Vector(-d.Y,d.X);
                c.DrawLine(pen,m-d*6+side*10,m+d*11);c.DrawLine(pen,m+d*11,m-d*6-side*10);break;
            case Source:
                c.DrawRectangle(fill,pen,new Rect(m.X-15,m.Y-13,30,26),5,5);
                Stroke(-10,1,-6,-5);Stroke(-6,-5,5,5);Stroke(5,5,10,-1);break;
            case Emitter:
                c.DrawRectangle(fill,pen,new Rect(m.X-16,m.Y-11,32,22),3,3);
                for(int x=-10;x<=10;x+=5)Stroke(x,-7,x,7);break;
            case Valve:
                c.DrawEllipse(fill,null,m,16,14);
                Stroke(-13,-10,13,10);Stroke(-13,10,13,-10);
                Stroke(-13,-10,-13,10);Stroke(13,-10,13,10);break;
            case Pipe:
                c.DrawRectangle(fill,pen,new Rect(m.X-15,m.Y-6,30,12),2,2);
                Stroke(-10,-5,-10,5);Stroke(10,-5,10,5);break;
        }
    }

    public override void Render(DrawingContext c)
    {
        double w=Bounds.Width,h=Bounds.Height;
        c.FillRectangle(Paper,new Rect(0,0,w,h));
        if(zoom<=0)return;
        double grid=20*zoom;
        while(grid<13)grid*=5;
        var dot=Brush.Parse("#D9E5EB");
        var zero=Screen(default);
        for(double x=zero.X%grid;x<w;x+=grid)
            for(double y=zero.Y%grid;y<h;y+=grid)c.DrawEllipse(dot,null,new Point(x,y),.95,.95);
        if(layout.Nodes.Count==0 && first==null)
        {
            var msg=tool==null?"Dein Rohrnetz beginnt hier":"Startpunkt wählen";
            Label(c,origin-new Vector(0,12),msg,19,Ink,true,Paper);
            Label(c,origin+new Vector(0,17),tool==null?"Oben ein Bauteil auswählen und zwei Anschlüsse setzen.":"Zwei Punkte anklicken oder eine Verbindung ziehen.",13,Muted,false,Paper);
        }
        var edges=model.Network.Links.OrderBy(l=>l.Id==selected).ToArray();
        foreach(var e in edges)
        {
            Point[] path=PathFor(e);
            var data=values[e.Id];
            var stroke=Brush.Parse(data.Color);
            var pen=new Pen(stroke,selected==e.Id?3.5:2.3,lineCap:PenLineCap.Round);
            double best=0;int index=0;
            for(int i=1;i<path.Length;i++)
            {
                var length=((Vector)(path[i]-path[i-1])).Length;
                if(length<.1)continue;
                c.DrawLine(pen,path[i-1],path[i]);
                if((i==path.Length/2 || i==path.Length/2+1) && length>best){best=length;index=i;}
            }
            if(best>55 && data.Flow is not 0)
            {
                var dir=path[index]-path[index-1];
                Arrow(c,path[index-1]+dir*.5,dir*(data.Flow<0?-1:1),pen);
            }
        }
        foreach(var e in edges)
        {
            var pt=Screen(layout.Center(e));bool active=e.Id==selected;
            if(pt.X< -80||pt.Y< -60||pt.X>w+80||pt.Y>h+60)continue;
            var data=values[e.Id];
            var color=Brush.Parse(data.Color);
            if(zoom<.35 && !active){c.DrawEllipse(color,null,pt,4,4);continue;}
            var path=PathFor(e);
            var dir=path[^2]-path[1];
            if(path.Length==3)dir=path[^1]-path[0];
            Symbol(c,pt,e,color,dir*(data.Flow<0?-1:1),active);
            if(zoom<.53 && !active)continue;
            var id=e.Id.Length<=13?e.Id:e.Id[..10]+"…";
            bool upright=Math.Abs(dir.Y)>Math.Abs(dir.X);
            var side=upright?new Vector(54,0):default;
            Label(c,pt+side-new Vector(0,upright?9:30),id,12,active?Brush.Parse("#A74309"):Ink,true,active?Brush.Parse("#FFE8D2"):Paper);
            Label(c,pt+side+new Vector(0,upright?9:30),data.Label,12,color,true,Paper);
        }
        foreach(var (id,p) in layout.Nodes)
        {
            var m=Screen(p);
            bool mark=id==selected||hover?.Node==id||joinTarget==id;
            var color=open.Contains(id)?Highlight:Ink;
            if(mark)c.DrawEllipse(Brush.Parse("#FFE3CB"),new Pen(Highlight,1.5),m,11,11);
            c.DrawEllipse(Brushes.White,new Pen(color,2),m,open.Contains(id)||tool!=null?6:4,open.Contains(id)||tool!=null?6:4);
            if(mark || (zoom>.65 && (open.Contains(id)||tool!=null)))
                Label(c,m-new Vector(0,18),id,11,Ink,true,Paper);
        }
        if(tool==null)return;
        if(first is {} a)
        {
            c.DrawEllipse(Brushes.White,new Pen(Blue,3),Screen(a.Position),6,6);
            if(hover is {} b)c.DrawLine(new Pen(Blue,2,DashStyle.Dash),Screen(a.Position),Screen(b.Position));
        }
        if(hover is {} end)c.DrawEllipse(null,new Pen(Blue,2),Screen(end.Position),9,9);
    }
}
