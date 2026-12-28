using System.Text.Json.Serialization;

namespace LoopForge.Core;

public record PlanBox(double X, double Y, double Width, double Height)
{
    public double Area => Width * Height;
    public Point Center => new(X + Width / 2, Y + Height / 2);
    public double Overlap(PlanBox b) =>
        Math.Max(0, Math.Min(X + Width, b.X + b.Width) - Math.Max(X, b.X)) *
        Math.Max(0, Math.Min(Y + Height, b.Y + b.Height) - Math.Max(Y, b.Y));
}
public record PlanFace(Point Start, Point End, double OpeningAreaM2, string Opening);
public record RoomPartition(string A, string B, double LengthM);
public record ReferencedRoomLoad(double Watts,string Reference);
public record RoomLoadInputs(double? BridgeWK=null, double? PickupW=null, string Reference="", RoomAirFlows? Air = null)
{
    public void Validate(string room)
    {
        static bool Invalid(double x) => !double.IsFinite(x) || x < 0;
        if (string.IsNullOrWhiteSpace(Reference) || BridgeWK is double bridge && Invalid(bridge) || PickupW is double pickup && Invalid(pickup) ||
            Air is {} a && (Invalid(a.UnrecoveredM3H) || Invalid(a.BalancedM3H) ||
                            Invalid(a.RecoveryPercent) || a.RecoveryPercent > 100))
            throw new InvalidDataException($"„{room}“ · Quelle, nichtnegative Heizlastansätze und Wärmerückgewinnung von 0 bis 100 % prüfen.");
    }
}

public record RoomAirFlows(double UnrecoveredM3H, double BalancedM3H, double RecoveryPercent)
{
    [JsonIgnore]
    public double EffectiveM3H => UnrecoveredM3H + BalancedM3H * (1 - RecoveryPercent / 100);
}

public record PitchSelection(double PitchM,FieldUse Use);
public record FloorSystemLink(string Supplier,string Digest,string Assembly,double CoverM2KW,PitchSelection[] Pitches)
{
    [JsonIgnore] public SurfaceCharacteristic[]? Bound {get;init;}
}

public record FloorRoom(string Id, string Name, PlanBox[] Outline, PlanBox[] HeatingAreas, PlanFace[] Exterior,
    double SetpointC, double HeightM, double AirChangesPerHour, string Finish, double FinishM2KW,
    double SurfaceLimitC, Point Access)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RoomLoadInputs? LoadInputs { get; init; }

    // Shared sketch assumptions. These fields are never supplied as measured IFC data.
    public static FloorRoom Sketch(string id,string name,Point[] loop,double heightM,bool linked)
    {
        var panels=RoomContour.Panels(loop);
        return new(id,name,panels,panels,[],20,heightM,.5,"Fliese",.015,29,loop[0])
            {InheritStoreyHeight=linked,Contour=loop};
    }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? RoomTypeId {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UnheatedBoundary? Below { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UnheatedBoundary? Above { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Point[]? Contour { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool InheritStoreyHeight { get; init; }
    [JsonIgnore]
    public double FloorAreaM2 => Contour is {} loop ? RoomContour.Area(loop) : Outline.Sum(b=>b.Area);
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ModelElement { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ModelRevision { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReferencedRoomLoad? ExternalLoad { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RoomHeating? Heating { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SurfaceCharacteristic[]? SurfaceCharacteristics { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FloorSystemLink? FloorSystem {get;init;}
    [JsonIgnore] public SurfaceCharacteristic[]? EffectiveCurves=>FloorSystem==null?SurfaceCharacteristics:
        FloorSystem.Bound==null?null:SurfaceCharacteristics==null?FloorSystem.Bound:[..FloorSystem.Bound,..SurfaceCharacteristics];
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FloorExchange? Exchange {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllowApproximateEnvelope { get; init; }
}
public record Layer(string Name, double ThicknessM, double ConductivityWMK);
public record AssemblyInput(string Name, double BoundaryM2KW, Layer[] Layers)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ReviewedUWm2K { get; init; }
    // LOAD-001: a reviewed whole-assembly value already includes its boundary resistances.
    public double Resistance => ReviewedUWm2K is double u ? 1/u : BoundaryM2KW + Layers.Sum(layer => layer.ThicknessM / layer.ConductivityWMK);
}
public enum CircuitObjective { Shortest, LowPressure, MaximumOutput }
public record InstallationLimits(int OutletPairs,double MinLeadDepthM,double MaxLeadDepthM,
    double[] FixingPitchesM,string Evidence)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public double? CoilBendRadiusM {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public double? PanelClearanceM {get;init;}

    public void Validate(double depthM,double outsideM=BuildingFloor.PanelOuterDiameterM)
    {
        if(OutletPairs is <1 or >60 || !Validation.Positive(MinLeadDepthM)||!Validation.Positive(MaxLeadDepthM)||
            !double.IsFinite(depthM)||depthM<MinLeadDepthM||depthM>MaxLeadDepthM||
            FixingPitchesM is not {Length:>0} || FixingPitchesM.Any(p=>p is not (>=.12 and <=.35)) ||
            CoilBendRadiusM is double r&&(!Validation.Positive(r)||2*r<=outsideM)||
            PanelClearanceM is double gap&&!Validation.Positive(gap)|| string.IsNullOrWhiteSpace(Evidence))
            throw new InvalidDataException("Verteiler, Anbindetiefe, Befestigungsraster, Biegeradius, Randabstand und Quelle prüfen.");
    }
}

public record FloorBuilding(int SchemaVersion, string Name, string Origin, FloorRoom[] Rooms, RoomPartition[] Partitions,
    AssemblyInput Wall, AssemblyInput Roof, AssemblyInput Ground, double OpeningUw, double PartitionU,
    double OutsideC, double GroundC, double FlowC, double ReturnC, Point Manifold, double LeadDepthM,
    double MaxLengthM, double MaxDropKPa, double[] PitchM, Fluid Fluid)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CircuitObjective CircuitObjective { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public EquipmentSizes? Equipment {get;init;}
    [JsonIgnore] public CoilSize CoilSize=>Equipment?.Coil??new();
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public InstallationLimits? Installation {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public ProcedureBInputs? ProcedureB {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public EvidenceMark[]? Evidence {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? InterstoreyU { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ExposedFloorU { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ClimateLocation? Site { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BuildingPlan? Plan { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanUnderlay? Underlay { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BuildingLayout? Layout { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceDocument { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IfcSnapshot? IfcSource {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IfcReviewRevision {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ModelEnvelope? EnvelopeSource { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReviewedModelAssumptions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DistributionProfile? Distribution { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public StoreyLead[]? DistributionLeads {get;init;}
}
public record RoomLoss(double WallW, double OpeningsW, double RoofW, double GroundW, double AdjacentW, double AirW)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ExposedFloorW { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SoilWallW { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double BridgeW { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double PickupW { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double UnheatedW { get; init; }
    public double FreeFloorWM2 {get;init;}
    public LowerContact[] LowerContacts {get;init;}=[];
    [JsonIgnore]
    public double TransmissionW => WallW + OpeningsW + RoofW + GroundW + ExposedFloorW + SoilWallW + BridgeW + UnheatedW;
    public double LoadW => Math.Max(0, TransmissionW + AdjacentW + AirW + PickupW);
}
public record FloorRun(string Id, string Room, PlanBox Panel, Circuit Coil, Point[] Supply, Point[] Return,
    double LengthM, double DesignFlowM3S, double PipeDropPa, double UsefulW, double DownW, double SurfaceC)
{
    public bool CorridorRouted { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool Perimeter {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SurfaceCircuitReport? SurfaceCalculation { get; init; }
}
public record RoomFloor(FloorRoom Input, [property:JsonIgnore] RoomLoss Loss, FloorRun[] Runs, double UnroutedM2)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EnvelopeWarning { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? NetworkLevel {get;init;}
    internal string Header(string key)=>NetworkLevel==null?key:
        BuildingDistribution.GraphKey(BuildingDistribution.Qualified(NetworkLevel,key));

    internal string RadiatorKey(string suffix)
    {
        string local=NetworkLevel==null?Input.Id:Input.Id[BuildingDistribution.Qualified(NetworkLevel,"").Length..];
        return Header(BuildingDistribution.GraphKey(local+"-"+suffix));
    }
    [JsonPropertyName("loss")]
    public RoomLoss? PublishedLoss => EstimateAvailable ? Loss : null;
    // LOAD-003/008: an omitted term is distinct from a sourced zero.
    public bool MissingBridge=>Input.LoadInputs?.BridgeWK==null;
    public bool MissingPickup=>Input.LoadInputs?.PickupW==null;
    public bool EstimateAvailable => EnvelopeWarning==null || Input.ExternalLoad==null;
    public double AreaM2 => Input.FloorAreaM2;
    public double AvailableW => Runs.Sum(c => c.UsefulW);
    public double DesignLoadW => Input.ExternalLoad?.Watts??Loss.LoadW;
    public double ReserveW => AvailableW - RoomDemandW;
    // UFH-009: the loss through the heated floor is carried by the circuit's downward heat, not by room output.
    // Supplied external loads have no breakdown and stay unchanged.
    public double HeatedFloorFraction { get; init; }
    public double? PlannedFloorLossW {get;init;}
    public FloorTransfer[] FromAbove {get;init;}=[];
    public double IncomingAdjustmentW=>Input.ExternalLoad!=null?0:FromAbove.Sum(x=>x.DownwardW-x.ReplacedW);
    public double FloorLossCreditW => Input.ExternalLoad!=null || Input.Heating is {FloorShare:0} ? 0 :
        PlannedFloorLossW??(Math.Max(0,Loss.GroundW+Loss.ExposedFloorW)*HeatedFloorFraction);
    public double RoomDemandW => Math.Max(0,DesignLoadW-FloorLossCreditW-IncomingAdjustmentW);
    public double EmitterTargetW => RoomHeatingDesign.Target(RoomDemandW,Input.Heating);
    public double RadiatorTargetW => EmitterTargetW-FloorCreditedW;
    public double FloorTargetW => EmitterTargetW*(Input.Heating?.FloorShare??1);
    public double FloorCreditedW => Math.Min(FloorTargetW,AvailableW);
    public double RadiatorContributionW => Math.Min(RadiatorTargetW,HeatingResult?.RadiatorAvailableW??0);
    public double CombinedCapacityW => (Input.Heating is {FloorShare:<1}?FloorCreditedW:AvailableW)
        +(HeatingResult?.RadiatorAvailableW??0);
    public double CombinedReserveW => CombinedCapacityW-EmitterTargetW;
    public double DeficitW => Math.Max(0,-CombinedReserveW);
    public double? CoverageFraction => RoomDemandW>0?CombinedCapacityW/RoomDemandW:null;
    public string? RoutingIssue { get; init; }
    public PlanBox[] UnroutedAreas { get; init; }=[];
    public RoomHeatingResult? HeatingResult { get; init; }
}
public record BuildingFloorResult(FloorBuilding Input, RoomFloor[] Rooms, Network? Network, Solution? Hydraulics)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StoreyId { get; init; }
    public bool DesignAttempted { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public DistributionResult? DistributionStudy {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? DistributionIssue {get;init;}
    public string CalculationState => !DesignAttempted ? "LoadOnly" :
        Rooms.Any(r=>r.UnroutedM2>0 || r.Runs.Any(c=>!c.CorridorRouted)) ? "PartialRouting" :
        Rooms.Any(r=>r.Runs.Length>0 || r.RadiatorTargetW>0) && DistributionStudy==null ? "HydraulicsPending" :
        DistributionStudy is {} study && (study.Heat.Status!=Status.FEASIBLE || study.Balance.Status!=Status.FEASIBLE)
            ? "HydraulicsReview" :
        Rooms.Any(r=>r.DeficitW>0) ? "UnderCapacity" : "Calculated";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CircuitDownwardBoundary? DownwardBoundary { get; init; }
}

public static class BuildingFloor
{
    static double Distance(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
    static bool Finite(double x) => double.IsFinite(x);
    static bool Temperature(double x) => x is >= -60 and <= 80;
    const double PipeOutside = .016, Roughness = .000007, BendLoss = .45;
    public const double PanelOuterDiameterM = PipeOutside;
    const double Clearance = .065, BendRadius = .06, LeadK = 3;

    public static FloorBuilding Empty(string name) => new(1, name, "Manual geometry and editable study assumptions.", [], [],
        new("Masonry with exterior insulation", .17, [new("Masonry", .20, .60), new("Mineral wool", .12, .036)]),
        new("Insulated timber roof", .14, [new("Mineral wool", .18, .036), new("Gypsum board", .0125, .25)]),
        new("Ground floor over insulation", .21, [new("EPS", .10, .035), new("Concrete", .18, 2.1)]),
        1.35, 1.8, -10, 8, 35, 30, new(0, 0), .12, 100, 25, [.12,.15,.20], new(997,.00075,4180));

    internal static void Check(FloorBuilding input)
    {
        input.Equipment?.Validate();
        bool assembly(AssemblyInput a) => a.Layers.Length is > 0 and <= 20 && a.BoundaryM2KW is >= 0 and <= 2 &&
            a.Layers.All(l => Validation.Positive(l.ThicknessM) && Validation.Positive(l.ConductivityWMK)) &&
            a.Resistance is >= .01 and <= 100;
        bool point(Point p) => p.X is >= -10000 and <= 10000 && p.Y is >= -10000 and <= 10000;
        bool box(PlanBox b) => point(new(b.X,b.Y)) && b.Width is >= .1 and <= 100 && b.Height is >= .1 and <= 100;
        bool disjoint(PlanBox[] rectangles) => rectangles.SelectMany((a, i) => rectangles.Skip(i + 1).Select(a.Overlap)).All(o => o < 1e-8);
        if (input.SchemaVersion != 1 || string.IsNullOrWhiteSpace(input.Name) || input.Rooms.Length > 30 || !Enum.IsDefined(input.CircuitObjective) ||
            input.InterstoreyU is double between && !(between is >=.01 and <=10) ||
            input.ExposedFloorU is double exposed && !(exposed is >=.01 and <=10) ||
            !assembly(input.Wall) || !assembly(input.Roof) || !assembly(input.Ground) || !point(input.Manifold) ||
            !Temperature(input.OutsideC) || !Temperature(input.GroundC) || !Temperature(input.FlowC) || !Temperature(input.ReturnC) ||
            !(input.FlowC > input.ReturnC && input.ReturnC >= 5 && input.FlowC <= 60) ||
            input.OpeningUw is < .1 or > 10 || !Finite(input.OpeningUw) || !Finite(input.PartitionU) || input.PartitionU < 0 ||
            input.LeadDepthM is < .02 or > 2 || !Finite(input.LeadDepthM) ||
            input.MaxLengthM is < 5 or > 250 || !Finite(input.MaxLengthM) ||
            input.MaxDropKPa is < 1 or > 100 || !Finite(input.MaxDropKPa) ||
            input.PitchM.Length is < 1 or > 10 || input.PitchM.Any(p => !(p is >= .12 and <= .35)) ||
            !new[] { input.Fluid.DensityKgM3, input.Fluid.HeatCapacityJKgK, input.Fluid.ViscosityPaS }.All(Validation.Positive))
            throw new InvalidDataException("Gebäudedaten, Schichtaufbauten und Auslegungsgrenzen prüfen.");
        if (input.Rooms.Any(r => !Validation.Key(r.Id) || r.Id.Length > 32 || string.IsNullOrWhiteSpace(r.Name)) ||
            input.Rooms.DistinctBy(r => r.Id).Count() != input.Rooms.Length)
            throw new InvalidDataException("Raum-IDs müssen eindeutig sein.");
        foreach (var room in input.Rooms)
        {
            room.LoadInputs?.Validate(room.Name);
            foreach(var space in new[]{room.Below,room.Above})
                if(space!=null && (!Temperature(space.TemperatureC) || string.IsNullOrWhiteSpace(space.Reference)))
                    throw new InvalidDataException($"„{room.Name}“ · Temperatur und Quelle für unbeheizten Nachbarraum ergänzen.");
            room.Exchange?.Validate();
            RoomHeatingDesign.Validate(room.Heating);
            foreach(var group in room.Heating?.Groups()??[])
                if(group.Input is {Ports:{} ports,WidthM:double width,HeightM:double height,DepthM:double depth})
                    ports.Locate(group.Id,width,depth,height,input.Distribution?.FeedBoreM??.015);
            if(room.FloorSystem is {} link && (string.IsNullOrWhiteSpace(link.Supplier) ||
                string.IsNullOrWhiteSpace(link.Assembly)||string.IsNullOrWhiteSpace(link.Digest)||
                link.Pitches is not {Length:>0 and <=16} || link.CoverM2KW is not (>=0 and <=.4) ||
                link.Pitches.Any(item=>item==null||item.PitchM is not (>=.12 and <=.35)||!Enum.IsDefined(item.Use)) ||
                link.Pitches.DistinctBy(item=>item.PitchM).Count()!=link.Pitches.Length))
                throw new InvalidDataException("Lokale Systemauswahl prüfen.");
            if (room.EffectiveCurves is {} curves)
            {
                if (curves.Length is < 1 or > 16)
                    throw new InvalidDataException("Pro Raum sind 1 bis 16 Kennlinien zulässig.");
                foreach (var curve in curves) SurfaceCircuit.ValidateCharacteristic(curve);
                if (curves.DistinctBy(c => c.PitchM).Count() != curves.Length)
                    throw new InvalidDataException("Pro Verlegeabstand ist eine Kennlinie zulässig.");
            }
            if(room.Contour is {} loop && !RoomContour.Panels(RoomContour.Create(loop)).SequenceEqual(room.Outline))
                throw new InvalidDataException("Raumkontur und Rechenflächen stimmen nicht überein · "+room.Name);
            if (room.Outline.Length > 20 || room.Outline.Length == 0 && room.Contour==null || room.HeatingAreas.Length > 20 || room.Exterior.Length > 40 ||
                !point(room.Access) || room.HeightM is < 1.5 or > 12 || !Finite(room.HeightM) ||
                room.SetpointC is < 5 or > 35 || !Finite(room.SetpointC) ||
                room.AirChangesPerHour is < 0 or > 5 || !Finite(room.AirChangesPerHour) ||
                room.FinishM2KW is < 0 or > .4 || !Finite(room.FinishM2KW) ||
                room.ExternalLoad is {} external && (!(external.Watts is >=0 and <=100000) || string.IsNullOrWhiteSpace(external.Reference)) ||
                room.SurfaceLimitC < room.SetpointC || room.SurfaceLimitC > 40 || !Finite(room.SurfaceLimitC) ||
                room.Outline.Concat(room.HeatingAreas).Any(b => !box(b)) ||
                !disjoint(room.Outline) || !disjoint(room.HeatingAreas) ||
                room.HeatingAreas.Any(b => Math.Abs(b.Area - room.Outline.Sum(b.Overlap)) > 1e-7) ||
                room.Exterior.Any(f => !point(f.Start) || !point(f.End) ||
                    !(f.OpeningAreaM2 >= 0 && f.OpeningAreaM2 <= Distance(f.Start,f.End) * room.HeightM)))
                throw new InvalidDataException($"Raumgeometrie, Fenster oder Randbedingungen prüfen · {room.Name}");
        }
        if (input.Rooms.SelectMany((a,i)=>input.Rooms.Skip(i+1).Select(b=>(a,b))).Any(pair=>
                pair.a.Contour==null && pair.b.Contour==null
                    ? pair.a.Outline.Any(a=>pair.b.Outline.Any(b=>a.Overlap(b)>=1e-8))
                    : RoomContour.Overlaps(pair.a,pair.b)) ||
            input.Partitions.Any(p => p.A == p.B || !Validation.Positive(p.LengthM) ||
                !input.Rooms.Any(r => r.Id == p.A) || !input.Rooms.Any(r => r.Id == p.B)))
            throw new InvalidDataException("Überlappende Räume oder ungültige Trennwände prüfen.");
        BuildingGeometry.Validate(input);
        input.Underlay?.Validate();
    }

    static RoomLoss Loss(FloorBuilding b, FloorRoom r) =>
        ScreeningLoss(b,r,0,r.FloorAreaM2,r.FloorAreaM2,0,0);

    internal static RoomLoss ScreeningLoss(FloorBuilding b,FloorRoom r,double baseM,
        double roofM2,double groundM2,double exposedM2,double verticalW)
    {
        var shell=SlopingRoom.Space(b,r)?.Shell;
        if(shell!=null)
        {
            if(Math.Abs(roofM2-r.FloorAreaM2)>1e-7 || r.Above!=null)
                throw new InvalidDataException("Geneigte Decke mit angrenzendem Geschoss oder Pufferraum prüfen · "+r.Name);
            roofM2=shell.UpperM2;
        }
        var (wall,openings,adjacent,soil,unheated)=BuildingGeometry.Transmission(b,r,baseM);
        double outdoor=r.SetpointC-b.OutsideC;
        // Only residual surfaces remain after inter-storey contact has been removed.
        if(r.Above is {} above)
        {
            if(roofM2<=1e-8) throw new InvalidDataException($"„{r.Name}“ · Keine freie Decke für unbeheizten Nachbarraum.");
            unheated+=roofM2*(r.SetpointC-above.TemperatureC)/b.Roof.Resistance;
            roofM2=0;
        }
        if(r.Below is {} below)
        {
            if(groundM2+exposedM2<=1e-8) throw new InvalidDataException($"„{r.Name}“ · Kein freier Boden für unbeheizten Nachbarraum.");
            unheated+=(groundM2+exposedM2)*(r.SetpointC-below.TemperatureC)/b.Ground.Resistance;
            groundM2=exposedM2=0;
        }
        if(exposedM2>1e-8 && b.ExposedFloorU==null)
            throw new InvalidDataException($"„{r.Name}“ hat {exposedM2:N2} m² Boden gegen Außenluft. Unter Eingaben den U-Wert für diesen Boden ergänzen.");
        var inputs = r.LoadInputs;
        var flow = inputs?.Air?.EffectiveM3H ?? (shell?.VolumeM3??r.FloorAreaM2*r.HeightM)*r.AirChangesPerHour;
        var loss = new RoomLoss(wall,openings,
            roofM2*outdoor/b.Roof.Resistance,groundM2*(r.SetpointC-b.GroundC)/b.Ground.Resistance,
            adjacent+verticalW,.34*flow*outdoor)
        {
            BridgeW=(inputs?.BridgeWK ?? 0)*outdoor, PickupW=inputs?.PickupW ?? 0,
            FreeFloorWM2=r.Below is {} buffer?(r.SetpointC-buffer.TemperatureC)/b.Ground.Resistance:
                groundM2>0?(r.SetpointC-b.GroundC)/b.Ground.Resistance:exposedM2>0?(b.ExposedFloorU??0)*outdoor:0,
            UnheatedW=unheated, SoilWallW=soil, ExposedFloorW=exposedM2*(b.ExposedFloorU??0)*outdoor
        };
        if (!double.IsFinite(loss.LoadW))
            throw new InvalidDataException($"„{r.Name}“ · Heizlast außerhalb des Zahlenbereichs.");
        return loss;
    }

    static Point[] Lead(Point manifold, Point access, Point endpoint)
    {
        var points = new[] { manifold, new Point(manifold.X, access.Y), access, new Point(endpoint.X, access.Y), endpoint };
        return points.Where((p,i) => i == 0 || p != points[i-1]).ToArray();
    }
    public static double LeadLength(Point[] line, double depth) =>
        depth + line.Zip(line.Skip(1), Distance).Sum();

    static FloorRun? Pick(FloorBuilding b,FloorRoom r,PlanPiece piece,double requiredW,LeadRouting? routing,CircuitDownwardBoundary? boundary)
    {
        if(r.Exchange is not {} exchange || boundary is not {WaterReferencedWithInsulatedLeads:true})return null;
        var box=piece.Area;
        // GEO-005, UFH-002, HYD-002/003. Use the same tube in the field and the final network.
        var tube=b.CoilSize;
        double bore=tube.Bore(),outside=tube.OuterM;
        var options = new List<(FloorRun Run,Action? Reserve)>();
        var pitches=piece.MaxPitchM is double cap?b.PitchM.Append(cap).Where(p=>p<=cap):b.PitchM;
        foreach (double pitch in pitches.Distinct().OrderDescending())
        {
            if(b.Installation is {} limits && !limits.FixingPitchesM.Any(p=>Math.Abs(p-pitch)<1e-9))continue;
            var curve = r.EffectiveCurves?.FirstOrDefault(c =>
                c.Applies(piece.MaxPitchM!=null) && Math.Abs(c.PitchM - pitch) <= 1e-9 &&
                Math.Abs(c.CoverM2KW - r.FinishM2KW) <= 1e-9 &&
                Math.Abs(c.PipeInsideM - bore) <= 1e-9 && Math.Abs(c.PipeOutsideM - outside) <= 1e-9);
            double supplyK = b.FlowC + 273.15, returnK = b.ReturnC + 273.15;
            double roomK = r.SetpointC + 273.15, belowK = boundary.TemperatureC + 273.15;
            if(curve==null || b.FlowC>curve.SupplyLimitC || supplyK<=Math.Max(roomK,belowK))continue;
            curve=curve.ForField(piece.MaxPitchM!=null);
            if(exchange.FixedReturn && !SurfaceCircuit.Covers(curve,supplyK,returnK,roomK,belowK))continue;

            // GEO-005. A supplied minimum can tighten the screening envelope.
            double margin=Math.Max(Clearance,b.Installation?.PanelClearanceM??0);
            double bend=Math.Max(curve.MinBendRadiusM??0,Math.Max(BendRadius,b.Installation?.CoilBendRadiusM??0));
            if(pitch<2*bend||Math.Min(box.Width,box.Height)<=2*margin+outside)continue;
            var panel = new FloorInput(1,r.Id,b.Origin,box.Width,box.Height,margin,bend,pitch,pitch,[pitch],
                bore,outside,Roughness,BendLoss,1,b.FlowC-b.ReturnC,1e9,b.Fluid);
            // Probe both orientations. The panel router supplies circular U-bends.
            foreach (bool rotate in new[] { false, true })
            {
                var layout = b.Plan?.Pattern is {} pattern?CoilPatterns.Layout(panel,pitch,rotate,pattern):
                    Floor.Route(panel, rotate ? "vertical" : "horizontal").Preview;
                if (layout == null) continue;
                Circuit PlaceCoil(bool flipX,bool flipY)
                {
                    Point Map(Point p)=>new(box.X+(flipX?box.Width-p.X:p.X),box.Y+(flipY?box.Height-p.Y:p.Y));
                    return layout with { Segments=layout.Segments.Select(s=>s with {
                        Start=Map(s.Start),End=Map(s.End),Centre=s.Centre==null?null:Map(s.Centre),Clockwise=s.Clockwise^flipX^flipY }).ToArray() };
                }
                if(layout.LengthM>b.MaxLengthM)continue;
                var choices=routing==null?[PlaceCoil(false,false)]:
                    new[]{PlaceCoil(false,false),PlaceCoil(true,false),PlaceCoil(false,true),PlaceCoil(true,true)}
                        .OrderBy(c=>Distance(r.Access,c.Segments[0].Start)+Distance(r.Access,c.Segments[^1].End))
                        .DistinctBy(c=>(c.Segments[0].Start,c.Segments[^1].End)).ToArray();
                foreach(var coil in choices)
                {
                    var start=coil.Segments[0].Start;
                    var end=coil.Segments[^1].End;
                    var pair=routing?.TryPair(r,start,end);
                    if(routing!=null && pair==null)continue;
                    var supply=pair?.Supply??Lead(b.Manifold,r.Access,start);
                    var ret=pair?.Return??Lead(new(b.Manifold.X+.12,b.Manifold.Y),new(r.Access.X+.09,r.Access.Y+.09),end);
                    double length=coil.LengthM+LeadLength(supply,b.LeadDepthM)+LeadLength(ret,b.LeadDepthM);
                    if (length > b.MaxLengthM) continue;
                    double k = LeadMinor(supply,pair!=null)+LeadMinor(ret,pair!=null)+(coil.LocalLossK??coil.Segments.Count(s=>s.RadiusM>0)*BendLoss);
                    var pipe = new Pipe("trial","a","b",length,bore,Roughness,k);
                    // UFH-001..006, THM-001/002. The room fixes useful duty unless a
                    // fixed-return capacity study was explicitly requested.
                    var input=new SurfaceCircuitInput(curve,box.Area,supplyK,roomK,belowK,
                        boundary.ResistanceM2KW,boundary.Source,pipe,b.Fluid);
                    var mode=exchange.FixedReturn?SurfaceCircuitMode.ReturnTemperature:SurfaceCircuitMode.TargetUsefulPower;
                    double target=exchange.FixedReturn?returnK:requiredW;
                    SurfaceCircuitPoint point;
                    try {point=SurfaceCircuit.Solve(input,mode,target);}
                    catch(EngineeringException ex) when(ex.Issue.Status==Status.INFEASIBLE){continue;}
                    var report=new SurfaceCircuitReport(new(input,mode,target),point);
                    double watts=point.Water.UsefulW,down=point.Water.DownwardW;
                    double flow=point.SupplyFlowM3S,drop=point.TotalDropPa;
                    if(exchange.MeanSurfaceK(watts/box.Area,roomK,Math.Min(supplyK,r.SurfaceLimitC+273.15))
                        is not double surfaceK)continue;
                    double surface=surfaceK-273.15;
                    if (flow > 0 && watts > 0 && surface <= r.SurfaceLimitC && drop <= b.MaxDropKPa * 1000)
                    {
                        options.Add((new("",r.Id,box,coil,supply,ret,length,flow,drop,watts,down,surface)
                            { CorridorRouted=pair!=null, Perimeter=piece.MaxPitchM.HasValue, SurfaceCalculation=report },pair?.Reserve));
                        break;
                    }
                }
            }
        }
        double Miss(FloorRun run)=>Math.Max(0,requiredW-run.UsefulW);
        var best=(b.CircuitObjective switch
        {
            CircuitObjective.LowPressure=>options.OrderBy(c=>Miss(c.Run)).ThenBy(c=>c.Run.PipeDropPa).ThenBy(c=>c.Run.LengthM),
            CircuitObjective.MaximumOutput=>options.OrderByDescending(c=>c.Run.UsefulW).ThenBy(c=>c.Run.LengthM),
            _=>options.OrderBy(c=>Miss(c.Run)).ThenBy(c=>c.Run.LengthM)
        }).FirstOrDefault();
        best.Reserve?.Invoke();
        return best.Run;
    }

    internal static double HeatedFraction(FloorBuilding b,FloorRoom r) =>
        r.FloorAreaM2>0?Math.Min(1,BuildingGeometry.HeatingPieces(b,r).Sum(p=>p.Area.Area)/r.FloorAreaM2):0;

    static double LeadMinor(Point[] points,bool allocated) =>
        allocated?LeadK/2+Math.Max(0,points.Length-2)*BendLoss:LeadK/2;

    public static bool NeedsEnvelope(FloorBuilding building) =>
        building.Layout?.RequiresSurfaceModel==true ||
        building.Plan?.Walls.Any(w=>w.Terrain!=null ||
            w.Form!=WallForm.Partition && (w.Form!=WallForm.Full || w.HeightM!=null))==true ||
        building.Plan?.Openings.Any(o=>o.Kind==OpeningKind.Passage)==true;

    public static BuildingFloorResult Calculate(FloorBuilding building,bool route = true)
    {
        building.Layout?.Validate();
        if(!IfcReview.Current(building))throw new InvalidDataException(IfcReview.Message);
        if (NeedsEnvelope(building))
            throw new InvalidDataException("Für diesen Gebäudeaufbau fehlen überprüfte thermische Hüllflächen. Die Heizlastberechnung ist für diese Geometrie noch gesperrt.");
        if(route && building.Layout?.Levels.Single().CircuitBoundary is {GroundLayerEstimate:true} estimate &&
            estimate!=CircuitDownwardBoundary.FromLayers(building,BuildingLayout.GroundId))
            throw new InvalidDataException("Schichtansatz im FBH-System erneut prüfen.");
        if(route) RequireRouteGeometry(building);
        return BuildingDistribution.Evaluate(CalculatePlan(building,route,boundary:building.Layout?.Levels.Single().CircuitBoundary));
    }

    static void RequireRouteGeometry(FloorBuilding plan)
    {
        plan.Installation?.Validate(plan.LeadDepthM,plan.CoilSize.OuterM);
        if(plan.Installation!=null&&plan.Plan?.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor)!=true)
            throw new InvalidDataException("Für die Montagevorgaben eine Zuleitungszone am Verteiler festlegen.");
        if((plan.Plan?.Walls.Any(w=>w.Form==WallForm.Partition)==true ||
            plan.Plan?.Zones.Any(z=>z.Kind==FloorZoneKind.Exclusion)==true ||
            plan.Rooms.Any(r=>r.Contour!=null && r.Outline.Length==0 && r.Heating is not { FloorShare:0 })) &&
            plan.Plan?.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor)!=true)
            throw new InvalidDataException("Für Blindflächen, Teilwände und schräge Räume eine Zuleitungszone am Verteiler festlegen.");
    }

    public static BuildingFloorResult DesignStorey(BuildingHeatLoadResult loads,string id,CircuitObjective? objective=null)
        =>BuildingDistribution.Evaluate(RouteStorey(loads,id,objective,new()));

    internal static BuildingFloorResult RouteStorey(BuildingHeatLoadResult loads,string id,CircuitObjective? objective,
        Dictionary<string,BuildingFloorResult> routed)
    {
        if(routed.TryGetValue(id,out var prior))return prior;
        var scoped=loads.Storeys.Single(level=>level.Id==id);
        var plan=scoped.Study.Input;
        var level=loads.Input.Layout?.Levels.Single(l=>l.Id==id);
        var boundary=level?.CircuitBoundary;
        if(boundary?.GroundLayerEstimate==true && (!loads.Storeys.All(x=>x.BaseM>=scoped.BaseM) ||
            boundary!=CircuitDownwardBoundary.FromLayers(plan with {Layout=loads.Input.Layout},id)))
            throw new InvalidDataException("Bodenaufbau oder Lage geändert. Schichtansatz im FBH-System erneut prüfen.");
        bool lowest=loads.Storeys.All(other=>other.BaseM>=scoped.BaseM);
        if(boundary==null && (!lowest || scoped.BaseM>0) && plan.Rooms.Any(r=>r.Heating is not {FloorShare:0}))
            throw new InvalidDataException($"Für „{scoped.Name}“ fehlen Temperatur und Wärmewiderstand unter der Heizfläche. „Einbaubedingungen“ öffnen und die belegten Werte erfassen.");
        RequireRouteGeometry(plan);
        plan=plan with {CircuitObjective=objective??loads.Input.CircuitObjective};
        var losses=scoped.Study.Rooms.ToDictionary(r=>r.Input.Id,r=>r.Loss);
        // UFH-003/009: solve contributing floors top down from the same immutable revision.
        FloorTransfer[] incoming=[];
        var next=loads.Storeys.ElementAtOrDefault(Array.IndexOf(loads.Storeys,scoped)+1);
        if(next!=null && next.Study.Rooms.Any(r=>r.Loss.LowerContacts.Length>0 &&
            r.Input.Exchange!=null && r.Input.EffectiveCurves!=null && r.Input.Heating is not {FloorShare:0}) &&
            loads.Input.Layout?.Levels.Single(l=>l.Id==next.Id).CircuitBoundary?.WaterReferencedWithInsulatedLeads==true)
            incoming=FloorAccounting.Transfers(RouteStorey(loads,next.Id,null,routed)).ToArray();
        var study=CalculatePlan(plan,true,losses,boundary,incoming);
        var warnings=scoped.Study.Rooms.ToDictionary(r=>r.Input.Id,r=>r.EnvelopeWarning);
        study=study with { Rooms=study.Rooms.Select(r=>r with {EnvelopeWarning=warnings[r.Input.Id]}).ToArray() };
        return routed[id]=study with {StoreyId=id,DownwardBoundary=boundary};
    }

    public static BuildingFloorResult Preview(FloorBuilding level)
    {
        if (level.IfcSource!=null || NeedsEnvelope(level))
        {
            Check(level);
            var rooms=level.Rooms.Select(r=>new RoomFloor(r,new(0,0,0,0,0,0),[],0)).ToArray();
            return new(level,rooms,null,null);
        }
        return CalculatePlan(level,false);
    }

    static BuildingFloorResult CalculatePlan(FloorBuilding building,bool route,
        IReadOnlyDictionary<string,RoomLoss>? screened=null,CircuitDownwardBoundary? boundary=null,
        FloorTransfer[]? incoming=null)
    {
        Check(building);
        if (route && boundary == null && building.Rooms.Any(r=>r.Below!=null && r.Heating is not { FloorShare:0 }))
            throw new InvalidDataException("Für Heizflächen über unbeheizten Räumen unter „Einbaubedingungen“ die Randbedingungen der Heizfläche angeben.");
        if (route && boundary == null && building.Rooms.Any(r => r.EffectiveCurves != null && r.Heating is not { FloorShare: 0 }))
            throw new InvalidDataException("Für die Systemkennlinie unter „Einbaubedingungen“ Temperatur, effektiven Widerstand ab Heizwasser und Quelle erfassen.");
        var rooms = new List<RoomFloor>();
        var routing=route&&building.Plan?.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor)==true?new LeadRouting(building):null;
        // Keep the placement order deterministic and route large panels before smaller branches close off their access.
        int placed=0;
        var placement=routing==null?building.Rooms:
            building.Rooms.OrderByDescending(r=>r.HeatingAreas.Sum(a=>a.Area)).ThenByDescending(r=>Distance(building.Manifold,r.Access)).ToArray();
        foreach (var room in placement)
        {
            var loss = screened?[room.Id]??Loss(building,room);
            var circuits = new List<FloorRun>();
            var unrouted = new List<PlanBox>();
            var areas=BuildingGeometry.HeatingPieces(building,room);
            double active=areas.Sum(p=>p.Area.Area);
            double heated=HeatedFraction(building,room);
            var fromAbove=incoming?.Where(x=>x.ToRoom==room.Id).ToArray()??[];
            double planned=FloorAccounting.Credit(loss,areas.Select(p=>p.Area));
            double designLoad=new RoomFloor(room,loss,[],0){PlannedFloorLossW=planned,FromAbove=fromAbove}.FloorTargetW;
            bool wrongTube=room.EffectiveCurves is {Length:>0} curves&&!curves.Any(c=>
                Math.Abs(c.PipeInsideM-building.CoilSize.Bore())<=1e-9&&Math.Abs(c.PipeOutsideM-building.CoilSize.OuterM)<=1e-9);
            bool incomplete=wrongTube||room.EffectiveCurves==null || room.Exchange==null ||
                boundary is not {WaterReferencedWithInsulatedLeads:true};
            // Only a perimeter with a usable curve competes with the main field for lead access.
            bool dualField=routing!=null&&!incomplete&&areas.Any(a=>a.MaxPitchM is double cap&&
                room.EffectiveCurves!.Any(c=>c.Applies(true)&&c.PitchM<=cap));
            void Place(PlanPiece piece,int level)
            {
                var box=piece.Area;
                if(incomplete || routing?.Full==true || placed>=building.Equipment?.FloorHeader.Outlets || piece.MaxPitchM is double cap && !room.EffectiveCurves!.Any(c=>c.Applies(true)&&c.PitchM<=cap))
                {unrouted.Add(box);return;}
                routing?.ProtectOtherFields(room,dualField?areas:[],box,Math.Max(Clearance,building.Installation?.PanelClearanceM??0));
                var contacts=loss.LowerContacts.Where(x=>x.Area(box)>0).ToArray();
                var temperatures=contacts.Select(x=>x.RoomC).Distinct().ToList();
                if(contacts.Length==0 || box.Area-contacts.Sum(x=>x.Area(box))>1e-8)
                    temperatures.Add(room.Below?.TemperatureC??boundary!.TemperatureC);
                // One receiving temperature per panel. Split across a discontinuity or report it.
                var pick=temperatures.Distinct().Count()==1
                    ?Pick(building,room,piece,designLoad*box.Area/active,routing,
                        boundary! with {TemperatureC=temperatures[0]}):null;
                if (pick != null)
                {
                    string id = $"{room.Id}-{circuits.Count+1:D2}";
                    var report = pick.SurfaceCalculation;
                    if (report != null)
                    {
                        var input = report.Case.Input;
                        report = report with { Case = report.Case with { Input = input with { Pipe = input.Pipe with { Id = id } } } };
                    }
                    placed++;
                    circuits.Add(pick with { Id = id, SurfaceCalculation = report });
                    return;
                }
                if (level == 3 || Math.Max(box.Width,box.Height) < 1.8 ||
                    building.FlowC <= room.SetpointC) { unrouted.Add(box); return; }
                if (box.Width >= box.Height)
                {
                    Place(piece with { Area=box with { Width=box.Width/2 } },level+1);
                    Place(piece with { Area=box with { X=box.X+box.Width/2,Width=box.Width/2 } },level+1);
                }
                else
                {
                    Place(piece with { Area=box with { Height=box.Height/2 } },level+1);
                    Place(piece with { Area=box with { Y=box.Y+box.Height/2,Height=box.Height/2 } },level+1);
                }
            }
            if(route && designLoad>0)
                foreach(var area in areas.OrderBy(a=>a.MaxPitchM.HasValue && dualField)
                    .ThenByDescending(a=>Distance(a.Area.Center,room.Access)).ThenByDescending(a=>a.Area.Area))Place(area,0);
            bool missingPitch=!incomplete && areas.Any(a=>a.MaxPitchM is double cap &&
                !room.EffectiveCurves!.Any(c=>c.Applies(true)&&c.PitchM<=cap));
            var result=new RoomFloor(room,loss,[..circuits],unrouted.Sum(a=>a.Area)) {
                PlannedFloorLossW=route?FloorAccounting.Credit(loss,circuits.Select(run=>run.Panel)):planned,
                FromAbove=fromAbove,
                // UFH-009: only installed panels can carry downward losses after routing.
                HeatedFloorFraction=route ? Math.Min(1,circuits.Sum(run=>run.Panel.Area)/room.FloorAreaM2) : heated,
                RoutingIssue=unrouted.Count==0?null:wrongTube?"UFH-002: Rohrmaß der Systemkennlinie stimmt nicht mit der Bauteilbibliothek überein.":incomplete
                    ?"UFH-002/003/006: missing characteristic, water boundary or surface exchange data."
                    :missingPitch?"UFH-006: no characteristic at or below the perimeter pitch limit."
                    :routing?.Full==true||placed>=building.Equipment?.FloorHeader.Outlets?"UFH-010: distributor port capacity exhausted."
                    :"UFH-005/010: no qualified operating point or route within the configured limits.",
                UnroutedAreas=[..unrouted]
            };
            rooms.Add(room.Heating==null?result:result with {HeatingResult=RoomHeatingDesign.Evaluate(building,result)});
        }
        rooms=building.Rooms.Select(r=>rooms.Single(item=>item.Input.Id==r.Id)).ToList();
        return new(building,[..rooms],null,null) { DesignAttempted=route };
    }

    // HYD-003/005. Preserve the same bore, roughness and bend counts as the panel pressure check.
    internal static Pipe BranchPipe(FloorRun run,string suffix,string from,string to,double length)
    {
        double local=suffix switch {
            "-in"=>LeadMinor(run.Supply,run.CorridorRouted),
            "-out"=>LeadMinor(run.Return,run.CorridorRouted),
            "-coil"=>run.Coil.LocalLossK??BendLoss*run.Coil.Segments.Count(s=>s.RadiusM>0),
            _=>throw new ArgumentException("Unknown circuit segment.",nameof(suffix))
        };
        var pipe=run.SurfaceCalculation?.Case.Input.Pipe??throw new InvalidDataException("Kreisrohr fehlt · "+run.Id);
        return new(run.Id+suffix,from,to,length,pipe.DiameterM,pipe.RoughnessM,local);
    }
}
