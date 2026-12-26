using System.Text;
using System.Net;
using LoopForge.Core;

namespace LoopForge.Application;

// VIS-07. Junction rails are equipotential. The segments of each branch retain the core IDs.
public sealed record DiagramElement(string Id,int X,int Y,string Label,bool Node,string Color);
public sealed record DiagramLine(int X1,int Y1,int X2,int Y2,string Color,string? EdgeId);
public sealed class BuildingDiagram
{
    public const int Width=1000;
    public int Height {get;}
    public List<DiagramElement> Items {get;}=[];
    public List<DiagramLine> Lines {get;}=[];
    public Dictionary<string,int> Rows {get;}=[];
    public const string Hot="#C84F22",Cold="#236E9F",Neutral="#146860";

    public BuildingDiagram(BuildingGraph graph)
    {
        var groups=TwoPipe.Branches(graph.Design).GroupBy(x=>x.Header).ToArray();
        void Item(string id,int x,int y,string text,string color,bool node=false)=>
            Items.Add(new(id,x,y,text,node,color));
        void Segment(string id,int x1,int x2,int y,string name,string color)
        {
            Lines.Add(new(x1,y,x2,y,color,id));
            Item(id,(x1+x2)/2,y,name,color);
        }
        void Node(string id,int x,int y,string color)=>Item(id,x,y,"",color,true);
        const int left=30,right=970,top=46;
        Node("feed",500,top,Hot);
        Node("supply",left,top,Hot);
        Node("return",right,top,Cold);
        Segment("pump",500,left,top,"Pumpe",Hot);
        Segment("plant",right,500,top,"Erzeuger",Neutral);
        int y=123,trunkEnd=top;
        foreach(var group in groups)
        {
            int headerY=y;
            int x1=left,x2=right;
            if(group.Key is {} h)
            {
                x1=160;x2=840;
                Segment(h+"-in",left,x1,y,h+" VL",Hot);
                Segment(h+"-out",x2,right,y,h+" RL",Cold);
                Node(h+"-s",x1,y,Hot);
                Node(h+"-r",x2,y,Cold);
            }
            foreach(var branch in group)
            {
                string id=branch.Id;
                Rows.Add(id,y);
                Segment(id+"-valve",x1,290,y,"Ventil",Hot);
                Node(id+"-a",290,y,Hot);
                bool floor=branch.Circuit!=null;
                Segment(id+"-in",290,floor?425:555,y,"Vorlauf",Hot);
                if(floor)
                {
                    Node(id+"-b",425,y,Hot);
                    Segment(id+"-coil",425,555,y,"Schleife",Neutral);
                }
                Node(id+"-c",555,y,Neutral);
                Segment(id+"-load",555,695,y,id,Neutral);
                Node(id+"-d",695,y,Cold);
                Segment(id+"-out",695,x2,y,"Rücklauf",Cold);
                y+=72;
            }
            if(group.Key!=null && headerY<y-72)
            {
                Lines.Add(new(x1,headerY,x1,y-72,Hot,null));
                Lines.Add(new(x2,headerY,x2,y-72,Cold,null));
            }
            trunkEnd=group.Key==null?y-72:headerY;
            y+=16;
        }
        Lines.Insert(0,new(left,top,left,trunkEnd,Hot,null));
        Lines.Insert(0,new(right,top,right,trunkEnd,Cold,null));
        Height=y-38;
    }

    public string Svg(GraphState state)
    {
        static string Escape(string value)=>WebUtility.HtmlEncode(value);
        var svg=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {Width} {Height}' role='img' aria-label='Zweirohrnetz'>");
        foreach(var line in Lines)
            svg.Append($"<path d='M{line.X1} {line.Y1}L{line.X2} {line.Y2}' stroke='{line.Color}' stroke-width='2'/>");
        svg.Append("<g font-family='system-ui' text-anchor='middle' font-size='13'>");
        foreach(var item in Items)
        {
            var detail=state.Details[item.Id];
            svg.Append($"<g data-id='{Escape(item.Id)}'><title>{Escape(item.Id+" · "+detail.Value+" · "+detail.Rules+" · "+detail.Formula)}</title>");
            if(item.Node)svg.Append($"<circle cx='{item.X}' cy='{item.Y}' r='6' fill='{item.Color}'/>");
            else
            {
                var f=state.Solution.Links.Single(x=>x.Id==item.Id);
                svg.Append($"<rect x='{item.X-54}' y='{item.Y-20}' width='108' height='40' rx='5' fill='white' stroke='{item.Color}'/>"+
                    $"<text x='{item.X}' y='{item.Y-3}' fill='{item.Color}'>{Escape(item.Label.Length>13?item.Label[..11]+"…":item.Label)}</text>"+
                    $"<text x='{item.X}' y='{item.Y+13}' fill='#18374B'>{f.FlowM3S*3600000:N1} l/h</text>");
            }
            svg.Append("</g>");
        }
        return svg.Append("</g></svg>").ToString();
    }
}
