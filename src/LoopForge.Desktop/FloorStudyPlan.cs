using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using LoopForge.Application;
using LoopForge.Core;
using APoint = Avalonia.Point;
using PlanPoint = LoopForge.Core.Point;

namespace LoopForge.Desktop;

internal sealed class PlanBackdrop(PlanUnderlay source) : IDisposable
{
    public PlanUnderlay Source { get; } = source;
    public Bitmap? Image { get; } = source.Image is {} data ? new Bitmap(new MemoryStream(data)) : null;
    public void Dispose() => Image?.Dispose();
}

internal sealed class PlanViewport
{
    public double Zoom { get; set; }=1;
    public Vector Offset { get; set; }
    public PlanBox? Frame { get; set; }
    public void Fit(){Zoom=1;Offset=default;Frame=null;}
}

internal sealed partial class FloorStudyPlan : Control
{
    readonly BuildingFloorResult study;
    readonly string? selected;
    readonly PlanBackdrop? backdrop;
    readonly bool leads;
    readonly LoopForge.Exchange.Drawing drawing;
    readonly PlanViewport viewport;
    double scale=1;
    APoint origin;
    APoint? press;
    bool moved;
    readonly record struct SnapHit(PlanPoint Point,string? Wall,bool Snapped);
    SnapHit? hover;
    public Action<PlanPoint,string?>? DrawPoint { get; set; }
    public Action<string>? SelectRoom { get; set; }
    public Action<string>? SelectWall { get; set; }
    public EnvelopeIssue[] Issues { get; init; }=[];
    public PlanPoint? Marker { get; init; }
    public PlanPoint[] ContourDraft { get; init; }=[];
    public bool SnapEnabled { get; init; }
    public bool RoomsOnly { get; init; }
    public bool ShowHeatingLoad { get; init; }
    public string? Tool { get; init; }
    public string? OpeningHost { get; init; }
    public string? SelectedWall { get; init; }
    public DistributionPath? HydraulicPath {get;init;}
    public Dictionary<string,Flow>? HydraulicFlows {get;init;}
    public string? SelectedComponent {get;init;}
    public Action<string>? SelectComponent {get;init;}

    string? HydraulicHit(APoint at)
    {
        if(HydraulicFlows==null)return null;
        double nearest=7;
        string? id=null;
        foreach(var trace in drawing.Lines.Where(t=>HydraulicFlows.ContainsKey(t.Id)))
        {
            for(int i=1;i<trace.Points.Length;i++)
            {
                var a=trace.Points[i-1];var b=trace.Points[i];
                var start=origin+new Vector(scale*a.X,-scale*a.Y);
                var v=new Vector(scale*(b.X-a.X),scale*(a.Y-b.Y));
                Vector offset=at-start;
                double t=Math.Clamp((v.X*offset.X+v.Y*offset.Y)/Math.Max(1e-12,v.X*v.X+v.Y*v.Y),0,1);
                double distance=(offset-t*v).Length;
                if(distance<nearest){nearest=distance;id=trace.Id;}
            }
        }
        return id;
    }

    public FloorStudyPlan(BuildingFloorResult study,string? selected,PlanBackdrop? backdrop,bool leads,PlanViewport viewport)
    {
        this.study=study;this.selected=selected;this.backdrop=backdrop;this.leads=leads;
        this.viewport=viewport;
        drawing=BuildingExport.Geometry(study);
        ClipToBounds=true;
        PointerWheelChanged+=(_,ev)=>{
            var p=ev.GetPosition(this);
            var prior=viewport.Zoom;
            viewport.Zoom=Math.Clamp(prior*Math.Pow(1.2,ev.Delta.Y),.5,16);
            APoint middle=new(Bounds.Width/2,Bounds.Height/2);
            viewport.Offset=(Vector)(p-middle)-(Vector)(p-middle-viewport.Offset)*(viewport.Zoom/prior);
            InvalidateVisual();ev.Handled=true;
        };
        PointerPressed+=(_,ev)=>{
            press=ev.GetPosition(this);moved=false;
            ev.Pointer.Capture(this);
        };
        PointerMoved+=(_,ev)=>{
            var at=ev.GetPosition(this);
            if(press is {} p)
            {
                Vector displacement=at-p;
                if(moved || displacement.Length>4)
                {
                    moved=true;viewport.Offset+=displacement;press=at;InvalidateVisual();return;
                }
            }
            if(DrawPoint!=null){hover=FindSnap(World(at));InvalidateVisual();}
        };
        PointerExited+=(_,_)=>{hover=null;InvalidateVisual();};
        PointerReleased+=(_,ev)=>{
            if(press!=null && !moved)
            {
                var world=World(ev.GetPosition(this));
                if(DrawPoint!=null)
                {
                    var hit=FindSnap(world);
                    DrawPoint(hit.Point,hit.Wall);
                }
                else if(HydraulicHit(ev.GetPosition(this)) is {} key)SelectComponent?.Invoke(key);
                else if(SelectWall!=null && WallAt(world,false) is {} wall)SelectWall.Invoke(wall.Wall!);
                else
                {
                    var room=study.Rooms.FirstOrDefault(r=>r.Input.Contour is {} loop?RoomContour.Contains(loop,world):
                        r.Input.Outline.Any(b=>world.X>=b.X && world.X<=b.X+b.Width && world.Y>=b.Y && world.Y<=b.Y+b.Height));
                    if(room!=null)SelectRoom?.Invoke(room.Input.Id);
                }
            }
            press=null;ev.Pointer.Capture(null);
        };
        PointerCaptureLost+=(_,_)=>press=null;
    }

    PlanPoint World(APoint p)=>new((p.X-origin.X)/scale,(p.Y-origin.Y)/scale);
    public void Fit(){viewport.Fit();InvalidateVisual();}

    SnapHit? WallAt(PlanPoint p,bool opening)
    {
        if(study.Input.Plan is not {} plan)return null;
        double best=double.PositiveInfinity;
        SnapHit? picked=null;
        foreach(var wall in plan.Walls)
        {
            if(opening && (wall.Form==WallForm.OpenBoundary || OpeningHost!=null && OpeningHost!=wall.Id))continue;
            var target=RoomContour.Closest(p,wall.Start,wall.End);
            double distance=BuildingGeometry.Distance(p,target);
            double depth=wall.Form==WallForm.OpenBoundary?0:plan.WallDepth(wall);
            if(distance>11/scale+depth/2 || distance>=best)continue;
            best=distance;picked=new(target,wall.Id,true);
        }
        return picked;
    }

    SnapHit FindSnap(PlanPoint p)
    {
        if(Tool is "window" or "door" or "passage")return WallAt(p,true)??new(p,null,false);
        if(Tool=="scale")return new(p,null,false);
        var rounded=new PlanPoint(Math.Round(p.X,3),Math.Round(p.Y,3));
        if(!SnapEnabled)return new(rounded,null,false);
        double radius=11/scale;
        if(ContourDraft.Length>=3 && BuildingGeometry.Distance(p,ContourDraft[0])<=radius)
            return new(ContourDraft[0],null,true);
        var edges=study.Rooms.SelectMany(room=>room.Input.Contour is {} loop?RoomContour.Edges(loop):
            room.Input.Outline.SelectMany(b=>RoomContour.Edges(RoomContour.Rectangle(b))));
        if(study.Input.Plan is {} plan)
            edges=edges.Concat(plan.Walls.Select(w=>(w.Start,w.End)))
                .Concat(plan.Zones.SelectMany(z=>RoomContour.Edges(z.Contour??RoomContour.Rectangle(z.Area))));
        if(backdrop?.Source is {Curves:{} curves} source)
        {
            PlanPoint Transform(PlanPoint v)=>new(source.Origin.X+v.X*source.Scale,source.Origin.Y+v.Y*source.Scale);
            edges=edges.Concat(curves.SelectMany(curve=>curve.Zip(curve.Skip(1),(a,b)=>(Transform(a),Transform(b)))));
        }
        double endDistance=radius,edgeDistance=radius;
        PlanPoint? end=null, projected=null;
        (PlanPoint Start,PlanPoint End)? projectedEdge=null;
        foreach(var (a,b) in edges)
        {
            double da=BuildingGeometry.Distance(a,p),db=BuildingGeometry.Distance(b,p);
            if(da<=endDistance){endDistance=da;end=a;}
            if(db<=endDistance){endDistance=db;end=b;}
            if(p.X<Math.Min(a.X,b.X)-radius || p.X>Math.Max(a.X,b.X)+radius ||
                p.Y<Math.Min(a.Y,b.Y)-radius || p.Y>Math.Max(a.Y,b.Y)+radius)continue;
            var candidate=RoomContour.Closest(p,a,b);
            double distance=BuildingGeometry.Distance(p,candidate);
            if(distance<=edgeDistance)
            {
                edgeDistance=distance;projected=candidate;projectedEdge=(a,b);
            }
        }
        if(end is {} vertex)return new(vertex,null,true);

        // Align to earlier corners as well as the latest point. This keeps the
        // fourth point of a sketched rectangle aligned with its first edge.
        var anchors=Marker is {} last?ContourDraft.Append(last):ContourDraft.AsEnumerable();
        double? x=null,y=null;
        double dx=radius,dy=radius;
        foreach(var anchor in anchors)
        {
            if(Math.Abs(p.X-anchor.X)<dx){x=anchor.X;dx=Math.Abs(p.X-anchor.X);}
            if(Math.Abs(p.Y-anchor.Y)<dy){y=anchor.Y;dy=Math.Abs(p.Y-anchor.Y);}
        }
        if(projected is {} edge && projectedEdge is {} segment)
        {
            var aligned=new PlanPoint(x??edge.X,y??edge.Y);
            if(BuildingGeometry.Distance(aligned,RoomContour.Closest(aligned,segment.Start,segment.End))<1e-8)
                return new(aligned,null,true);
            return new(edge,null,true);
        }
        if(x!=null || y!=null)return new(new(x??rounded.X,y??rounded.Y),null,true);
        return new(rounded,null,false);
    }
}
