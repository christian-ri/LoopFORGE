using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LoopForge.Exchange;

namespace LoopForge.Desktop;

internal sealed class PlanView : Control
{
    readonly Drawing drawing;
    readonly double minX,maxX,minY,maxY;
    int highlighted=-1;
    public void Highlight(int index){highlighted=index;InvalidateVisual();}
    double zoom=1;
    Vector offset;
    Point? anchor;

    public PlanView(Drawing model)
    {
        ClipToBounds=true;
        drawing=model;
        var points=model.Lines.SelectMany(t=>t.Points).DefaultIfEmpty().ToArray();
        minX=points.Min(p=>p.X);maxX=points.Max(p=>p.X);minY=points.Min(p=>p.Y);maxY=points.Max(p=>p.Y);
        PointerWheelChanged+=(_,e)=>
        {
            var next=Math.Clamp(zoom*Math.Pow(1.2,e.Delta.Y),.2,100);
            var position=e.GetPosition(this)-new Point(Bounds.Width/2,Bounds.Height/2);
            offset=position-(position-offset)*(next/zoom);zoom=next;
            InvalidateVisual();e.Handled=true;
        };
        PointerPressed+=(_,e)=>{anchor=e.GetPosition(this);e.Pointer.Capture(this);};
        PointerMoved+=(_,e)=>{if(anchor is Point p){var here=e.GetPosition(this);offset+=here-p;anchor=here;InvalidateVisual();}};
        PointerReleased+=(_,e)=>{anchor=null;e.Pointer.Capture(null);};
        PointerCaptureLost+=(_,_)=>anchor=null;
    }
    public void Fit(){zoom=1;offset=default;InvalidateVisual();}
    public override void Render(DrawingContext c)
    {
        double w=Bounds.Width,h=Bounds.Height;
        c.FillRectangle(Brush.Parse("#F3F7FA"),new Rect(0,0,w,h));
        var grid=new Pen(Brush.Parse("#E1E9EF"),1);
        for(double x=w/2%24;x<w;x+=24)c.DrawLine(grid,new(x,0),new(x,h));
        for(double y=h/2%24;y<h;y+=24)c.DrawLine(grid,new(0,y),new(w,y));
        double scale=zoom*Math.Min((w-52)/Math.Max(maxX-minX,.001),(h-52)/Math.Max(maxY-minY,.001));
        Point Map(Vertex p)=>new(w/2+offset.X+(p.X-(minX+maxX)/2)*scale,h/2+offset.Y-(p.Y-(minY+maxY)/2)*scale);
        var pens=new[]{new Pen(Brush.Parse("#15546D"),1.8),new Pen(Brush.Parse("#E87427"),2.3),new Pen(Brush.Parse("#69869A"),1.4)};
        int i=0;
        foreach(var line in drawing.Lines)
        {
            var path=new StreamGeometry();
            using(var g=path.Open())
            {
                g.BeginFigure(Map(line.Points[0]),false);
                foreach(var p in line.Points.Skip(1)) g.LineTo(Map(p));
                g.EndFigure(false);
            }
            c.DrawGeometry(null,highlighted<0?pens[i%3]:highlighted==i?pens[1]:pens[2],path);
            i++;
        }
        foreach(var port in drawing.Ports?.Ports??[])
            c.DrawEllipse(Brushes.White,pens[1],Map(new(port.XMetres,port.YMetres)),4,4);
    }
}
