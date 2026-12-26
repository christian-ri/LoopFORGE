using Point = Avalonia.Point;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class NetworkCanvas
{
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
