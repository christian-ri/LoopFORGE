using System.Numerics;
using LoopForge.Core;

namespace LoopForge.Application;

// Opaque, orthographic preview for both hosts. The returned pixels are BGRA32.
public static class EquipmentPreview
{
    const int Sides=32;
    public static int[] Render(EquipmentSymbol symbol,int width,int height,double azimuth,double elevation,
        double zoom=1,bool connectors=true)
    {
        if(width is <1 or >4096 ||height is <1 or >4096||!double.IsFinite(azimuth+elevation)||zoom is not (>=.25 and <=4))
            throw new ArgumentOutOfRangeException(nameof(width));
        var pixels=new int[width*height];Array.Fill(pixels,unchecked((int)0xfff3f7fa));
        var depth=new float[pixels.Length];Array.Fill(depth,float.PositiveInfinity);
        var transform=Matrix4x4.CreateRotationZ((float)azimuth)*Matrix4x4.CreateRotationX((float)elevation);
        var min=new Vector3(float.MaxValue);var max=new Vector3(float.MinValue);
        Vector3 Project(double x,double y,double z)
        {
            var v=Vector3.Transform(new((float)x,(float)y,(float)z),transform);
            var view=new Vector3(v.X,-v.Z,v.Y);
            min=Vector3.Min(view,min);max=Vector3.Max(view,max);
            return view;
        }
        var triangles=new List<(Vector3 A,Vector3 B,Vector3 C,int Paint)>();
        void Face(Vector3 a,Vector3 b,Vector3 c,int color)
        {
            var n=Vector3.Normalize(Vector3.Cross(b-a,c-a));
            if(n.Z>=0)return;
            float light=.76f-.19f*n.X-.22f*n.Y-.18f*n.Z;
            int Tone(int shift)=>Math.Clamp((int)(((color>>shift)&255)*light),0,255);
            triangles.Add((a,b,c,unchecked((int)0xff000000)|(Tone(16)<<16)|(Tone(8)<<8)|Tone(0)));
        }
        void Body(SymbolPart p)
        {
            int color=Convert.ToInt32(p.Paint,16),count=p.Round?Sides:4;
            double radius=(p.Axis==PartAxis.X?p.DepthM:p.WidthM)/2;
            Vector3 Vertex(int i,bool high)
            {
                double angle=i*2*Math.PI/count;
                double u=p.Round?radius*Math.Cos(angle):p.WidthM*(i is 1 or 2?.5:-.5);
                double v=p.Round?radius*Math.Sin(angle):p.DepthM*(i>=2?.5:-.5);
                return p.Axis switch {
                    PartAxis.X=>Project(p.X+(high?.5:-.5)*p.WidthM,p.Y+u,p.Z+radius+v),
                    PartAxis.Y=>Project(p.X+u,p.Y+(high?.5:-.5)*p.DepthM,p.Z+radius-v),
                    _=>Project(p.X+u,p.Y+v,p.Z+(high?p.HeightM:0))
                };
            }
            var bottom=Vertex(0,false);var top=Vertex(0,true);
            var a=bottom;var b=top;
            for(int i=1;i<=count;i++)
            {
                var c=Vertex(i%count,false);var d=Vertex(i%count,true);
                Face(a,c,d,color);Face(a,d,b,color);
                if(i>1&&i<count){Face(bottom,c,a,color);Face(top,b,d,color);}
                a=c;b=d;
            }
        }
        foreach(var part in symbol.Parts)Body(part);
        var markers=new List<(Vector3 P,bool Supply)>();
        foreach(var port in symbol.Ports)
        {
            double length=EquipmentSymbol.PadM,bore=port.BoreM;
            Body(port.Nx==0?new("pad",port.X,port.Y,Math.Min(port.FaceZ,port.Z),bore,bore,length,true,PartAxis.Z,"697985"):
                new("pad",(port.X+port.FaceX)/2,port.Y,port.Z-bore/2,length,bore,bore,true,PartAxis.X,"697985"));
            markers.Add((Project(port.FaceX,port.Y,port.FaceZ),port.Supply));
        }
        var track=new List<Vector3>();
        foreach(var seg in symbol.Loop??[])
        {
            int steps=seg.RadiusM>0?32:1;
            for(int i=0;i<=steps;i++)
            {
                var p=seg.At((double)i/steps);
                track.Add(Project(p.X,-p.Y,0));
            }
        }
        float scale=(float)(.83*zoom*Math.Min(width/(max.X-min.X),height/(max.Y-min.Y)));
        Vector3 Screen(Vector3 p)=>(p-(min+max)*.5f)*scale+new Vector3(width*.5f,height*.5f,0);
        foreach(var (a,b,c,color) in triangles)
        {
            var u=Screen(a);var v=Screen(b);var w=Screen(c);
            var low=Vector3.Min(u,Vector3.Min(v,w));var high=Vector3.Max(u,Vector3.Max(v,w));
            v-=u;w-=u;
            float det=v.X*w.Y-v.Y*w.X;
            if(Math.Abs(det)<1e-6)continue;
            for(int y=Math.Max(0,(int)low.Y);y<=Math.Min(height-1,high.Y);y++)
            for(int x=Math.Max(0,(int)low.X);x<=Math.Min(width-1,high.X);x++)
            {
                float dx=x+.5f-u.X,dy=y+.5f-u.Y;
                float r=(dx*w.Y-dy*w.X)/det,t=(dy*v.X-dx*v.Y)/det;
                if(r<0||t<0||r+t>1)continue;
                int index=y*width+x;
                float z=u.Z+r*v.Z+t*w.Z;
                if(z>=depth[index])continue;
                depth[index]=z;pixels[index]=color;
            }
        }
        void Disc(Vector3 p,float radius,int color)
        {
            for(int y=Math.Max(0,(int)(p.Y-radius));y<=Math.Min(height-1,p.Y+radius);y++)
            for(int x=Math.Max(0,(int)(p.X-radius));x<=Math.Min(width-1,p.X+radius);x++)
                if((x-p.X)*(x-p.X)+(y-p.Y)*(y-p.Y)<=radius*radius)pixels[y*width+x]=color|unchecked((int)0xff000000);
        }
        for(int i=1;i<track.Count;i++)
        {
            var a=Screen(track[i-1]);var b=Screen(track[i]);
            int steps=(int)Vector3.Distance(a,b)+1;
            for(int j=0;j<=steps;j++)Disc(Vector3.Lerp(a,b,(float)j/steps),Math.Max(1,(float)symbol.OutsideM!.Value*scale/2),0x198184);
        }
        if(connectors)foreach(var (p,hot) in markers)
        {
            Disc(Screen(p),9,0xffffff);Disc(Screen(p),6,hot?0xf27617:0x0075a5);
        }
        return pixels;
    }
}
