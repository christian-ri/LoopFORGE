namespace LoopForge.Core;

// BIM-G2. All lengths are SI. Examples and ranges are for the generic renderer only.
// The layout, circuit and hydraulic inputs remain the authority for actual networks.
public enum RadiatorEnd { BottomRight, BottomLeft, BottomCentre, Left, Right, Top }
public record RadiatorPorts(RadiatorEnd End=RadiatorEnd.BottomRight,double? CentresM=null,
    double? EdgeM=null,double? BackM=null,bool Reverse=false,double LiftM=.1,bool Smooth=false)
{
    public SymbolPort[] Locate(string id,double width,double depth,double height,double bore)
    {
        bool side=End is RadiatorEnd.Left or RadiatorEnd.Right;
        double spacing=CentresM??(side?height-.05:End==RadiatorEnd.Top?width/2:.05);
        double edge=EdgeM??(side?(height-spacing)/2:.05);
        double back=BackM??depth/2;
        double x=End switch {
            RadiatorEnd.BottomLeft=>-width/2+edge,
            RadiatorEnd.BottomRight=>width/2-edge-spacing,
            RadiatorEnd.Left=>-width/2,RadiatorEnd.Right=>width/2,_=>-spacing/2};
        double z=side?edge+spacing:End==RadiatorEnd.Top?height:0;
        var normal=End switch{RadiatorEnd.Left=>PortNormal.Left,RadiatorEnd.Right=>PortNormal.Right,
            RadiatorEnd.Top=>PortNormal.Up,_=>PortNormal.Down};
        if(!Enum.IsDefined(End)||!Validation.Positive(width)||!Validation.Positive(height)||!Validation.Positive(depth)||
            !Validation.Positive(bore)||!double.IsFinite(spacing+edge+back+LiftM)||LiftM<0||
            spacing<=bore||Math.Min(back,depth-back)<bore/2||edge<0||
            (side?Math.Min(edge,height-z):Math.Min(x+width/2,width/2-x-spacing))<bore/2)
            throw new InvalidDataException("Heizkörper · Anschlussabstände, Lage und Rohrdurchmesser prüfen.");
        double y=depth/2-back;
        return [new(id,x,y,z,bore,!Reverse,normal),new(id,side?x:x+spacing,y,side?edge:z,bore,Reverse,normal)];
    }
}

public record RadiatorSize(double WidthM=1,double HeightM=.6,double DepthM=.102)
{
    public RadiatorPorts Ports {get;init;}=new();
}
public record PumpSize(double LengthM=.180,double UnionM=.048,double MotorM=.088,
    double ProjectionM=.112,bool Rear=false,bool Display=true);
public record HeaderSize(int? Outlets=null,double PitchM=.05,double BanksM=.195,double StaggerM=.045,
    double DiameterM=.038,double EndsM=.05,double BaseM=.31,bool FeedRight=false,
    bool SupplyBelow=false,bool Meters=true,bool Drains=true)
{
    internal void Validate()
    {
        if(Outlets is <1 or >60 || PitchM is not (>=.04 and <=.2)||BanksM is not (>=.15 and <=.8)||
            StaggerM is not (>=.02 and <=.25)||DiameterM is not (>=.03 and <=.1)||
            EndsM is not (>=.035 and <=.3)||BaseM is not (>=.1 and <=3)||
            StaggerM<DiameterM/2+.016)
            throw new InvalidDataException("Verteiler · Abgänge, Balkenabstand, Versatz und Platz für die Ventile prüfen.");
    }
}
public record ValveSize(double LengthM=.095,double BodyM=.032,double HeadM=.034,double ProjectionM=.048,bool Rear=false)
{
    internal void Validate()
    {
        if(LengthM is not (>=.06 and <=.35)||BodyM is not (>=.018 and <=.1)||
            HeadM is not (>=.016 and <=.1)||HeadM>LengthM-.02||
            ProjectionM is not (>=.025 and <=.25)||ProjectionM<=BodyM/2)
            throw new InvalidDataException("Ventil · Baulänge, Durchmesser und Ausladung prüfen.");
    }
}
public record CabinetSize(double WidthM=.440,double HeightM=.720,double DepthM=.335,
    double CentresM=.15,double BaseM=0,bool Display=true);
public record CoilSize(double OuterM=.016,double WallM=.002)
{
    public double Bore()=>OuterM-2*WallM;
    public void Validate()
    {
        // Existing 40 mm lead grid. Keep clearance between independent lanes.
        if(OuterM is not (>=.010 and <=.025)||WallM is not (>=.001 and <=.005)||Bore()<.006)
            throw new InvalidDataException("Rohr prüfen · außen 10–25 mm, Wand 1–5 mm, innen mindestens 6 mm.");
    }
}
public sealed record EquipmentSizes
{
    public RadiatorSize Radiator {get;init;}=new();
    public PumpSize Pump {get;init;}=new();
    public HeaderSize FloorHeader {get;init;}=new();
    public HeaderSize RadiatorHeader {get;init;}=new();
    public ValveSize Valve {get;init;}=new();
    public CabinetSize Cabinet {get;init;}=new();
    public CoilSize Coil {get;init;}=new();

    public void Validate()
    {
        if(Radiator?.Ports==null||Pump==null||FloorHeader==null||RadiatorHeader==null||Valve==null||Cabinet==null||Coil==null)
            throw new InvalidDataException("Bauteilabmessungen fehlen.");
        Coil.Validate();
        if(Radiator.WidthM is not (>=.15 and <=6)||Radiator.HeightM is not (>=.1 and <=3)||
            Radiator.DepthM is not (>=.025 and <=.5))throw new InvalidDataException("Heizkörperabmessungen prüfen.");
        Radiator.Ports.Locate("preview",Radiator.WidthM,Radiator.DepthM,Radiator.HeightM,.015);
        if(Pump.LengthM is not (>=.12 and <=.4)||Pump.UnionM is not (>.025 and <=.11)||
            Pump.MotorM is not (>=.05 and <=.2)||Pump.ProjectionM is not (>=.07 and <=.3)||
            Pump.MotorM> Pump.LengthM-.038)
            throw new InvalidDataException("Pumpe · Baulänge, Motor, Verschraubung und Ausladung prüfen.");
        Valve.Validate();
        if(Cabinet.WidthM is not (>=.25 and <=3)||Cabinet.HeightM is not (>=.3 and <=3)||
            Cabinet.DepthM is not (>=.2 and <=2)||Cabinet.BaseM is not (>=0 and <=5)||
            Cabinet.CentresM is not (>=.06 and <=1.8)||Cabinet.CentresM>Cabinet.DepthM-.06)
            throw new InvalidDataException("Erzeuger · Gehäuse, Achsabstand und Montagehöhe prüfen.");
        foreach(var h in new[]{FloorHeader,RadiatorHeader})
        {
            h.Validate();
            double width=Math.Max(Valve.BodyM*1.13,Valve.HeadM);
            if(h.PitchM<=width||h.StaggerM<h.DiameterM/2+width/2||h.SupplyBelow&&
                h.BaseM<h.DiameterM/2+.018+EquipmentSymbol.PadM+Valve.LengthM)
                throw new InvalidDataException("Verteiler · Raster, Versatz und Montagehöhe für die Ventile prüfen.");
        }
    }
}
