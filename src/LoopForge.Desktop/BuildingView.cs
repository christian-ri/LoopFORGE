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
    sealed record Face(Vertex[] Vertices,string Level,IBrush Color);
    sealed record ProjectedFace(APoint[] Points,IBrush Fill,Pen Stroke,double Depth);
    static readonly IBrush BackgroundFill=Brush.Parse("#F5F8FB"), MutedFill=Brush.Parse("#E4EAEE");
    static readonly IBrush SlabFill=Brush.Parse("#D8E9EB"), ExteriorFill=Brush.Parse("#D9E3EA"), InteriorFill=Brush.Parse("#ECF4F7");
    static readonly IBrush WallTop=Brush.Parse("#B7CED8"), WallEnd=Brush.Parse("#C5D6DE");
    static readonly Pen SelectedStroke=new(Brush.Parse("#4E788B"),.9), MutedStroke=new(Brush.Parse("#8397A5"),.9);
    ProjectedFace[] projected=[];
    double cachedAngle=double.NaN;
    Rect projectedBounds;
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
                    faces.Add(new(polygon.Select(p=>new Vertex(p.X,p.Y,level.BaseM)).ToArray(),level.Id,SlabFill));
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
                    var finish=category==WallCategory.Exterior?ExteriorFill:InteriorFill;
                    foreach(int side in new[]{-1,1})
                        faces.Add(new([V(a,side,baseHeight),V(b,side,baseHeight),V(b,side,top),V(a,side,top)],level.Id,finish));
                    faces.Add(new([V(a,-1,top),V(b,-1,top),V(b,1,top),V(a,1,top)],level.Id,WallTop));
                    faces.Add(new([V(a,-1,baseHeight),V(a,1,baseHeight),V(a,1,top),V(a,-1,top)],level.Id,WallEnd));
                    faces.Add(new([V(b,-1,baseHeight),V(b,1,baseHeight),V(b,1,top),V(b,-1,top)],level.Id,WallEnd));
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

    void ProjectFaces(double angle)
    {
        if(cachedAngle==angle)return;
        cachedAngle=angle;
        double cosine=Math.Cos(angle),sine=Math.Sin(angle),slope=elevation?0:.53;
        double x0=double.PositiveInfinity,y0=double.PositiveInfinity,x1=double.NegativeInfinity,y1=double.NegativeInfinity;
        projected=new ProjectedFace[faces.Count];
        for(int i=0;i<faces.Count;i++)
        {
            var face=faces[i];
            var points=new APoint[face.Vertices.Length];
            double depth=0;
            for(int j=0;j<points.Length;j++)
            {
                var vertex=face.Vertices[j];
                double side=vertex.X*sine+vertex.Y*cosine;
                double x=vertex.X*cosine-vertex.Y*sine,y=slope*side-vertex.Z;
                points[j]=new(x,y);
                depth+=side+slope*vertex.Z;
                x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);
            }
            bool selected=face.Level==levelId;
            projected[i]=new(points,selected?face.Color:MutedFill,selected?SelectedStroke:MutedStroke,depth/points.Length);
        }
        // Keep equal-depth ordering for coplanar faces. Their outlines should not flicker on zoom.
        projected=projected.OrderBy(face=>face.Depth).ToArray();
        projectedBounds=new(x0,y0,x1-x0,y1-y0);
    }

    public override void Render(DrawingContext c)
    {
        c.FillRectangle(BackgroundFill,new Rect(Bounds.Size));
        if(faces.Count==0)return;
        double angle=elevation?Math.Round(camera.Angle/(Math.PI/2))*(Math.PI/2):camera.Angle;
        ProjectFaces(angle);
        double scale=camera.Zoom*Math.Max(.1,Math.Min((Bounds.Width-60)/Math.Max(.1,projectedBounds.Width),
            (Bounds.Height-60)/Math.Max(.1,projectedBounds.Height)));
        var centre=projectedBounds.Center;
        double left=Bounds.Width/2-centre.X*scale,top=Bounds.Height/2-centre.Y*scale;
        APoint At(APoint p)=>new(left+p.X*scale,top+p.Y*scale);
        foreach(var face in projected)
        {
            var path=new StreamGeometry();
            using(var g=path.Open())
            {
                g.BeginFigure(At(face.Points[0]),true);
                for(int j=1;j<face.Points.Length;j++)g.LineTo(At(face.Points[j]));
                g.EndFigure(true);
            }
            c.DrawGeometry(face.Fill,face.Stroke,path);
        }
    }
}
