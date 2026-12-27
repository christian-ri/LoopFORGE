using System.Text.Json.Serialization;

namespace LoopForge.Core;

public record BwpClimateSnapshot(string PostalCode, double DesignOutsideC, DateTimeOffset RetrievedAt,
    double? AnnualMeanC = null, double? ReferenceAltitudeM = null);
public record LocalClimateSnapshot(string PostalCode, double DesignOutsideC, double AnnualMeanC,
    double ReferenceAltitudeM, string Version, string Method);
public record ClimateLocation(string Municipality, string PostalCode, string Country, string Reference, bool Assumed)
{
    public BwpClimateSnapshot? Bwp { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LocalClimateSnapshot? Local { get; init; }
}
public enum WallCategory { Exterior, Interior }
public enum OpeningKind { Window, Door, Passage }
public enum WallForm { Full, OpenBoundary, Low, Partition }
public enum ObstacleKind { Unspecified, Column, FloorOpening, FixedEquipment, MovementJoint, ExistingService }
public enum FloorZoneKind { Perimeter, Corridor, Exclusion, Heating }
public record WallType(string Id, WallCategory Category, AssemblyInput Assembly)
{
    // GEO-001. A geometric width supplies no material conductivity.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? SourceDepthM {get;init;}
}
public record UnheatedBoundary(double TemperatureC, string Reference);

public record PlanWall(string Id,string TypeId,string RoomId,string? AdjacentId,Point Start,Point End)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FromContour { get; init; }
    // GEO-002. Centre to first clear face of a shared wall. The other face is mirrored.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Point? FaceOffsetM {get;init;}
    public (Point Start,Point End) Face(int side)
    {
        if(FaceOffsetM is not {} vector)return (Start,End);
        Point Shift(Point p)=>new(p.X+side*vector.X,p.Y+side*vector.Y);
        return (Shift(Start),Shift(End));
    }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public WallForm Form { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? HeightM { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WallTerrain? Terrain { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UnheatedBoundary? Unheated { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ModelHostId { get; init; }
}
public record WallOpening(string Id,string WallId,OpeningKind Kind,double OffsetM,double WidthM,double HeightM,double U)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SillM { get; init; }
}
public record RegionSource(string ElementId,string Revision,string TypeId,string TypeRevision);
public record FloorZone(string Id,FloorZoneKind Kind,PlanBox Area,string? RoomId=null,double? PitchM=null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegionSource? Region {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ObstacleKind Obstacle {get;init;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SetbackM {get;init;}
    // GEO-003. The union of expanded rectangles gives the square-cornered protection area.
    [JsonIgnore]
    public PlanBox[] ProtectedRegions=>SetbackM==0?Regions:Regions.Select(b=>new PlanBox(
        b.X-SetbackM,b.Y-SetbackM,b.Width+2*SetbackM,b.Height+2*SetbackM)).ToArray();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Point[]? Contour { get; init; }
    [JsonIgnore]
    public PlanBox[] Regions => Contour==null?[Area]:RoomContour.Panels(Contour);
    [JsonIgnore]
    public double AreaM2 => Contour==null?Area.Area:RoomContour.Area(Contour);
}
public record BuildingPlan(WallType[] WallTypes,PlanWall[] Walls,WallOpening[] Openings,FloorZone[] Zones)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ZoneViewId {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public int? OutletPairs {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public PatternSpec? Pattern {get;init;}
    public double WallDepth(PlanWall wall)
    {
        var type=WallTypes.Single(t=>t.Id==wall.TypeId);
        return type.SourceDepthM??type.Assembly.Layers.Sum(l=>l.ThicknessM);
    }
}
public record PlanPiece(PlanBox Area, double? MaxPitchM);

public static class BuildingGeometry
{
    const double Tolerance=1e-8;

    public static double Distance(Point a,Point b)=>Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2));
    public static Point Along(PlanWall w,double metres)
    {
        double f=metres/Distance(w.Start,w.End);
        return new(w.Start.X+(w.End.X-w.Start.X)*f,w.Start.Y+(w.End.Y-w.Start.Y)*f);
    }

    public static BuildingPlan FromLegacy(FloorBuilding b)
    {
        if(b.Plan is {} current)return current;
        var inside=new AssemblyInput("Innenwand 1",.26,[new("Trennwand · Ersatzwert",.115,.115/Math.Max(.02,1/Math.Max(.001,b.PartitionU)-.26))]);
        WallType[] types=[new("AW-1",WallCategory.Exterior,b.Wall with {Name="Außenwand 1"}),new("IW-1",WallCategory.Interior,inside)];
        var walls=new List<PlanWall>();
        var openings=new List<WallOpening>();
        foreach(var room in b.Rooms)
        foreach(var face in room.Exterior)
        {
            double length=Distance(face.Start,face.End);
            if(length<.01)continue;
            string id=$"W-{walls.Count+1:D3}";
            walls.Add(new(id,"AW-1",room.Id,null,face.Start,face.End));
            if(face.OpeningAreaM2>0)
                openings.Add(new($"O-{openings.Count+1:D3}",id,
                    face.Opening.Contains("tür",StringComparison.OrdinalIgnoreCase)?OpeningKind.Door:OpeningKind.Window,
                    0,length,face.OpeningAreaM2/length,b.OpeningUw));
        }
        return new(types,[..walls],[..openings],[]);
    }

    internal static void Validate(FloorBuilding b)
    {
        if(b.Site is {} site && (string.IsNullOrWhiteSpace(site.Municipality) ||
            string.IsNullOrWhiteSpace(site.Country) || string.IsNullOrWhiteSpace(site.Reference) ||
            !site.Assumed && string.IsNullOrWhiteSpace(site.PostalCode)))
            throw new InvalidDataException("Ort, Postleitzahl und Quelle der Auslegungstemperatur prüfen.");
        if(b.Site is { Bwp: {} climate } supplied &&
            (supplied.Country!="Deutschland" || supplied.Assumed || climate.PostalCode!=supplied.PostalCode ||
             climate.PostalCode is not { Length:5 } || climate.PostalCode.Any(c=>c is < '0' or > '9') ||
             climate.RetrievedAt==default || climate.DesignOutsideC!=b.OutsideC))
            throw new InvalidDataException("Der gespeicherte BWP-Klimawert passt nicht zum Standort oder zur Auslegungstemperatur.");
        if(b.Site is { Local: {} local } offline &&
            (offline.Country!="Deutschland" || !offline.Assumed || offline.Bwp!=null ||
             local.PostalCode!=offline.PostalCode || local.PostalCode is not { Length:5 } ||
             local.PostalCode.Any(c=>c is < '0' or > '9') || local.DesignOutsideC!=b.OutsideC ||
             !double.IsFinite(local.AnnualMeanC) || !double.IsFinite(local.ReferenceAltitudeM) ||
             string.IsNullOrWhiteSpace(local.Version) || local.Method is not ("grid" or "station")))
            throw new InvalidDataException("Der lokale Klimawert passt nicht zum Standort oder zur Auslegungstemperatur.");
        if(b.Plan is not {} p)return;
        var rooms=b.Rooms.ToDictionary(r=>r.Id);
        static bool point(Point p)=>p.X is >= -10000 and <= 10000 && p.Y is >= -10000 and <= 10000;
        static bool ids(IEnumerable<string> names)
        {
            var set=new HashSet<string>();
            return names.All(id=>Validation.Key(id)&&set.Add(id));
        }
        p.Pattern?.Validate();
        if(p.OutletPairs is <1 or >60 || p.WallTypes.Length>64 || p.Walls.Length>300 || p.Openings.Length>300 || p.Zones.Length>150 ||
            !ids(p.WallTypes.Select(t=>t.Id)) || !ids(p.Walls.Select(w=>w.Id)) ||
            !ids(p.Openings.Select(o=>o.Id)) || !ids(p.Zones.Select(z=>z.Id)))
            throw new InvalidDataException("IDs und Anzahl der Bauteile prüfen.");
        foreach(var wall in p.Walls)
            if(wall.Unheated is {} space && (wall.Terrain!=null || wall.AdjacentId!=null ||
                wall.Form!=WallForm.Full || wall.HeightM!=null || string.IsNullOrWhiteSpace(space.Reference) ||
                !(space.TemperatureC is >= -60 and <= 80)))
                throw new InvalidDataException($"Wand {wall.Id} · Unbeheizten Nachbarraum nur an einer vollständigen Wand ohne Gelände angeben. Temperatur und Quelle prüfen.");
        if(p.Walls.Any(w=>w.Terrain is {} slope && (w.AdjacentId!=null ||
            slope.StartElevationM is not (>= -100 and <= 200) || slope.EndElevationM is not (>= -100 and <= 200))))
            throw new InvalidDataException("Geländehöhen an der Außenwand prüfen.");
        var types=p.WallTypes.ToDictionary(t=>t.Id);
        var walls=p.Walls.ToDictionary(w=>w.Id);
        foreach(var t in p.WallTypes)
        {
            if(t.SourceDepthM is not (null or >0 and <=2) || string.IsNullOrWhiteSpace(t.Assembly.Name) || t.Assembly.Layers.Length is <1 or >20 ||
                t.Assembly.Layers.Any(l=>!Validation.Positive(l.ThicknessM)||!Validation.Positive(l.ConductivityWMK)) ||
                !(t.Assembly.BoundaryM2KW is >=0 and <=2) || !(t.Assembly.Resistance is >=.01 and <=100) ||
                t.Assembly.Layers.Sum(l=>l.ThicknessM)>2)
                throw new InvalidDataException("Wandaufbau prüfen · "+t.Id);
        }
        foreach(var w in p.Walls)
        {
            if(!types.TryGetValue(w.TypeId,out var type) || !rooms.ContainsKey(w.RoomId) || !point(w.Start) || !point(w.End) ||
                w.FaceOffsetM is {} v && (w.AdjacentId==null || w.FromContour || !point(v) ||
                    Distance(new(0,0),v) is <=0 or >1 ||
                    Math.Abs(v.X*(w.End.X-w.Start.X)+v.Y*(w.End.Y-w.Start.Y))>Tolerance) ||
                Distance(w.Start,w.End)<.01 || w.AdjacentId==w.RoomId || !Enum.IsDefined(w.Form) ||
                (type.Category==WallCategory.Interior
                    ? w.Form==WallForm.Partition ? w.AdjacentId!=null : w.AdjacentId==null || !rooms.ContainsKey(w.AdjacentId)
                    : w.AdjacentId!=null || w.Form!=WallForm.Full) ||
                (w.HeightM is double height && (!(height is >=.1 and <=12) ||
                    height>rooms[w.RoomId].HeightM || w.AdjacentId is {} other && height>rooms[other].HeightM)) ||
                w.Form==WallForm.Low && w.HeightM==null ||
                w.Form==WallForm.Partition && !RoomContour.ContainsSegment(rooms[w.RoomId],w.Start,w.End))
                throw new InvalidDataException("Wandtyp, Länge und zugeordnete Räume prüfen · "+w.Id);
        }
        foreach(var group in p.Openings.GroupBy(o=>o.WallId))
        {
            if(!walls.TryGetValue(group.Key,out var wall))throw new InvalidDataException("Öffnung ohne Wand.");
            double end=0;
            double height=wall.HeightM??(wall.AdjacentId!=null
                ?Math.Min(rooms[wall.RoomId].HeightM,rooms[wall.AdjacentId].HeightM):rooms[wall.RoomId].HeightM);
            foreach(var o in group.OrderBy(o=>o.OffsetM))
            {
                if(wall.Form==WallForm.OpenBoundary || !Enum.IsDefined(o.Kind) || !double.IsFinite(o.OffsetM) || o.OffsetM<0 || o.OffsetM<end-Tolerance || !Validation.Positive(o.WidthM) ||
                    o.OffsetM+o.WidthM>Distance(wall.Start,wall.End)+Tolerance ||
                    !(o.SillM>=0 && o.HeightM>0 && o.SillM+o.HeightM<=height+Tolerance) || o.U is not (>=.1 and <=10))
                    throw new InvalidDataException("Breite, Höhe, Lage und Überlappungen der Öffnung prüfen · "+o.Id);
                end=o.OffsetM+o.WidthM;
            }
        }
        foreach(var z in p.Zones)
        {
            if(!Enum.IsDefined(z.Obstacle)||z.SetbackM is not (>=0 and <=100) ||
                z.Kind!=FloorZoneKind.Exclusion&&(z.Obstacle!=ObstacleKind.Unspecified||z.SetbackM!=0))
                throw new InvalidDataException("Schutzabstand und Hindernisart der Aussparung prüfen · "+z.Id);
            if(!point(new(z.Area.X,z.Area.Y)) || z.Area.Width is not (>=.1 and <=100) || z.Area.Height is not (>=.1 and <=100) ||
                !Enum.IsDefined(z.Kind) || z.RoomId!=null && !rooms.ContainsKey(z.RoomId) ||
                z.Kind is FloorZoneKind.Perimeter or FloorZoneKind.Heating && z.RoomId==null ||
                z.Kind==FloorZoneKind.Perimeter && z.PitchM is not (>=.12 and <=.35))
                throw new InvalidDataException("Lage, Raum und Verlegeabstand der Zone prüfen · "+z.Id);
            if(z.Contour is {} loop)
            {
                var panels=RoomContour.Panels(RoomContour.Create(loop));
                if(panels.Length==0 || RoomContour.Bounds(loop)!=z.Area)
                    throw new InvalidDataException("Zone muss aus rechtwinkligen Flächen bestehen · "+z.Id);
                if(z.RoomId is {} roomId && panels.Any(panel=>
                    Math.Abs(panel.Area-rooms[roomId].Outline.Sum(panel.Overlap))>1e-7))
                    throw new InvalidDataException("Zone liegt außerhalb des zugeordneten Raums · "+z.Id);
            }
        }
        foreach(var (first,second) in p.Zones.SelectMany((a,i)=>p.Zones.Skip(i+1).Select(b=>(a,b))))
        {
            // Existing files may contain layered rectangular zones. Polygon edits
            // use disjoint classes and cannot reintroduce those overlaps.
            if(first.Contour==null && second.Contour==null || first.Area.Overlap(second.Area)<=Tolerance)continue;
            if(first.Regions.Any(rectangle=>second.Regions.Any(other=>rectangle.Overlap(other)>Tolerance)))
                throw new InvalidDataException($"Zonen {first.Id} und {second.Id} überlappen. Gemeinsame Kanten sind zulässig.");
        }
    }

    public static PlanPiece[] HeatingPieces(FloorBuilding building,FloorRoom room)
    {
        var zones=building.Plan?.Zones.Where(z=>z.Kind==FloorZoneKind.Exclusion||z.RoomId==null||z.RoomId==room.Id)??[];
        var explicitHeating=zones.Where(z=>z.Kind==FloorZoneKind.Heating).ToArray();
        var pieces=explicitHeating.Length==0
            ?room.HeatingAreas.Select(a=>new PlanPiece(a,null)).ToList()
            :explicitHeating.Concat(zones.Where(z=>z.Kind==FloorZoneKind.Perimeter))
                .SelectMany(z=>z.Regions).Select(b=>new PlanPiece(b,null)).ToList();
        double strip=4*building.PitchM.Min();
        if(explicitHeating.Length==0 && room.Outline.Length==0 && room.Contour is {} loop)
            pieces=PanelGeometry.Inscribe(loop,strip).Select(b=>new PlanPiece(b,null)).ToList();
        if(building.Plan==null)return [..pieces];
        zones=zones.Where(z=>z.Kind!=FloorZoneKind.Heating);
        var walls=building.Plan.Walls.Where(w=>(w.RoomId==room.Id||w.AdjacentId==room.Id) &&
            (w.Form==WallForm.Partition || w.FromContour && w.Form is WallForm.Full or WallForm.Low));
        zones=walls.SelectMany(w=>PanelGeometry.Footprint(building.Plan,w,room.Id,strip)).Concat(zones);
        foreach(var (zone,b) in zones.OrderBy(z=>z.Kind==FloorZoneKind.Perimeter?1:0)
            .SelectMany(z=>z.ProtectedRegions.Select(rect=>(z,rect))))
        {
            var next=new List<PlanPiece>();
            foreach(var piece in pieces)
            {
                var a=piece.Area;
                if(a.Overlap(b)<Tolerance){next.Add(piece);continue;}
                double x=Math.Max(a.X,b.X),y=Math.Max(a.Y,b.Y);
                double right=Math.Min(a.X+a.Width,b.X+b.Width),bottom=Math.Min(a.Y+a.Height,b.Y+b.Height);
                void Add(double px,double py,double w,double h,double? maxPitch)
                {
                    if(w>Tolerance && h>Tolerance)next.Add(new(new(px,py,w,h),maxPitch));
                }
                Add(a.X,a.Y,a.Width,y-a.Y,piece.MaxPitchM);
                Add(a.X,bottom,a.Width,a.Y+a.Height-bottom,piece.MaxPitchM);
                Add(a.X,y,x-a.X,bottom-y,piece.MaxPitchM);
                Add(right,y,a.X+a.Width-right,bottom-y,piece.MaxPitchM);
                if(zone.Kind==FloorZoneKind.Perimeter)
                    Add(x,y,right-x,bottom-y,Math.Min(piece.MaxPitchM??.35,zone.PitchM!.Value));
            }
            if(next.Count>200)throw new InvalidDataException("Zu viele Teilflächen durch überlagerte Zonen · "+room.Name);
            pieces=next;
        }
        return PanelGeometry.Merge(pieces);
    }

    internal static (double Wall,double Openings,double Adjacent,double Soil,double Unheated) Transmission(FloorBuilding b,FloorRoom r,double baseM)
    {
        double d=b.OutsideC;
        var plan=b.Plan;
        // A typed envelope replaces the legacy exterior list. Legacy partitions remain until their room pair is explicitly modelled.
        double openingW=plan==null?r.Exterior.Sum(f=>f.OpeningAreaM2)*b.OpeningUw*(r.SetpointC-d):0;
        double wallW=plan==null?r.Exterior.Sum(f=>(Distance(f.Start,f.End)*r.HeightM-f.OpeningAreaM2)*(r.SetpointC-d)/b.Wall.Resistance):0;
        double adjacent=0,soil=0,unheated=0;
        double Interior(string other,double length)
        {
            var neighbour=b.Rooms.Single(x=>x.Id==other);
            return length*Math.Min(r.HeightM,neighbour.HeightM)*(r.SetpointC-neighbour.SetpointC)*b.PartitionU;
        }
        foreach(var partition in b.Partitions.Where(p=>p.A==r.Id||p.B==r.Id))
        {
            bool typed=plan?.Walls.Any(w=>w.RoomId==partition.A&&w.AdjacentId==partition.B ||
                w.RoomId==partition.B&&w.AdjacentId==partition.A)==true;
            if(!typed)adjacent+=Interior(partition.A==r.Id?partition.B:partition.A,partition.LengthM);
        }
        if(plan==null)return (wallW,openingW,adjacent,soil,unheated);
        foreach(var wall in plan.Walls.Where(w=>w.Form!=WallForm.Partition && (w.RoomId==r.Id||w.AdjacentId==r.Id)))
        {
            var openings=plan.Openings.Where(o=>o.WallId==wall.Id).ToArray();
            var neighbourId=wall.RoomId==r.Id?wall.AdjacentId:wall.RoomId;
            var neighbour=b.Rooms.FirstOrDefault(x=>x.Id==neighbourId);
            bool open=wall.Form!=WallForm.Full || wall.HeightM!=null || openings.Any(o=>o.Kind==OpeningKind.Passage);
            if(open)
            {
                if(neighbour==null || neighbour.SetpointC!=r.SetpointC)
                    throw new InvalidDataException($"Offene Verbindung an Wand {wall.Id}: Angrenzende Bereiche mit unterschiedlichen Solltemperaturen erfordern ein Luftaustauschmodell. Für einen offenen Raum ein gemeinsames Temperaturniveau erfassen.");
                continue;
            }

            double height=Math.Min(r.HeightM,neighbour?.HeightM??r.HeightM);
            var first=SlopingRoom.Space(b,r);
            var second=neighbour==null?null:SlopingRoom.Space(b,neighbour);
            if(first!=null||second!=null)
            {
                double here=first!=null?SlopingRoom.Height(first,wall,r,openings):r.HeightM;
                double there=second!=null?SlopingRoom.Height(second,wall,neighbour!,openings):neighbour?.HeightM??here;
                if(Math.Abs(here-there)>1e-7)
                    throw new InvalidDataException("Unterschiedliche Deckenkanten an gemeinsamer Wand · "+wall.Id);
                height=here;
            }
            double length=Distance(wall.Start,wall.End);
            double openingArea=openings.Sum(o=>o.WidthM*o.HeightM);
            double heatTransfer=openings.Sum(o=>o.U*o.WidthM*o.HeightM);
            double resistance=plan.WallTypes.Single(t=>t.Id==wall.TypeId).Assembly.Resistance;
            if(neighbour!=null)
            {
                adjacent+=((length*height-openingArea)/resistance+heatTransfer)*(r.SetpointC-neighbour.SetpointC);
                continue;
            }

            if(wall.Unheated is {} space)
            {
                unheated+=((length*height-openingArea)/resistance+heatTransfer)*(r.SetpointC-space.TemperatureC);
                continue;
            }
            double buried=0;
            if(wall.Terrain is {} terrain)
            {
                double Elevation(double offset)=>terrain.StartElevationM+(terrain.EndElevationM-terrain.StartElevationM)*offset/length;
                foreach(var opening in openings)
                    if(Math.Max(Elevation(opening.OffsetM),Elevation(opening.OffsetM+opening.WidthM))>baseM+opening.SillM+Tolerance)
                        throw new InvalidDataException($"Öffnung {opening.Id} schneidet das Gelände. Laibung und Geländekontakt prüfen.");
                buried=EnvelopeGeometry.SplitWall(length,baseM,height,terrain).SoilAreaM2;
            }
            else if(baseM<0)
                throw new InvalidDataException($"Für Kelleraußenwand {wall.Id} fehlt der Geländekontakt. Im Grundriss Geländehöhen an beiden Wandenden erfassen.");
            wallW+=Math.Max(0,length*height-openingArea-buried)/resistance*(r.SetpointC-d);
            openingW+=heatTransfer*(r.SetpointC-d);
            soil+=buried/resistance*(r.SetpointC-b.GroundC);
        }
        return (wallW,openingW,adjacent,soil,unheated);
    }
}
