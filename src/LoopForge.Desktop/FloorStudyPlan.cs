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
    public void Fit(){Zoom=1;Offset=default;}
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
    public Action<PlanPoint>? DrawPoint { get; set; }
    public Action<string>? SelectRoom { get; set; }
    public Action<string>? SelectWall { get; set; }
    public PlanPoint? Marker { get; set; }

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
            if (press is not {} p) return;
            var at=ev.GetPosition(this);Vector d=at-p;
            if (moved || d.Length>4)
            {
                moved=true;viewport.Offset+=d;press=at;InvalidateVisual();
            }
        };
        PointerReleased+=(_,ev)=>{
            if(press!=null && !moved)
            {
                var p=ev.GetPosition(this);
                var world=new PlanPoint((p.X-origin.X)/scale,(p.Y-origin.Y)/scale);
                var room=study.Rooms.FirstOrDefault(r=>r.Input.Outline.Any(b=>world.X>=b.X && world.X<=b.X+b.Width &&
                    world.Y>=b.Y && world.Y<=b.Y+b.Height));
                var wall=study.Input.Plan?.Walls.Select(w=>(w,dist:ToWall(w,world)))
                    .OrderBy(x=>x.dist).FirstOrDefault();
                if(DrawPoint!=null)DrawPoint(world);
                else if(wall is {} picked && picked.w!=null && picked.dist<=Math.Max(.04,8/scale))
                    SelectWall?.Invoke(picked.w.Id);
                else if(room!=null)SelectRoom?.Invoke(room.Input.Id);
            }
            press=null;ev.Pointer.Capture(null);
        };
        PointerCaptureLost+=(_,_)=>press=null;
    }

    public void Fit(){viewport.Fit();InvalidateVisual();}
    static double ToWall(PlanWall w,PlanPoint p)
    {
        double length=BuildingGeometry.Distance(w.Start,w.End);
        double distance=((p.X-w.Start.X)*(w.End.X-w.Start.X)+(p.Y-w.Start.Y)*(w.End.Y-w.Start.Y))/length;
        return BuildingGeometry.Distance(p,BuildingGeometry.Along(w,Math.Clamp(distance,0,length)));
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
        var rectangles=study.Rooms.SelectMany(r=>r.Input.Outline).ToList();
        if(study.Input.Plan is {} buildingPlan)rectangles.AddRange(buildingPlan.Zones.Select(z=>z.Area));
        if(backdrop!=null)rectangles.Add(backdrop.Source.Bounds);
        if(backdrop==null)rectangles.Add(new(0,0,14,10));
        double left=rectangles.Min(b=>b.X),top=rectangles.Min(b=>b.Y);
        double width=rectangles.Max(b=>b.X+b.Width)-left,height=rectangles.Max(b=>b.Y+b.Height)-top;
        scale=viewport.Zoom*Math.Max(1,Math.Min((Bounds.Width-56)/width,(Bounds.Height-56)/height));
        origin=new APoint(Bounds.Width/2-(left+width/2)*scale,Bounds.Height/2-(top+height/2)*scale)+viewport.Offset;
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
        foreach(var room in study.Rooms)
        {
            bool active=selected==room.Input.Id;
            var fill=active ? backdrop!=null?"#A6BCE7E8":"#CDE9E9" : backdrop!=null?"#59D3EBEE":"#E3EDF4";
            foreach(var r in room.Input.Outline)
                c.DrawRectangle(BrushFor(fill),new Pen(BrushFor(active?"#136E79":"#688397"),active?2:1.2),RectFor(r));
        }
        foreach(var zone in study.Input.Plan?.Zones??[])
        {
            string fill=zone.Kind switch { FloorZoneKind.Corridor=>"#6079BDD6", FloorZoneKind.Exclusion=>"#57808B99",_=>"#70FFBA64" };
            c.DrawRectangle(BrushFor(fill),null,RectFor(zone.Area));
        }
        foreach(var room in study.Rooms)
        foreach(var box in room.UnroutedAreas)
            c.DrawRectangle(BrushFor("#30DC5B39"),new Pen(BrushFor("#B74E32"),1,DashStyle.Dash),RectFor(box));
        foreach(var trace in drawing.Lines.Where(t=>t.Layer!="LF_ROOMS"))
        {
            bool opening=trace.Layer.StartsWith("LF_OPENINGS",StringComparison.Ordinal);
            bool wall=trace.Layer.StartsWith("LF_WALL_",StringComparison.Ordinal);
            if(trace.Layer.StartsWith("LF_ZONE_",StringComparison.Ordinal) || trace.Layer=="LF_UNROUTED")continue;
            bool coil=trace.Layer.StartsWith("LF_COIL_",StringComparison.Ordinal);
            if(!opening && !coil && !wall && !leads)continue;
            bool emphasized=selected!=null && trace.Id.StartsWith(selected+"-",StringComparison.Ordinal);
            string color=opening?trace.Layer.EndsWith("DOOR",StringComparison.Ordinal)?"#786448":"#00869B":
                wall?trace.Layer.Contains("EXTERIOR",StringComparison.Ordinal)?"#263D52":"#708798":coil?emphasized?"#C14617":"#C77949":
                trace.Layer.StartsWith("LF_SUPPLY",StringComparison.Ordinal)?"#BD5F30":"#276CAA";
            var pen=new Pen(BrushFor(color),wall?3:opening?4:emphasized?1.8:1.05,opening||coil||wall?null:DashStyle.Dash);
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
            var p=room.Input.Outline.OrderByDescending(r=>r.Area).First().Center;
            string label=room.AreaM2*scale*scale > 6000 ? room.Input.Name : room.Input.Id;
            Label(c,At(p.X,p.Y),label,"#163549");
        }
        if(study.Rooms.Length>0 && (study.Input.Manifold!=new PlanPoint(0,0)||study.Rooms.Any(r=>r.Runs.Length>0)))
        {
            var p=study.Input.Manifold;
            c.DrawRectangle(BrushFor("#16364D"),new Pen(Brushes.White,1),new Rect(At(p.X,p.Y)-new Vector(5,5),new Size(10,10)),2,2);
        }
        if(Marker is {} mark)c.DrawEllipse(Brushes.White,new Pen(BrushFor("#007384"),2.5),At(mark.X,mark.Y),6,6);
        if(backdrop==null && study.Rooms.Length==0)
            Label(c,new APoint(Bounds.Width/2,Bounds.Height/2),"Bild öffnen oder einen Raum über zwei Eckpunkte einzeichnen","#163549",14);
    }
}
