using System.Text.Json.Serialization;

namespace LoopForge.Core;

public enum StoreyKind { Basement, Ground, Upper, Attic }
public enum RoofKind { Flat, Gable, Hip }

public record StoreyDraft(FloorRoom[] Rooms, RoomPartition[] Partitions, BuildingPlan? Plan,
    Point Manifold, PlanUnderlay? Underlay);

public record CircuitDownwardBoundary(double TemperatureC,double ResistanceM2KW,string Source)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool GroundLayerEstimate {get;init;}

    // UFH-019. Explicit screening hypothesis, never convert a whole-element U-value.
    public static CircuitDownwardBoundary? FromLayers(FloorBuilding building,string levelId)
    {
        var levels=(building.Layout??BuildingLayout.Default()).Levels;
        if(levels.OrderBy(l=>l.BaseM).First().Id!=levelId || building.Ground.ReviewedUWm2K!=null ||
           building.Rooms.Any(r=>r.Below!=null) || building.Ground.Layers.Length==0)return null;
        var layers=building.Ground.Layers;
        double resistance=layers.Sum(l=>l.ThicknessM/l.ConductivityWMK);
        if(resistance is not (>=.01 and <=100))return null;
        string details=string.Join(", ",layers.Select(l=>FormattableString.Invariant(
            $"{l.Name} ({l.ThicknessM:R} m / {l.ConductivityWMK:R} W/(m K))")));
        return new(building.GroundC,resistance,"UFH-019 · Vorplanung · Heizwasser auf Rohrebene, alle Bodenschichten darunter, ohne Übergangswiderstände · "+details)
            {GroundLayerEstimate=true,WaterReferencedWithInsulatedLeads=true};
    }

    // UFH-003/004. Prior records only documented pipe-plane resistance.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool WaterReferencedWithInsulatedLeads {get;init;}
}

public record BuildingStorey(string Id, string Name, StoreyKind Kind, double BaseM, double HeightM)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CircuitDownwardBoundary? CircuitBoundary { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StoreyDraft? Draft { get; init; }
}

public record RoofGeometry(RoofKind Kind, double PitchDegrees, double KneeWallM, int Dormers);

public record BuildingLayout(BuildingStorey[] Levels, RoofGeometry Roof)
{
    public const string GroundId = "EG";
    static readonly BuildingStorey Ground = new(GroundId, "Erdgeschoss", StoreyKind.Ground, 0, 2.5);
    public static BuildingLayout Default() => new([Ground], new(RoofKind.Flat, 0, 0, 0)) {ChainElevations=true};

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ChainElevations { get; init; }

    public BuildingLayout WithChainedElevations()
    {
        if(!ChainElevations)return this;
        var adjusted=new Dictionary<string,double>(StringComparer.Ordinal) { [GroundId]=0 };
        double next=Levels.Single(l=>l.Id==GroundId).HeightM;
        foreach(var level in Levels.Where(l=>l.Kind is StoreyKind.Upper or StoreyKind.Attic).OrderBy(l=>l.BaseM))
        {
            adjusted.Add(level.Id,next);
            next+=level.HeightM;
        }
        next=0;
        foreach(var level in Levels.Where(l=>l.Kind==StoreyKind.Basement).OrderByDescending(l=>l.BaseM))
        {
            next-=level.HeightM;
            adjusted.Add(level.Id,next);
        }
        return this with {Levels=Levels.Select(l=>l with {BaseM=adjusted[l.Id]}).ToArray()};
    }

    public FloorBuilding ApplyRoomHeights(FloorBuilding building)
    {
        var levels=Levels.Select(level=>level.Draft is {} draft
            ?level with {Draft=draft with {Rooms=AtHeight(draft.Rooms,level.HeightM)}}:level).ToArray();
        return building with {Rooms=AtHeight(building.Rooms,levels.Single(l=>l.Id==GroundId).HeightM),
            Layout=this with {Levels=levels}};
    }

    static FloorRoom[] AtHeight(FloorRoom[] rooms,double height) =>
        rooms.Select(room=>room.InheritStoreyHeight && room.HeightM!=height?room with {HeightM=height}:room).ToArray();

    [JsonIgnore]
    public bool RequiresSurfaceModel => Levels.Length > 1 || Roof.Kind != RoofKind.Flat || Roof.Dormers != 0;

    public void Validate()
    {
        if (Levels.Length is < 1 or > 20 || Levels.DistinctBy(l => l.Id).Count() != Levels.Length ||
            Levels.Count(l => l.Kind == StoreyKind.Ground && l.Id == GroundId && l.BaseM == 0 && l.Draft == null) != 1 ||
            Levels.Any(l => !Validation.Key(l.Id) || string.IsNullOrWhiteSpace(l.Name) ||
                !Enum.IsDefined(l.Kind) || l.CircuitBoundary is {} boundary &&
                (boundary.TemperatureC is not (>= -60 and <= 60) || boundary.ResistanceM2KW is not (>= .01 and <= 100) ||
                 string.IsNullOrWhiteSpace(boundary.Source)) || l.HeightM is not (>= 1.5 and <= 12) || l.BaseM is not (>= -40 and <= 100) ||
                (l.Kind == StoreyKind.Ground) != (l.Id == GroundId) ||
                (l.Kind == StoreyKind.Basement && l.BaseM >= 0) ||
                (l.Kind is StoreyKind.Upper or StoreyKind.Attic && l.BaseM <= 0)) ||
            !Enum.IsDefined(Roof.Kind) || Roof.PitchDegrees is not (>= 0 and <= 75) ||
            Roof.KneeWallM is not (>= 0 and <= 4) || Roof.Dormers is < 0 or > 30 ||
            (Roof.Kind == RoofKind.Flat ? Roof.PitchDegrees != 0 || Roof.KneeWallM != 0 || Roof.Dormers != 0 : Roof.PitchDegrees == 0))
            throw new InvalidDataException("Geschosse, Höhen und Dachangaben prüfen. Das Erdgeschoss liegt auf ±0,00 m.");
        var ordered = Levels.OrderBy(l => l.BaseM).ToArray();
        if (ordered.Zip(ordered.Skip(1)).Any(pair => pair.First.BaseM + pair.First.HeightM > pair.Second.BaseM + 1e-8))
            throw new InvalidDataException("Geschosse überlappen sich in der Höhe.");
        foreach (var level in Levels) level.Draft?.Underlay?.Validate();
    }

    public FloorBuilding Project(FloorBuilding building, string levelId)
    {
        var level = Levels.Single(l => l.Id == levelId);
        if (level.Kind == StoreyKind.Ground) return building;
        var draft = level.Draft;
        return building with { Rooms = draft?.Rooms ?? [], Partitions = draft?.Partitions ?? [],
            Plan = draft?.Plan, Manifold = draft?.Manifold ?? new(0, 0), Underlay = draft?.Underlay };
    }

    public FloorBuilding Merge(FloorBuilding building, FloorBuilding active, string levelId)
    {
        if (levelId == GroundId) return active;
        var draft = new StoreyDraft(active.Rooms, active.Partitions, active.Plan, active.Manifold, active.Underlay);
        return active with
        {
            Rooms = building.Rooms, Partitions = building.Partitions, Plan = building.Plan,
            Manifold = building.Manifold, Underlay = building.Underlay,
            Layout = this with { Levels = Levels.Select(l => l.Id == levelId ? l with { Draft = draft } : l).ToArray() }
        };
    }
}

public record WallTerrain(double StartElevationM, double EndElevationM);
public record WallExposure(double AirAreaM2, double SoilAreaM2);

public static class EnvelopeGeometry
{
    // Interpolate terrain along the wall axis and integrate its height above the base,
    // clamped at the wall top. Split at both breakpoints to integrate exactly.
    public static WallExposure SplitWall(double lengthM, double baseM, double heightM, WallTerrain ground)
    {
        if (!Validation.Positive(lengthM) || !Validation.Positive(heightM) ||
            !double.IsFinite(baseM) || !double.IsFinite(ground.StartElevationM) || !double.IsFinite(ground.EndElevationM))
            throw new ArgumentOutOfRangeException(nameof(ground));
        double start = ground.StartElevationM - baseM;
        double rise = ground.EndElevationM - ground.StartElevationM;
        var cuts = new List<double> { 0, 1 };
        if (rise != 0)
        {
            foreach (double boundary in new[] { -start / rise, (heightM - start) / rise })
                if (boundary is > 0 and < 1) cuts.Add(boundary);
        }
        cuts.Sort();
        double Buried(double t) => Math.Clamp(start + rise * t, 0, heightM);
        double soil = cuts.Zip(cuts.Skip(1)).Sum(cut =>
            (cut.Second - cut.First) * (Buried(cut.First) + Buried(cut.Second)) * .5) * lengthM;
        soil = Math.Min(soil, lengthM * heightM);
        return new(lengthM * heightM - soil, soil);
    }
}
