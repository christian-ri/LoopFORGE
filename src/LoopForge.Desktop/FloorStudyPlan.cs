using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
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

internal sealed class FloorStudyPlan : Control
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

    static IBrush BrushFor(string color)=>Brush.Parse(color);
    static void Label(DrawingContext c,APoint p,string text,string color,double size=12)
    {
        var f=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default,FontStyle.Normal,FontWeight.SemiBold),size,BrushFor(color));
        var pos=p-new Vector(f.Width/2,f.Height/2);
        c.DrawRectangle(BrushFor("#F9FCFF"),null,new Rect(pos.X-4,pos.Y-2,f.Width+8,f.Height+4),3,3);
        c.DrawText(f,pos);
    }

    public override void Render(DrawingContext c)
    {
        c.FillRectangle(BrushFor("#F5F8FB"),new Rect(Bounds.Size));
        if(viewport.Frame==null)
        {
            var rectangles=study.Rooms.SelectMany(r=>r.Input.Contour is {} loop
                ?[new PlanBox(loop.Min(p=>p.X),loop.Min(p=>p.Y),loop.Max(p=>p.X)-loop.Min(p=>p.X),loop.Max(p=>p.Y)-loop.Min(p=>p.Y))]
                :r.Input.Outline).ToList();
            if(study.Input.Plan is {} buildingPlan)rectangles.AddRange(buildingPlan.Zones.Select(z=>z.Area));
            if(backdrop!=null)rectangles.Add(backdrop.Source.Bounds);
            if(rectangles.Count==0)rectangles.Add(new(0,0,14,10));
            double left=rectangles.Min(b=>b.X),top=rectangles.Min(b=>b.Y);
            double width=rectangles.Max(b=>b.X+b.Width)-left,height=rectangles.Max(b=>b.Y+b.Height)-top;
            viewport.Frame=new(left,top,width,height);
        }
        var (viewLeft,viewTop,viewWidth,viewHeight)=viewport.Frame;
        scale=viewport.Zoom*Math.Max(.02,Math.Min((Bounds.Width-56)/Math.Max(.1,viewWidth),(Bounds.Height-56)/Math.Max(.1,viewHeight)));
        origin=new APoint(Bounds.Width/2-(viewLeft+viewWidth/2)*scale,Bounds.Height/2-(viewTop+viewHeight/2)*scale)+viewport.Offset;
        APoint At(double x,double y)=>origin+new Vector(x*scale,y*scale);
        Rect RectFor(PlanBox b)=>new(At(b.X,b.Y),new Size(b.Width*scale,b.Height*scale));
        if(backdrop?.Image is {} image) c.DrawImage(image,new Rect(image.Size),RectFor(backdrop.Source.Bounds));
        else if(backdrop?.Source.Curves is {} curves)
        {
            var pen=new Pen(BrushFor("#637F94"),1);
            var source=backdrop.Source;
            APoint FromDrawing(PlanPoint p)=>At(source.Origin.X+p.X*source.Scale,source.Origin.Y+p.Y*source.Scale);
            foreach(var curve in curves)
                for(int i=1;i<curve.Length;i++)
                    c.DrawLine(pen,FromDrawing(curve[i-1]),FromDrawing(curve[i]));
        }
        else
        {
            double grid=Math.Max(18,scale);
            var dot=BrushFor("#DCE6EE");
            for(double x=origin.X%grid;x<Bounds.Width;x+=grid)
                for(double y=origin.Y%grid;y<Bounds.Height;y+=grid)c.DrawEllipse(dot,null,new APoint(x,y),1,1);
        }
        StreamGeometry Stroke(IEnumerable<PlanPoint> points,bool closed)
        {
            var path=new StreamGeometry();
            using var geometry=path.Open();
            var vertices=points.ToArray();
            geometry.BeginFigure(At(vertices[0].X,vertices[0].Y),closed);
            foreach(var p in vertices.Skip(1))geometry.LineTo(At(p.X,p.Y));
            geometry.EndFigure(closed);
            return path;
        }

        foreach(var room in study.Rooms)
        {
            bool active=selected==room.Input.Id;
            var fill=active ? backdrop!=null?"#A6BCE7E8":"#CDE9E9" : backdrop!=null?"#59D3EBEE":"#E3EDF4";
            if(ShowHeatingLoad)fill=(room.DesignLoadW/Math.Max(.01,room.AreaM2)) switch
            {
                >=65=>"#EBC0A3",>=45=>"#EFDAA7",>=25=>"#C6E3BD",_=>"#B4DEDB"
            };
            var pen=new Pen(BrushFor(active?"#136E79":"#688397"),active?2:1.2);
            if(room.Input.Contour is {} loop)c.DrawGeometry(BrushFor(fill),pen,Stroke(loop,true));
            else foreach(var r in room.Input.Outline)c.DrawRectangle(BrushFor(fill),pen,RectFor(r));
        }
        foreach(var zone in RoomsOnly?[]:study.Input.Plan?.Zones??[])
        {
            string fill=zone.Kind switch { FloorZoneKind.Corridor=>"#6079BDD6",FloorZoneKind.Exclusion=>"#57808B99",
                FloorZoneKind.Heating=>"#465BA992",_=>"#70FFBA64" };
            if(zone.Contour is {} loop)c.DrawGeometry(BrushFor(fill),null,Stroke(loop,true));
            else c.DrawRectangle(BrushFor(fill),null,RectFor(zone.Area));
        }
        foreach(var room in RoomsOnly?[]:study.Rooms)
        foreach(var box in room.UnroutedAreas)
            c.DrawRectangle(BrushFor("#30DC5B39"),new Pen(BrushFor("#B74E32"),1,DashStyle.Dash),RectFor(box));
        if(study.Input.Plan is {} walls)
        foreach(var wall in walls.Walls)
        {
            bool emphasized=wall.Id==SelectedWall || wall.Id==hover?.Wall || wall.Id==OpeningHost;
            string color=emphasized?"#C35823":wall.Form==WallForm.OpenBoundary?"#2D7D89":
                wall.AdjacentId==null && wall.Form==WallForm.Full?"#263D52":"#708798";
            var pen=new Pen(BrushFor(color),wall.Form==WallForm.OpenBoundary?1.5:Math.Max(1,walls.WallDepth(wall)*scale),
                wall.Form==WallForm.OpenBoundary?DashStyle.Dash:null);
            double length=BuildingGeometry.Distance(wall.Start,wall.End);
            var openings=walls.Openings.Where(o=>o.WallId==wall.Id).OrderBy(o=>o.OffsetM);
            double depth=wall.Form==WallForm.OpenBoundary?0:walls.WallDepth(wall);
            bool Junction(PlanPoint p)=>walls.Walls.Any(w=>w.Id!=wall.Id && w.Form!=WallForm.OpenBoundary &&
                (w.Start==p||w.End==p));
            double last=0;
            void DrawPart(double end)
            {
                if(end<=last)return;
                double from=last==0 && Junction(wall.Start)?-depth/2:last;
                double to=end==length && Junction(wall.End)?end+depth/2:end;
                var a=BuildingGeometry.Along(wall,from);
                var b=BuildingGeometry.Along(wall,to);
                c.DrawLine(pen,At(a.X,a.Y),At(b.X,b.Y));
            }
            foreach(var opening in openings)
            {
                DrawPart(opening.OffsetM);
                last=opening.OffsetM+opening.WidthM;
            }
            DrawPart(length);
        }
        foreach(var trace in drawing.Lines.Where(t=>t.Layer!="LF_ROOMS"))
        {
            bool opening=trace.Layer.StartsWith("LF_OPENINGS",StringComparison.Ordinal);
            bool wall=trace.Layer.StartsWith("LF_WALL_",StringComparison.Ordinal);
            if(wall || trace.Layer.StartsWith("LF_ZONE_",StringComparison.Ordinal) || trace.Layer=="LF_UNROUTED")continue;
            bool coil=trace.Layer.StartsWith("LF_COIL_",StringComparison.Ordinal);
            if(!opening && (RoomsOnly || !coil && !wall && !leads))continue;
            bool emphasized=selected!=null && trace.Id.StartsWith(selected+"-",StringComparison.Ordinal);
            string color=opening?trace.Layer.EndsWith("PASSAGE",StringComparison.Ordinal)?"#708798":trace.Layer.EndsWith("DOOR",StringComparison.Ordinal)?"#786448":"#00869B":
                wall?trace.Layer.Contains("EXTERIOR",StringComparison.Ordinal)?"#263D52":"#708798":coil?emphasized?"#C14617":"#C77949":
                trace.Layer.StartsWith("LF_SUPPLY",StringComparison.Ordinal)?"#BD5F30":"#276CAA";
            if(HydraulicPath!=null && !opening)
            {
                emphasized=HydraulicPath.Edges.Contains(trace.Id);
                if(!emphasized)color="#96ABB9";
                else if(coil)color="#00786E";
            }
            var pen=new Pen(BrushFor(color),opening?3:trace.Id==SelectedComponent?3.5:emphasized?1.8:1.05,trace.Layer.EndsWith("PASSAGE",StringComparison.Ordinal)||!opening&&!coil?DashStyle.Dash:null);
            var path=new StreamGeometry();
            using(var g=path.Open())
            {
                g.BeginFigure(At(trace.Points[0].X,-trace.Points[0].Y),false);
                foreach(var p in trace.Points.Skip(1))g.LineTo(At(p.X,-p.Y));
                g.EndFigure(false);
            }
            c.DrawGeometry(null,pen,path);
        }
        foreach(var room in study.Rooms)
        {
            var p=room.Input.Outline.OrderByDescending(r=>r.Area).FirstOrDefault()?.Center??room.Input.Contour![0];
            string label=room.AreaM2*scale*scale > 6000 ? room.Input.Name : room.Input.Id;
            if(HydraulicFlows!=null && HydraulicPath!=null)
            {
                var loads=room.HeatingResult?.Duties.Where(x=>x.LoadW>0)??[];
                double radiator=loads.Sum(g=>Enumerable.Range(1,g.Count).Sum(i=>
                    HydraulicFlows.GetValueOrDefault($"{room.Input.Id}-{g.Id}{i:D2}-load")?.FlowM3S??0));
                if(radiator>0)label+=$" · HK {radiator*3600000:N1} l/h";
                if(room.Runs.Length==0 || radiator>0)Label(c,At(p.X,p.Y),label,"#163549");
                foreach(var run in room.Runs)
                {
                    bool highlighted=HydraulicPath.BranchId==run.Id;
                    var m=run.Panel.Center;
                    if(highlighted || run.Panel.Width*scale>88)
                        Label(c,At(m.X,m.Y),$"{run.Id} · {HydraulicFlows[run.Id+"-load"].FlowM3S*3600000:N1} l/h",
                            highlighted?"#00786E":"#425D73",highlighted?12:10);
                }
            }
            else Label(c,At(p.X,p.Y),label,"#163549");
            if(ShowHeatingLoad)Label(c,At(p.X,p.Y)+new Vector(0,20),
                $"{room.DesignLoadW:N0} W · {room.DesignLoadW/Math.Max(.01,room.AreaM2):N0} W/m²","#163549",10);
        }
        if(!RoomsOnly && study.Rooms.Length>0 && (study.Input.Manifold!=new PlanPoint(0,0)||study.Rooms.Any(r=>r.Runs.Length>0)))
        {
            var p=study.Input.Manifold;
            c.DrawRectangle(BrushFor("#16364D"),new Pen(Brushes.White,1),new Rect(At(p.X,p.Y)-new Vector(5,5),new Size(10,10)),2,2);
        }
        foreach(var issue in Issues)
        {
            var a=At(issue.Start.X,issue.Start.Y);
            var b=At(issue.End.X,issue.End.Y);
            var pen=new Pen(BrushFor("#BE341F"),4,DashStyle.Dash);
            c.DrawLine(new Pen(Brushes.White,6),a,b);
            c.DrawLine(pen,a,b);
            Label(c,a+(b-a)*.5,"!","#BE341F");
        }
        var draftPen=new Pen(BrushFor("#006D80"),2);
        if(ContourDraft.Length>=2)c.DrawGeometry(null,draftPen,Stroke(ContourDraft,false));
        foreach(var point in ContourDraft)c.DrawEllipse(Brushes.White,draftPen,At(point.X,point.Y),3.5,3.5);
        if(Marker is {} mark)c.DrawEllipse(Brushes.White,draftPen,At(mark.X,mark.Y),4,4);
        if(hover is {} focus)
        {
            if((ContourDraft.LastOrDefault()??Marker) is {} prior && (focus.Snapped || Tool is not ("window" or "door" or "passage")))
                c.DrawLine(new Pen(BrushFor("#006D80"),1.25,DashStyle.Dash),At(prior.X,prior.Y),At(focus.Point.X,focus.Point.Y));
            if(focus.Snapped)c.DrawEllipse(Brushes.White,draftPen,At(focus.Point.X,focus.Point.Y),5.5,5.5);
        }
        if(backdrop==null && study.Rooms.Length==0 && Tool==null)
            Label(c,new APoint(Bounds.Width/2,Bounds.Height/2),"Unterlage laden oder eine Raumkontur zeichnen","#163549",14);
    }
}
