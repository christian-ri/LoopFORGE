using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LoopForge.Core;
using APoint = Avalonia.Point;
using PlanPoint = LoopForge.Core.Point;

namespace LoopForge.Desktop;

internal sealed class BuildingCamera
{
    public double Angle { get; set; }=-.68;
    public double Zoom { get; set; }=1;
}

internal sealed class BuildingView : Control
{
    readonly record struct Vertex(double X,double Y,double Z);
    sealed record Face(Vertex[] Vertices,string Level,string Color);
    readonly List<Face> faces=[];
    readonly BuildingCamera camera;
    readonly bool elevation;
    readonly string levelId;
    APoint? drag;

    public BuildingView(FloorBuilding project,string levelId,BuildingCamera camera,bool elevation)
    {
        this.levelId=levelId;this.camera=camera;this.elevation=elevation;
        ClipToBounds=true;
        var layout=project.Layout??BuildingLayout.Default();
        foreach(var level in layout.Levels)
        {
            var floor=layout.Project(project,level.Id);
            foreach(var room in floor.Rooms)
            {
                var outline=room.Contour is {} loop?new[]{loop}:room.Outline.Select(RoomContour.Rectangle);
                foreach(var polygon in outline)
                    faces.Add(new(polygon.Select(p=>new Vertex(p.X,p.Y,level.BaseM)).ToArray(),level.Id,"#D8E9EB"));
            }
            var plan=BuildingGeometry.FromLegacy(floor);
            foreach(var wall in plan.Walls.Where(w=>w.Form!=WallForm.OpenBoundary))
            {
                var category=plan.WallTypes.Single(t=>t.Id==wall.TypeId).Category;
                double height=wall.HeightM??floor.Rooms.Where(r=>r.Id==wall.RoomId||r.Id==wall.AdjacentId)
                    .Select(r=>r.HeightM).DefaultIfEmpty(level.HeightM).Min();
                double length=BuildingGeometry.Distance(wall.Start,wall.End);
                double halfDepth=plan.WallDepth(wall)/2;
                double dx=(wall.End.Y-wall.Start.Y)/length*halfDepth,dy=(wall.Start.X-wall.End.X)/length*halfDepth;
                void Panel(double from,double to,double baseHeight,double top)
                {
                    if(to-from<1e-8||top-baseHeight<1e-8)return;
                    PlanPoint a=BuildingGeometry.Along(wall,from),b=BuildingGeometry.Along(wall,to);
                    Vertex V(PlanPoint p,int side,double z)=>new(p.X+side*dx,p.Y+side*dy,level.BaseM+z);
                    string finish=category==WallCategory.Exterior?"#D9E3EA":"#ECF4F7";
                    foreach(int side in new[]{-1,1})
                        faces.Add(new([V(a,side,baseHeight),V(b,side,baseHeight),V(b,side,top),V(a,side,top)],level.Id,finish));
                    faces.Add(new([V(a,-1,top),V(b,-1,top),V(b,1,top),V(a,1,top)],level.Id,"#B7CED8"));
                    faces.Add(new([V(a,-1,baseHeight),V(a,1,baseHeight),V(a,1,top),V(a,-1,top)],level.Id,"#C5D6DE"));
                    faces.Add(new([V(b,-1,baseHeight),V(b,1,baseHeight),V(b,1,top),V(b,-1,top)],level.Id,"#C5D6DE"));
                }
                double former=0;
                foreach(var opening in plan.Openings.Where(o=>o.WallId==wall.Id).OrderBy(o=>o.OffsetM))
                {
                    Panel(former,opening.OffsetM,0,height);
                    former=opening.OffsetM+opening.WidthM;
                    Panel(opening.OffsetM,former,0,opening.SillM);
                    Panel(opening.OffsetM,former,opening.SillM+opening.HeightM,height);
                }
                Panel(former,length,0,height);
            }
        }
        PointerPressed+=(_,e)=>{
            drag=e.GetPosition(this);
            e.Pointer.Capture(this);
        };
        PointerMoved+=(_,e)=>{
            if(drag is not {} start)return;
            var at=e.GetPosition(this);
            camera.Angle+=(at.X-start.X)*.009;
            drag=at;InvalidateVisual();
        };
        PointerReleased+=(_,e)=>{drag=null;e.Pointer.Capture(null);};
        PointerCaptureLost+=(_,_)=>drag=null;
        PointerWheelChanged+=(_,e)=>{
            camera.Zoom=Math.Clamp(camera.Zoom*Math.Pow(1.13,e.Delta.Y),.5,8);
            InvalidateVisual();e.Handled=true;
        };
    }

    public override void Render(DrawingContext c)
    {
        c.FillRectangle(Brush.Parse("#F5F8FB"),new Rect(Bounds.Size));
        if(faces.Count==0)return;
        double angle=elevation?Math.Round(camera.Angle/(Math.PI/2))*(Math.PI/2):camera.Angle;
        double cosine=Math.Cos(angle),sine=Math.Sin(angle);
        double slope=elevation?0:.53;
        double Side(Vertex p)=>p.X*sine+p.Y*cosine;
        APoint Project(Vertex p)=>new(p.X*cosine-p.Y*sine,slope*Side(p)-p.Z);
        var points=faces.SelectMany(f=>f.Vertices).Select(Project).ToArray();
        double minX=points.Min(p=>p.X),maxX=points.Max(p=>p.X),minY=points.Min(p=>p.Y),maxY=points.Max(p=>p.Y);
        double scale=camera.Zoom*Math.Max(.1,Math.Min((Bounds.Width-60)/Math.Max(.1,maxX-minX),
            (Bounds.Height-60)/Math.Max(.1,maxY-minY)));
        APoint At(Vertex v)
        {
            var p=Project(v);
            return new(Bounds.Width/2+(p.X-(maxX+minX)/2)*scale,Bounds.Height/2+(p.Y-(maxY+minY)/2)*scale);
        }
        foreach(var face in faces.OrderBy(f=>f.Vertices.Average(p=>Side(p)+slope*p.Z)))
        {
            var path=new StreamGeometry();
            using(var g=path.Open())
            {
                g.BeginFigure(At(face.Vertices[0]),true);
                foreach(var p in face.Vertices.Skip(1))g.LineTo(At(p));
                g.EndFigure(true);
            }
            var stroke=Brush.Parse(face.Level==levelId?"#4E788B":"#8397A5");
            var fill=Brush.Parse(face.Level==levelId?face.Color:"#E4EAEE");
            c.DrawGeometry(fill,new Pen(stroke,.9),path);
        }
    }
}
