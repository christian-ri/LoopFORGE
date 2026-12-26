namespace LoopForge.Core;

public record StoreyHeatLoad(string Id, string Name, double BaseM, BuildingFloorResult Study);
public record BuildingBalance(double TransmissionW, double AirW, double PickupW)
{
    public double SteadyW => Math.Max(0,TransmissionW + AirW);
    public double TotalW => Math.Max(0,TransmissionW + AirW + PickupW);
}

public record BuildingHeatLoadResult(FloorBuilding Input, StoreyHeatLoad[] Storeys)
{
    public BuildingBalance? Balance
    {
        get
        {
            var rooms=Storeys.SelectMany(s=>s.Study.Rooms).ToArray();
            if (rooms.Length==0 || rooms.Any(r=>r.EnvelopeWarning!=null)) return null;
            // Paired room transfers are internal. Clamp only after summing signed boundary terms.
            var result=new BuildingBalance(rooms.Sum(r=>r.Loss.TransmissionW),
                rooms.Sum(r=>r.Loss.AirW),rooms.Sum(r=>r.Loss.PickupW));
            if (!double.IsFinite(result.TotalW)) throw new InvalidDataException("Gebäudebilanz außerhalb des Zahlenbereichs.");
            return result;
        }
    }

    public int RoomsWithOpenAllowances=>Storeys.Sum(s=>s.Study.Rooms.Count(r=>r.MissingBridge || r.MissingPickup));
    public double RoomTargetsW => Storeys.Sum(level => level.Study.Rooms.Sum(room => room.DesignLoadW));
}

public static class BuildingHeatLoad
{
    const double GeometryTolerance = 1e-8;

    public static BuildingHeatLoadResult Calculate(FloorBuilding project) => Evaluate(project,false);

    public static BuildingHeatLoadResult CalculateChecked(FloorBuilding project) => Evaluate(project,true);

    static BuildingHeatLoadResult Evaluate(FloorBuilding project,bool review)
    {
        if (review && project.Site==null)
            throw new InvalidDataException("Unter Standort und Klima Ort und Quelle der Außentemperatur ergänzen.");
        if(review && !IfcReview.Current(project))
            throw new InvalidDataException(IfcReview.Message);
        if(review && project.EnvelopeSource!=null && !project.ReviewedModelAssumptions &&
            project.Rooms.Any(r=>r.ExternalLoad==null))
            throw new InvalidDataException("Unter Standort & Klima die Revit-Hülle, Öffnungen und Randbedingungen prüfen.");
        var layout = project.Layout ?? BuildingLayout.Default();
        layout.Validate();
        if (layout.Roof.Kind != RoofKind.Flat || layout.Roof.Dormers != 0)
            throw new InvalidDataException("Für Dachschrägen und Gauben fehlen thermische Dachflächen. Eine Heizlastabschätzung ist derzeit für Flachdächer verfügbar.");

        var levels = layout.Levels.OrderBy(level => level.BaseM)
            .Select(level => (Level: level, Plan: layout.Project(project, level.Id))).ToArray();
        foreach (var level in levels)
        {
            BuildingFloor.Check(level.Plan);
            if (level.Plan.Rooms.Length == 0)
                throw new InvalidDataException($"Geschoss „{level.Level.Name}“ enthält keine Räume. Raumgeometrie ergänzen oder leeres Geschoss entfernen.");
            if (level.Level.BaseM<0 && level.Plan.Plan==null && level.Plan.Rooms.Any(room=>room.Exterior.Length>0))
                throw new InvalidDataException($"Kellergeschoss „{level.Level.Name}“ benötigt typisierte Außenwände und Geländehöhen.");
            if (levels.Length > 1 && level.Plan.Rooms.Any(room => room.Outline.Length == 0))
                throw new InvalidDataException($"Geschoss „{level.Level.Name}“ enthält schräge Raumkanten. Die Deckenüberschneidung benötigt derzeit rechtwinklige Raumflächen.");
        }

        var warnings=new Dictionary<(string Level,string Room),string>();
        if (review)
        {
            var errors=new List<string>();
            foreach (var (level,plan) in levels)
            {
                foreach (var issue in EnvelopeReview.Inspect(plan).DistinctBy(i=>i.RoomId))
                {
                    var room=plan.Rooms.Single(r=>r.Id==issue.RoomId);
                    string message=level.Name+" · "+issue.Describe(room);
                    bool example=room.AllowApproximateEnvelope && room.ModelElement==null &&
                        room.Contour==null && plan.Partitions.Any(p=>p.A==room.Id || p.B==room.Id);
                    if (room.ExternalLoad==null && !example) errors.Add(message);
                    warnings[(level.Id,room.Id)]=message;
                }
            }
            if (errors.Count>0) throw new InvalidDataException(string.Join(Environment.NewLine,errors));
        }

        double Overlap(FloorRoom a, FloorRoom b) =>
            a.Outline.Sum(rectangle => b.Outline.Sum(other => rectangle.Overlap(other)));
        bool Contact(BuildingStorey below, BuildingStorey above) =>
            Math.Abs(below.BaseM + below.HeightM - above.BaseM) <= GeometryTolerance;

        var result = new List<StoreyHeatLoad>();
        for (int i = 0; i < levels.Length; i++)
        {
            var (level, plan) = levels[i];
            FloorRoom[] below = i > 0 && Contact(levels[i-1].Level,level) ? levels[i-1].Plan.Rooms : [];
            FloorRoom[] above = i+1 < levels.Length && Contact(level,levels[i+1].Level) ? levels[i+1].Plan.Rooms : [];
            var rooms = new List<RoomFloor>();
            foreach (var room in plan.Rooms)
            {
                double floorArea = room.FloorAreaM2, ceilingArea = floorArea;
                double vertical = 0;
                var contacts=new List<LowerContact>();
                foreach (var (neighbours, upper) in new[] { (below,false), (above,true) })
                foreach (var neighbour in neighbours)
                {
                    double shared = Overlap(room, neighbour);
                    if (shared <= GeometryTolerance) continue;
                    if (upper) ceilingArea -= shared;
                    else floorArea -= shared;
                    double difference = room.SetpointC - neighbour.SetpointC;
                    if(!upper)contacts.Add(new(neighbour.Id,neighbour.Outline,neighbour.SetpointC,
                        difference*(project.InterstoreyU??0)));
                    if (difference == 0) continue;
                    if (project.InterstoreyU is not double u)
                        throw new InvalidDataException($"Zwischen „{room.Name}“ und „{neighbour.Name}“ liegen unterschiedliche Solltemperaturen. Unter Eingaben den U-Wert der Geschossdecke ergänzen.");
                    vertical += shared * u * difference;
                }
                ceilingArea = Math.Max(0, ceilingArea);
                floorArea = Math.Max(0, floorArea);
                var loss = BuildingFloor.ScreeningLoss(plan,room,level.BaseM,ceilingArea,
                    level.BaseM <= 0 ? floorArea : 0, level.BaseM > 0 ? floorArea : 0, vertical);
                loss=loss with {LowerContacts=[..contacts]};
                var row = new RoomFloor(room,loss,[],0) {
                    PlannedFloorLossW=FloorAccounting.Credit(loss,BuildingGeometry.HeatingPieces(plan,room).Select(p=>p.Area)),
                    EnvelopeWarning=warnings.GetValueOrDefault((level.Id,room.Id)),
                    HeatedFloorFraction=BuildingFloor.HeatedFraction(plan,room)
                };
                rooms.Add(room.Heating==null?row:row with {HeatingResult=RoomHeatingDesign.Evaluate(plan,row)});
            }
            result.Add(new(level.Id,level.Name,level.BaseM,new(plan,[..rooms],null,null)));
        }
        return new(project,[..result]);
    }
}
