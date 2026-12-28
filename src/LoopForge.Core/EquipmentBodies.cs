namespace LoopForge.Core;

// BIM-G2. Decorative solids are schematic. Connector pad ends are the mating datum.
// Local X runs along the distributor, -Y faces the user and Z points upward.
public static partial class GenericEquipment
{
    const string Iron="30393F",Rubber="182328",Steel="A3B1B9",Brass="DDA449",Highlight="F3C46F",
        Red="D44433",White="EDF2F3",Green="009987",Glass="B6DCE5";

    sealed class Body
    {
        public readonly List<SymbolPart> Parts=[];
        public void Box(string name,double x,double y,double z,double w,double d,double h,string coat)=>
            Parts.Add(new(name,x,y,z,w,d,h,false,PartAxis.Z,coat));
        public void Z(string name,double x,double y,double bottom,double diameter,double length,string coat)=>
            Parts.Add(new(name,x,y,bottom,diameter,diameter,length,true,PartAxis.Z,coat));
        public void X(string name,double x,double y,double z,double diameter,double length,string coat)=>
            Parts.Add(new(name,x,y,z-diameter/2,length,diameter,diameter,true,PartAxis.X,coat));
        public void Y(string name,double x,double y,double z,double diameter,double length,string coat)=>
            Parts.Add(new(name,x,y,z-diameter/2,diameter,length,diameter,true,PartAxis.Y,coat));
    }

    public static EquipmentSymbol Manifold((string Id,double Bore)[] feeds,HeaderSize? size=null)
    {
        var h=size??new();
        h.Validate();
        // The header's first pair is always the primary connection, never a branch.
        int n=h.Outlets??feeds.Length-1;
        if(feeds.Length<2||n<feeds.Length-1||n>60||feeds.DistinctBy(f=>f.Id).Count()!=feeds.Length ||
            feeds[0].Bore>=h.DiameterM||feeds.Skip(1).Any(f=>f.Bore>=Math.Min(.031,h.PitchM)))
            throw new InvalidDataException("Verteiler · Anschlusszahl, eindeutige Kreise und Durchmesser prüfen.");
        double span=(n-1)*h.PitchM,length=span+2*h.EndsM,d=h.DiameterM,sign=h.FeedRight?-1:1;
        var body=new Body();
        var ports=new List<SymbolPort>();
        double mount=h.StaggerM/2+d*.8;
        foreach(double x in new[]{-length*.35,length*.35})
        {
            body.Box("bracket",x,mount,h.BaseM-.018,.018,.006,h.BanksM+.036,Steel);
            foreach(bool top in new[]{false,true})
            {
                double offset=top?h.StaggerM/2:-h.StaggerM/2;
                double z=h.BaseM+(top?h.BanksM:0);
                body.Box("support",x,(offset+mount)/2,z-.009,.018,mount-offset,.018,Steel);
                body.X("strap",x,offset,z,d+.006,.013,Steel);
                body.Y("fastener",x,offset-d*.58,z,.009,.006,Iron);
            }
        }
        foreach(bool hot in new[]{true,false})
        {
            bool upper=hot!=h.SupplyBelow;
            double y=(upper?1:-1)*h.StaggerM/2,z=h.BaseM+(upper?h.BanksM:0);
            body.X("collector",0,y,z,d,length,Brass);
            body.X("union",-sign*(length/2-.009),y,z,d+.006,.018,Highlight);
            body.X("cap",sign*(length/2-.008),y,z,d+.003,.016,Brass);
            ports.Add(new(feeds[0].Id,-sign*length/2,y,z,feeds[0].Bore,hot,
                h.FeedRight?PortNormal.Right:PortNormal.Left));
            if(h.Drains)
            {
                double x=sign*(length/2-.013);
                body.Z("vent",x,y,z,.017,d/2+.033,Highlight);
                body.Z("vent cap",x,y,z+d/2+.033,.012,.006,Red);
                body.Z("drain",x,y,z-d/2-.043,.016,d/2+.043,Brass);
                body.Box("lever",x+sign*.012,y,z-d/2-.024,.04,.011,.006,Iron);
            }
            for(int i=0;i<n;i++)
            {
                double x=sign*(i*h.PitchM-span/2),top=z+d/2,baseZ=z-d/2-.018;
                bool used=i+1<feeds.Length;
                double union=used?Math.Max(.024,feeds[i+1].Bore+.004):.024;
                body.Z("branch",x,y,baseZ,union,d/2+.018,Brass);
                body.Z("nut",x,y,baseZ+.009,union+.005,.008,Highlight);
                for(int line=0;line<3;line++)
                    body.Z("thread",x,y,baseZ+.001+line*.0025,union+.0015,.0012,Highlight);
                if(!used)
                {
                    body.Z("blank",x,y,baseZ-.006,.028,.008,Steel);
                    continue;
                }
                ports.Add(new(feeds[i+1].Id,x,y,baseZ,feeds[i+1].Bore,hot,PortNormal.Down));
                body.Z("bonnet",x,y,top-.004,.029,.012,hot?Red:Steel);
                if(hot&&h.Meters)
                {
                    body.Z("collar",x,y,top+.006,.031,.013,Red);
                    body.Z("meter",x,y,top+.019,.015,.047,Glass);
                    body.Z("scale",x,y,top+.055,.0156,.002,Red);
                    body.Box("indicator",x,y-.0076,top+.024,.002,.0015,.031,Iron);
                    for(int t=0;t<5;t++)body.Box("mark",x+.002,y-.0075,top+.026+t*.006,.006,.0014,.0011,Iron);
                }
                else
                {
                    body.Z("cap",x,y,top+.006,.031,.024,hot?Red:White);
                    body.Z("crown",x,y,top+.030,.026,.004,hot?Red:White);
                }
            }
        }
        return Check(new(EquipmentKind.Manifold,[..body.Parts],[..ports]){
            DimensionsM=new(){["RailLength"]=length,["RailDiameter"]=d,["RailCentres"]=h.BanksM,
                ["Stagger"]=h.StaggerM,["Pitch"]=h.PitchM,["EndMargin"]=h.EndsM,["LowerAxis"]=h.BaseM,
                ["FeedBore"]=feeds[0].Bore,["BranchBore"]=feeds[1].Bore},
            Options=new(){["Pairs"]=n.ToString(),["ConnectedPairs"]=(feeds.Length-1).ToString(),
                ["FeedSide"]=h.FeedRight?"Right":"Left",["SupplyRail"]=h.SupplyBelow?"Lower":"Upper",
                ["Meters"]=h.Meters.ToString(),["Drains"]=h.Drains.ToString()}});
    }

    public static (EquipmentSymbol Source,EquipmentSymbol Pump,double PumpY,double PumpZ) Plant(
        (string Id,double Bore)[] feeds,double feedBore,EquipmentSizes? profile=null)
    {
        var sizes=profile??new();
        sizes.Validate();
        var p=sizes.Pump;var cabinet=sizes.Cabinet;
        double w=cabinet.WidthM,d=cabinet.DepthM,h=cabinet.HeightM,y=cabinet.CentresM/2;
        double step=Math.Max(.06,Math.Max(sizes.Valve.BodyM*1.13,sizes.Valve.HeadM)+.01),span=(feeds.Length-1)*step;
        if(feeds.Length==0||feeds.DistinctBy(f=>f.Id).Count()!=feeds.Length||
            feeds.Any(f=>f.Bore>=p.UnionM)||feedBore>=p.UnionM||span+step>w||
            feeds.Length>1&&sizes.Valve.HeadM>=step)
            throw new InvalidDataException("Erzeuger und Pumpe · Platz für Abgänge, Ventile und Verschraubungen prüfen.");
        double X(int i)=>i*step-span/2;
        var source=new Body();
        source.Box("cabinet",0,d*.016,0,w,d*.968,h,White);
        source.Box("door",0,-d*.484,h*.035,.975*w,d*.032,h*.947,"DBE3E6");
        if(cabinet.Display)source.Box("display",0,-d*.502,h*.21,.48*w,.004,h*.104,Iron);
        var plant=Check(new(EquipmentKind.HeatSource,[..source.Parts],
            [new("pump",0,y,h,feedBore,true),..feeds.Select((f,i)=>new SymbolPort(f.Id,X(i),-y,h,f.Bore,false))]){
                DimensionsM=new(){["Width"]=w,["Height"]=h,["Depth"]=d,["RowCentres"]=cabinet.CentresM,
                    ["Lift"]=cabinet.BaseM,["Bore"]=feedBore},Options=new(){["Display"]=cabinet.Display.ToString()}});

        var body=new Body();
        double l=p.LengthM-2*EquipmentSymbol.PadM,m=p.MotorM,v=l/2,u=p.UnionM,front=p.Rear?1:-1;
        body.Z("casting",0,0,0,u*.81,l,Iron);
        foreach(bool upper in new[]{false,true})
        {
            // Leave a 1 mm lip of the connector pad beyond the last thread.
            double extension=upper&&feeds.Length>1?0:EquipmentSymbol.PadM-.001;
            double b=upper?l+extension-.016:-extension;
            body.Z("union",0,0,b,u,.016,Iron);
            for(int i=0;i<5;i++)body.Z("thread",0,0,b+.001+i*.003,u+.003,.0016,Rubber);
            body.Z("shoulder",0,0,upper?v+m*.26:b+.016,u*.90,Math.Max(.005,v+extension-m*.26-.016),Iron);
        }
        // The front housing is normal to the impeller shaft.
        double a=p.ProjectionM;
        body.Y("volute",0,0,v,m,.58*a,Iron);
        body.Y("gasket",0,front*.235*a,v,m*1.04,.06*a,Rubber);
        body.Y("motor",0,front*.4*a,v,m*.99,.28*a,Green);
        body.Y("rotor",0,front*.66*a,v,m*.89,.28*a,Iron);
        foreach(int i in new[]{-1,1})
        foreach(int j in new[]{-1,1})
        {
            double x=i*.328*m,z=v+j*.337*m;
            body.Y("lug",x,front*.39*a,z,.19*m,.29*a,Green);
            body.Y("bolt",x,front*.55*a,z,.115*m,.04*a,Steel);
            body.Y("socket",x,front*.575*a,z,.062*m,.012*a,Rubber);
        }
        body.Box("electronics",0,front*.815*a,v-.63*m,m*.78,.24*a,1.26*m,"555F67");
        body.Box("bezel",0,front*.941*a,v-.585*m,m*.707,.017*a,1.02*m,Rubber);
        if(p.Display)
        {
            body.Box("screen",0,front*.955*a,v-.04*m,.56*m,.015*a,.36*m,"253E49");
            body.Box("line",0,front*.965*a,v+.22*m,.43*m,.006*a,.025*m,Green);
        }
        body.Y("dial",.095*m,front*.97*a,v-.31*m,.322*m,.06*a,Green);
        for(int i=0;i<16;i++)
        {
            double angle=i*Math.PI/8;
            body.Y("grip",(.095+.16*Math.Cos(angle))*m,front*.97*a,
                v+(-.31+.16*Math.Sin(angle))*m,.023*m,.058*a,"008776");
        }
        body.Y("button",-.21*m,front*.96*a,v-.31*m,.108*m,.033*a,Steel);
        body.Box("cable",-m*.37,front*.66*a,v-m*.49,m*.19,a*.21,m*.32,Rubber);
        if(feeds.Length>1)body.X("branch adapter",0,0,l-.012,.028,span+step,Iron);
        var pump=Check(new(EquipmentKind.Circulator,[..body.Parts],
            [new("plant",0,0,0,feedBore,true,PortNormal.Down),..feeds.Select((f,i)=>new SymbolPort(f.Id,X(i),0,l,f.Bore,true))]){
                DimensionsM=new(){["FaceToFace"]=p.LengthM,["UnionDiameter"]=u,["MotorDiameter"]=m,
                    ["Projection"]=a,["Bore"]=feedBore},
                Options=new(){["Controls"]=p.Rear?"Rear":"Front",["Display"]=p.Display.ToString()}});
        return (plant,pump,y,h+2*EquipmentSymbol.PadM);
    }

    public static EquipmentSymbol Valve(string id,double bore,ValveSize? size=null,bool descending=false)
    {
        var v=size??new();
        v.Validate();
        if(bore>=v.BodyM)throw new InvalidDataException("Ventilkörper zu klein für den Anschluss.");
        double length=v.LengthM-2*EquipmentSymbol.PadM,side=v.Rear?1:-1;
        var body=new Body();
        body.Z("valve",0,0,0,v.BodyM*.94,length,Brass);
        foreach(double z in new[]{0,length*.77})body.Z("union",0,0,z,v.BodyM*1.13,length*.23,Highlight);
        body.Y("stem",0,side*v.ProjectionM*.38,length/2,v.BodyM*.66,v.ProjectionM*.76,Brass);
        body.Y("head",0,side*v.ProjectionM*.81,length/2,v.HeadM,v.ProjectionM*.38,White);
        body.Y("index",0,side*v.ProjectionM,length/2,v.HeadM*.63,.002,Red);
        var lower=new SymbolPort(id,0,0,0,bore,true,PortNormal.Down);
        var upper=new SymbolPort(id,0,0,length,bore,true);
        return Check(new(EquipmentKind.ControlValve,[..body.Parts],descending?[upper,lower]:[lower,upper]){
            DimensionsM=new(){["FaceToFace"]=v.LengthM,["BodyDiameter"]=v.BodyM,
                ["HeadDiameter"]=v.HeadM,["Projection"]=v.ProjectionM,["Bore"]=bore},
            Options=new(){["Controls"]=v.Rear?"Rear":"Front",["Inlet"]=descending?"Top":"Bottom"}});
    }
}
