namespace LoopForge.Core;

// Display geometry, in metres. No capacity, loss or product dimensions are inferred from a symbol.
public enum EquipmentKind { HeatSource, Circulator, ControlValve, Manifold, Radiator, FloorCircuit }
public enum PartAxis { Z, X, Y }
public enum PortNormal { Up, Down, Left, Right }
public record SymbolPart(string Name,double X,double Y,double Z,double WidthM,double DepthM,double HeightM,
    bool Round=false,PartAxis Axis=PartAxis.Z,string Paint="DDE5E8");
public record SymbolPort(string Key,double X,double Y,double Z,double BoreM,bool Supply,PortNormal Normal=PortNormal.Up)
{
    public bool Down=>Normal==PortNormal.Down;
    public int Nx=>Normal==PortNormal.Left?-1:Normal==PortNormal.Right?1:0;
    public int Nz=>Normal==PortNormal.Up?1:Down?-1:0;
    public double FaceX=>X+Nx*EquipmentSymbol.PadM;
    public double FaceZ=>Z+Nz*EquipmentSymbol.PadM;
}
public record EquipmentSymbol(EquipmentKind Kind,SymbolPart[] Parts,SymbolPort[] Ports,Segment[]? Loop=null)
{
    public string TypeId=>"LF-G2-"+Kind;
    public double? OutsideM {get;init;}
    // Generated type properties. Placement IDs and manufacturer evidence stay outside the symbol.
    public Dictionary<string,double> DimensionsM {get;init;}=[];
    public Dictionary<string,string> Options {get;init;}=[];
    public const double PadM=.01;
    public void Validate()
    {
        if(DimensionsM.Values.Any(x=>!double.IsFinite(x)||x<0)||Ports.Length<2||Ports.DistinctBy(p=>(p.Key,p.Supply,p.Normal)).Count()!=Ports.Length||
            Ports.Any(p=>string.IsNullOrWhiteSpace(p.Key)||!Enum.IsDefined(p.Normal)||!Validation.Positive(p.BoreM)||!double.IsFinite(p.X+p.Y+p.Z))||
            Parts.Any(s=>!double.IsFinite(s.X+s.Y+s.Z)||!Validation.Positive(s.WidthM)||
                !Validation.Positive(s.DepthM)||!Validation.Positive(s.HeightM)||!Enum.IsDefined(s.Axis)||s.Round&&(s.Axis switch {
                    PartAxis.X=>s.DepthM!=s.HeightM,PartAxis.Y=>s.WidthM!=s.HeightM,_=>s.WidthM!=s.DepthM})))
            throw new InvalidDataException("Invalid generic equipment geometry.");
        foreach(var (a,i) in Ports.Select((port,index)=>(port,index)))
        foreach(var b in Ports.Skip(i+1))
            if(a.Normal==b.Normal&&Math.Abs(a.Nx*(a.X-b.X)+a.Nz*(a.Z-b.Z))<PadM&&
                BuildingGeometry.Distance(new(a.Nx==0?a.X:a.Z,a.Y),new(b.Nx==0?b.X:b.Z,b.Y))<=(a.BoreM+b.BoreM)/2)
                throw new InvalidDataException("Overlapping connector faces.");
    }
}

public static partial class GenericEquipment
{
    static EquipmentSymbol Check(EquipmentSymbol symbol){symbol.Validate();return symbol;}

    public static EquipmentSymbol Radiator(string key,double w,double d,double h,double bore,RadiatorPorts? connection=null)
    {
        connection??=new();
        var ports=connection.Locate(key,w,d,h,bore);
        var parts=new List<SymbolPart>{new("panel",0,0,0,w,d,h-.001,false,PartAxis.Z,"D6E0E5")};
        if(!connection.Smooth)
        {
            parts[0]=new("panel",0,d*.09,0,w,d*.82,h-.001);
            int n=(int)Math.Clamp(Math.Round(w/.033),4,100);
            for(int i=0;i<n;i++)parts.Add(new("rib",w*((i+.5)/n-.5),-d*.41,h*.032,w*.69/n,d*.18,h*.936,false,PartAxis.Z,"F3F6F7"));
        }
        int slots=(int)Math.Clamp(Math.Round(w/.018),4,120);
        for(int i=0;i<slots;i++)parts.Add(new("vent",w*((i+.5)/slots-.5),0,h-.001,w*.49/slots,d*.59,.001,false,PartAxis.Z,"647987"));
        bool side=ports[0].Nx!=0;
        return Check(new(EquipmentKind.Radiator,[..parts],ports){
            DimensionsM=new(){
                ["Width"]=w,["Depth"]=d,["Height"]=h,["Lift"]=connection.LiftM,["Bore"]=bore,
                ["BackToAxis"]=d/2-ports[0].Y,
                ["PortCentres"]=side?ports[0].Z-ports[1].Z:ports[1].X-ports[0].X,
                ["EdgeToAxis"]=side?ports[1].Z:w/2-Math.Max(Math.Abs(ports[0].X),Math.Abs(ports[1].X))},
            Options=new(){["PortLayout"]=connection.End.ToString(),["SupplyFirst"]=ports[0].Supply.ToString(),
                ["PanelFace"]=connection.Smooth?"Smooth":"Profiled"}});
    }

    // The local path uses the plan convention. Revit mirrors Y exactly once.
    public static EquipmentSymbol Circuit(string id,Segment[] path,double bore,double outside=.016,double? pitch=null,double? depth=null)
    {
        if(!Validation.Positive(outside)||outside<=bore||path.Length==0 || path.Zip(path.Skip(1)).Any(p=>p.First.End!=p.Second.Start)||
            path.Any(s=>s.RadiusM<0 || !double.IsFinite(s.Start.X+s.Start.Y+s.End.X+s.End.Y+s.RadiusM)||
                s.Start==s.End || s.RadiusM>0 && (BuildingGeometry.Distance(s.At(0),s.Start)>1e-8||BuildingGeometry.Distance(s.At(1),s.End)>1e-8)))
            throw new InvalidDataException("Discontinuous or invalid floor circuit.");
        var origin=path[0].Start;
        Point Local(Point p)=>new(p.X-origin.X,p.Y-origin.Y);
        var end=Local(path[^1].End);
        var sizes=new Dictionary<string,double>{["Bore"]=bore,["OutsideDiameter"]=outside,
            ["Wall"]=(outside-bore)/2,["FieldLength"]=path.Sum(s=>s.ArcLength())};
        if(pitch.HasValue)sizes["Pitch"]=pitch.Value;
        if(depth.HasValue)sizes["LeadDepth"]=depth.Value;
        return Check(new(EquipmentKind.FloorCircuit,[],[new(id,0,0,0,bore,true,PortNormal.Down),new(id,end.X,-end.Y,0,bore,false,PortNormal.Down)],
            path.Select(s=>s with {Start=Local(s.Start),End=Local(s.End),Centre=s.Centre==null?null:Local(s.Centre)}).ToArray()){OutsideM=outside,DimensionsM=sizes});
    }

    // GEO-004. Plan coordinates and elevation relative to the coil, in metres.
    public static IEnumerable<(Point Plan,double Z)> Feed(FloorRun run,bool supply,double depthM)
    {
        var route=supply?run.Supply:run.Return;
        var tip=supply?run.Coil.Segments[0].Start:run.Coil.Segments[^1].End;
        if(!double.IsFinite(depthM)||depthM<=EquipmentSymbol.PadM||route.Length==0||route[^1]!=tip)
            throw new InvalidDataException("Floor feed misses its connector or does not clear the pad.");
        return route.Select(p=>(p,-depthM));
    }

    // Illustration only. These symbols never populate a project or a catalogue.
    public static EquipmentSymbol[] Gallery(EquipmentSizes? profile=null,RadiatorPorts? radiator=null,
        double pitch=.15,int lanes=6,double? feed=null,CoilPattern pattern=CoilPattern.Meander)
    {
        var sizes=profile??new();
        sizes.Validate();
        double primary=feed??.025,secondary=feed??.015;
        var plant=Plant([("main",primary)],primary,sizes);
        var path=new List<Segment>();
        if(pitch is not (>=.12 and <=.35)||lanes is <2 or >100)throw new InvalidDataException("Raster und Bahnen prüfen.");
        for(int i=0;i<lanes;i++)
        {
            double y=i*pitch,x=i%2==0?1:0;
            path.Add(new(new(1-x,y),new(x,y),0,false));
            if(i<lanes-1)path.Add(new(new(x,y),new(x,(i+1)*pitch),pitch/2,x==1));
        }
        var sample=pattern==CoilPattern.Meander?path.ToArray():
            CoilPatterns.Lattice(pattern,10.5*pitch,10.5*pitch,pitch/2,pitch,false)
            ??throw new InvalidDataException("Musterfläche zu klein.");
        var taps=Enumerable.Range(1,sizes.FloorHeader.Outlets??6).Select(i=>("HK"+i,sizes.Coil.Bore()));
        var panel=sizes.Radiator;
        return [Radiator("r",panel.WidthM,panel.DepthM,panel.HeightM,secondary,radiator??panel.Ports),Valve("v",secondary,sizes.Valve),plant.Pump,plant.Source,
            Manifold([("main",primary),..taps],sizes.FloorHeader),Circuit("f",sample,sizes.Coil.Bore(),sizes.Coil.OuterM,pitch)];
    }
}
