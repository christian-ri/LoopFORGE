using Point = Avalonia.Point;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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

internal sealed partial class NetworkCanvas : Control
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
}
