namespace LoopForge.Core;

// Display geometry, in metres. No capacity, loss or product dimensions are inferred from a symbol.
public enum EquipmentKind { HeatSource, Circulator, ControlValve, Manifold, Radiator, FloorCircuit }
public record SymbolPart(string Name,double X,double Y,double Z,double WidthM,double DepthM,double HeightM,bool Round=false);
public record SymbolPort(string Key,double X,double Y,double Z,double BoreM,bool Supply,bool Down=false);
public record EquipmentSymbol(EquipmentKind Kind,SymbolPart[] Parts,SymbolPort[] Ports,Segment[]? Loop=null)
{
    public string TypeId=>"LF-G1-"+Kind;
    public const double PadM=.01;
    public void Validate()
    {
        if(Ports.Length<2||Ports.DistinctBy(p=>(p.Key,p.Supply,p.Down)).Count()!=Ports.Length||
            Ports.Any(p=>string.IsNullOrWhiteSpace(p.Key)||!Validation.Positive(p.BoreM)||!double.IsFinite(p.X+p.Y+p.Z))||
            Parts.Any(s=>!double.IsFinite(s.X+s.Y+s.Z)||!Validation.Positive(s.WidthM)||
                !Validation.Positive(s.DepthM)||!Validation.Positive(s.HeightM)||s.Round&&s.WidthM!=s.DepthM))
            throw new InvalidDataException("Invalid generic equipment geometry.");
        foreach(var (a,i) in Ports.Select((port,index)=>(port,index)))
        foreach(var b in Ports.Skip(i+1))
            if(a.Down==b.Down&&Math.Abs(a.Z-b.Z)<PadM&&
                BuildingGeometry.Distance(new(a.X,a.Y),new(b.X,b.Y))<=(a.BoreM+b.BoreM)/2)
                throw new InvalidDataException("Overlapping connector faces.");
    }
}

public static class GenericEquipment
{
    static EquipmentSymbol Check(EquipmentSymbol symbol){symbol.Validate();return symbol;}

    public static EquipmentSymbol Radiator(string key,double w,double d,double h,double bore)
    {
        if(bore>=d||bore>=w/2)throw new InvalidDataException("Radiator ports exceed the supplied envelope.");
        var parts=new List<SymbolPart>{new("panel",0,d*.09,0,w,d*.82,h)};
        int n=(int)Math.Clamp(Math.Round(w/.05),4,48);
        for(int i=0;i<n;i++)parts.Add(new("rib",w*((i+.5)/n-.5),-d*.41,h*.05,w*.62/n,d*.18,h*.9));
        return Check(new(EquipmentKind.Radiator,[..parts],[new(key,-w/4,0,h,bore,true),new(key,w/4,0,h,bore,false)]));
    }

    public static EquipmentSymbol Manifold((string Id,double Bore)[] feeds)
    {
        double w=Math.Max(.4,feeds.Length*.16);
        var ports=new List<SymbolPort>();
        var parts=new List<SymbolPart>{new("rail",0,0,.06,w,.045,.18)};
        foreach(int sign in new[]{-1,1})
        {
            parts.Add(new("collector",0,sign*.044,.18,w,.048,.08));
            for(int i=0;i<feeds.Length;i++)
            {
                var (id,bore)=feeds[i];
                if(bore>=.048)throw new InvalidDataException("Header bore exceeds the schematic collector.");
                double x=w*((i+.5)/feeds.Length-.5);
                parts.Add(new("tap",x,sign*.044,.26,.048,.048,.04,true));
                ports.Add(new(id,x,sign*.044,.30,bore,sign==1));
            }
        }
        return Check(new(EquipmentKind.Manifold,[..parts],[..ports]));
    }

    public static (EquipmentSymbol Source,EquipmentSymbol Pump,double PumpY,double PumpZ) Plant(
        (string Id,double Bore)[] feeds,double feedBore)
    {
        if(feeds.Length==0||feeds.Any(f=>f.Bore>=.065)||feedBore>=.065)
            throw new InvalidDataException("Supply or return bore exceeds the generic connection.");
        double w=Math.Max(.60,feeds.Length*.16);
        double X(int i)=>w*((i+.5)/feeds.Length-.5);
        var source=Check(new(EquipmentKind.HeatSource,[
            new("base",0,0,0,w*.9,.38,.07),new("cabinet",0,.015,.07,w,.41,.83),
            new("door",0,-.205,.11,.92*w,.03,.69),new("display",0,-.229,.66,.36*w,.018,.085)],
            [new("pump",0,.10,.9,feedBore,true),..feeds.Select((f,i)=>new SymbolPort(f.Id,X(i),-.10,.9,f.Bore,false))]));
        var pump=Check(new(EquipmentKind.Circulator,[
            new("flange",0,0,0,.14,.14,.02,true),new("rotor",0,0,.02,.19,.19,.13,true),
            new("drive",0,-.091,.045,.10,.045,.075),new("outlet",0,0,.15,w,.10,.06)],
            [new("plant",0,0,0,feedBore,true,true),..feeds.Select((f,i)=>new SymbolPort(f.Id,X(i),0,.21,f.Bore,true))]));
        return (source,pump,.10,.90+2*EquipmentSymbol.PadM);
    }

    public static EquipmentSymbol Valve(string id,double bore)
    {
        double d=Math.Max(.044,bore*1.12);
        return Check(new(EquipmentKind.ControlValve,[
            new("union",0,0,0,d,d,.02,true),new("valve",0,0,.02,d*.95,d*.95,.055,true),
            new("stem",0,d*.48,.032,d*.48,d*.40,.03),new("cap",0,d*.8,.02,d*.86,d*.34,.055),
            new("union",0,0,.075,d,d,.02,true)],
            [new(id,0,0,0,bore,true,true),new(id,0,0,.095,bore,true)]));
    }

    // The local path uses the plan convention. Revit mirrors Y exactly once.
    public static EquipmentSymbol Circuit(string id,Segment[] path,double bore)
    {
        if(path.Length==0 || path.Zip(path.Skip(1)).Any(p=>p.First.End!=p.Second.Start)||
            path.Any(s=>s.RadiusM<0 || !double.IsFinite(s.Start.X+s.Start.Y+s.End.X+s.End.Y+s.RadiusM)||
                s.Start==s.End || s.RadiusM>0 && (BuildingGeometry.Distance(s.At(0),s.Start)>1e-8||BuildingGeometry.Distance(s.At(1),s.End)>1e-8)))
            throw new InvalidDataException("Discontinuous or invalid floor circuit.");
        var origin=path[0].Start;
        Point Local(Point p)=>new(p.X-origin.X,p.Y-origin.Y);
        var end=Local(path[^1].End);
        return Check(new(EquipmentKind.FloorCircuit,[],[new(id,0,0,0,bore,true,true),new(id,end.X,-end.Y,0,bore,false,true)],
            path.Select(s=>s with {Start=Local(s.Start),End=Local(s.End),Centre=s.Centre==null?null:Local(s.Centre)}).ToArray()));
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
    public static EquipmentSymbol[] Gallery()
    {
        var plant=Plant([("main",.02)],.02);
        var path=new List<Segment>();
        for(int i=0;i<6;i++)
        {
            double y=i*.15,x=i%2==0?1:0;
            path.Add(new(new(1-x,y),new(x,y),0,false));
            if(i<5)path.Add(new(new(x,y),new(x,(i+1)*.15),.075,x==1));
        }
        return [Radiator("r",1,.11,.6,.02),Valve("v",.02),plant.Pump,plant.Source,
            Manifold([("main",.02),("a",.012),("b",.012),("c",.012)]),Circuit("f",[..path],.012)];
    }
}
