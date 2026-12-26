namespace LoopForge.Core;

public record EnvelopeIssue(string RoomId, Point Start, Point End, string Reason)
{
    public string Describe(FloorRoom room) =>
        FormattableString.Invariant($"{room.Name} ({RoomId}) · ({Start.X:G6}, {Start.Y:G6}) → ({End.X:G6}, {End.Y:G6}) m · {Reason}");
}

public static class EnvelopeReview
{
    const double Tolerance = 1e-8;
    record Segment(string Owner, string? Other, Point A, Point B)
    {
        public bool Contains(Point p) => RoomContour.On(p,A,B);
        public bool Covers(Point a,Point b) => Contains(a) && Contains(b);
    }

    // Split at all collinear endpoints. Two box edges belonging to one room form an internal seam.
    public static EnvelopeIssue[] Inspect(FloorBuilding plan)
    {
        var edges = new List<Segment>();
        foreach (var room in plan.Rooms)
        {
            IEnumerable<Point[]> loops = room.Contour is {} contour ? [contour] : room.Outline.Select(RoomContour.Rectangle);
            foreach (var (a,b) in loops.SelectMany(RoomContour.Edges))
                edges.Add(new(room.Id,null,a,b));
        }
        // One thermal wall can border two distinct, parallel IFC clear faces.
        static IEnumerable<Segment> Faces(PlanWall w)
        {
            if(w.FaceOffsetM==null)yield return new(w.RoomId,w.AdjacentId,w.Start,w.End);
            else
            {
                var a=w.Face(1);var b=w.Face(-1);
                yield return new(w.RoomId,null,a.Start,a.End);
                yield return new(w.AdjacentId!,null,b.Start,b.End);
            }
        }
        var walls = plan.Plan is {} typed
            ? typed.Walls.Where(w=>w.Form!=WallForm.Partition)
                .SelectMany(Faces).ToArray()
            : plan.Rooms.SelectMany(r=>r.Exterior.Select(f=>new Segment(r.Id,null,f.Start,f.End))).ToArray();
        var segments = edges.Concat(walls).ToArray();
        var points = segments.SelectMany(s=>new[]{s.A,s.B}).Distinct().ToArray();
        var issues = new List<EnvelopeIssue>();
        foreach (var segment in segments)
        {
            var cuts = points.Where(segment.Contains).OrderBy(p=>BuildingGeometry.Distance(segment.A,p)).ToArray();
            foreach (var (a,b) in cuts.Zip(cuts.Skip(1)))
            {
                if (BuildingGeometry.Distance(a,b)<=Tolerance) continue;
                var owners = edges.Where(e=>e.Covers(a,b)).GroupBy(e=>e.Owner)
                    .Where(g=>g.Count()==1).Select(g=>g.Key).ToArray();
                var matches = walls.Where(w=>w.Covers(a,b)).ToArray();
                if (owners.Length==0 && matches.Length==0) continue;
                bool valid = matches.Length==1 && owners.Contains(matches[0].Owner) &&
                    (matches[0].Other is {} other ? owners.Length==2 && owners.Contains(other) : owners.Length==1);
                if (valid) continue;
                string reason = matches.Length switch
                {
                    0 => "Wand an dieser Raumkante ergänzen.",
                    >1 => "Überlagerte Wände entfernen.",
                    _ => "Wandlage und Zuordnung der Nachbarräume prüfen."
                };
                foreach (string id in owners.Concat(matches.Select(w=>w.Owner)).Concat(matches.Select(w=>w.Other).OfType<string>()).Distinct())
                    if (!issues.Any(i=>i.RoomId==id && (i.Start==a && i.End==b || i.Start==b && i.End==a)))
                        issues.Add(new(id,a,b,reason));
            }
        }
        return issues.ToArray();
    }
}
