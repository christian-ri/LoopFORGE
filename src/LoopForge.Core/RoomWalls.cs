using System.Security.Cryptography;
using System.Text;

namespace LoopForge.Core;

public static class RoomWalls
{
    readonly record struct Edge(Point A, Point B)
    {
        public double Length => BuildingGeometry.Distance(A,B);
        public bool Contains(Point p) => RoomContour.On(p,A,B);
        public bool Covers(Edge e) => Contains(e.A) && Contains(e.B);
        public Point Mid => new((A.X+B.X)/2,(A.Y+B.Y)/2);
        public static Edge Sorted(Point a,Point b) => a.X<b.X || a.X==b.X && a.Y<=b.Y ? new(a,b) : new(b,a);
    }

    /// <summary>Build a single physical wall for each shared contour segment.</summary>
    public static BuildingPlan Rebuild(FloorBuilding building)
    {
        var plan=BuildingGeometry.FromLegacy(building);
        var contours=building.Rooms.Where(r=>r.Contour!=null).SelectMany(r=>
            RoomContour.Edges(r.Contour!).Select(e=>(Room:r.Id,Edge:Edge.Sorted(e.Start,e.End)))).ToArray();
        var legacy=building.Rooms.Where(r=>r.Contour==null).ToArray();
        var prior=plan.Walls.ToDictionary(w=>w.Id,w=>new Edge(w.Start,w.End),StringComparer.Ordinal);
        // Keep legacy room boundaries in the cuts so the exposed end of an edge can be split accurately.
        var points=contours.SelectMany(e=>new[]{e.Edge.A,e.Edge.B})
            .Concat(legacy.SelectMany(r=>r.Outline.SelectMany(RoomContour.Rectangle)))
            .Concat(prior.Values.SelectMany(e=>new[]{e.A,e.B}))
            .Concat(plan.Walls.Where(w=>w.FaceOffsetM!=null)
                .SelectMany(w=>new[]{w.Face(1),w.Face(-1)}).SelectMany(e=>new[]{e.Start,e.End}))
            .Distinct().ToArray();
        IEnumerable<Edge> Split(Edge edge)
        {
            var cuts=points.Where(edge.Contains).OrderBy(p=>BuildingGeometry.Distance(edge.A,p)).ToArray();
            return cuts.Zip(cuts.Skip(1),Edge.Sorted);
        }
        var segments=contours.SelectMany(c=>Split(c.Edge)).Distinct().Where(e=>e.Length>1e-8).ToArray();
        // Preserve the single thermal wall while sketching elsewhere on an imported level.
        foreach(var paired in plan.Walls.Where(w=>w.FaceOffsetM!=null))
        {
            foreach(int side in new[]{1,-1})
            {
                var face=paired.Face(side);
                var edge=Edge.Sorted(face.Start,face.End);
                var owner=side==1?paired.RoomId:paired.AdjacentId;
                var match=segments.Where(e=>e.Covers(edge) && edge.Covers(e) &&
                    contours.Any(c=>c.Room==owner && c.Edge.Covers(e))).ToArray();
                if(match.Length!=1)throw new InvalidDataException("IFC-Innenwand zuerst prüfen. Die Änderung verschiebt oder teilt ihre Raumkante.");
                segments=segments.Except(match).ToArray();
            }
        }
        var sourceMap=new Dictionary<string,List<PlanWall>>(StringComparer.Ordinal);
        var walls=new List<PlanWall>();
        foreach(var edge in segments)
        {
            if(edge.Length<.01)throw new InvalidDataException("Raumkanten erzeugen einen Wandrest unter 1 cm. Fangpunkte prüfen.");
            var owners=contours.Where(e=>e.Edge.Covers(edge)).Select(e=>e.Room).Distinct().Order(StringComparer.Ordinal).ToList();
            double nx=(edge.B.Y-edge.A.Y)/edge.Length*.000001;
            double ny=(edge.A.X-edge.B.X)/edge.Length*.000001;
            var middle=edge.Mid;
            bool Inside(PlanBox b,Point p)=>p.X>b.X && p.X<b.X+b.Width && p.Y>b.Y && p.Y<b.Y+b.Height;
            owners.AddRange(legacy.Where(r=>r.Outline.Any(b=>Inside(b,new(middle.X+nx,middle.Y+ny)) ||
                Inside(b,new(middle.X-nx,middle.Y-ny)))).Select(r=>r.Id));
            if(owners.Count>2)throw new InvalidDataException("Mehr als zwei Räume treffen auf dieselbe Wand.");
            string room=owners[0];
            string? adjacent=owners.Skip(1).FirstOrDefault();
            var category=adjacent==null?WallCategory.Exterior:WallCategory.Interior;
            var matched=plan.Walls.Where(w=>w.Form!=WallForm.Partition && prior[w.Id].Covers(edge)).ToArray();
            if(matched.Length>1)throw new InvalidDataException("Mehrere vorhandene Wände liegen auf derselben Raumkante.");
            var former=matched.SingleOrDefault();
            if(adjacent!=null && former?.Unheated!=null)
                throw new InvalidDataException("Die Raumkante berührt eine Wand zu einem unbeheizten Raum. Zuordnung zuerst prüfen.");
            if(adjacent!=null && former?.Terrain!=null)
                throw new InvalidDataException("Die Raumkante berührt eine Wand mit Geländekontakt. Geländezuordnung zuerst prüfen.");
            bool unchanged=former!=null && Edge.Sorted(former.Start,former.End)==edge;
            string type=former!=null && plan.WallTypes.Single(t=>t.Id==former.TypeId).Category==category
                ?former.TypeId:plan.WallTypes.First(t=>t.Category==category).Id;
            var wall=new PlanWall(unchanged?former!.Id:Key(edge),type,room,adjacent,
                unchanged?former!.Start:edge.A,unchanged?former!.End:edge.B)
            {
                FromContour=true,
                Form=adjacent!=null?former?.Form??WallForm.Full:WallForm.Full,
                HeightM=adjacent!=null?former?.HeightM:null,
                Unheated=adjacent==null ? former?.Unheated : null,
                Terrain=adjacent==null && former?.Terrain is {} terrain ? ClipTerrain(former,edge,unchanged,terrain) : null
            };
            walls.Add(wall);
            if(former!=null)
            {
                if(!sourceMap.TryGetValue(former.Id,out var children)) sourceMap.Add(former.Id,children=[]);
                children.Add(wall);
            }
        }
        foreach(var wall in plan.Walls.Where(w=>!w.FromContour))
        {
            if(!sourceMap.TryGetValue(wall.Id,out var children))
            {
                walls.Add(wall);
                continue;
            }
            if(Math.Abs(prior[wall.Id].Length-children.Sum(w=>BuildingGeometry.Distance(w.Start,w.End)))>1e-7)
                throw new InvalidDataException("Eine Raumkante überdeckt nur einen Teil einer manuell gezeichneten Wand. Wand zuerst teilen.");
        }
        var openings=new List<WallOpening>();
        foreach(var opening in plan.Openings)
        {
            if(!sourceMap.TryGetValue(opening.WallId,out var children))
            {
                if(walls.Any(w=>w.Id==opening.WallId))openings.Add(opening);
                else throw new InvalidDataException("Die Änderung würde eine vorhandene Öffnung entfernen. Öffnung zuerst prüfen.");
                continue;
            }
            var old=plan.Walls.Single(w=>w.Id==opening.WallId);
            var first=BuildingGeometry.Along(old,opening.OffsetM);
            var last=BuildingGeometry.Along(old,opening.OffsetM+opening.WidthM);
            var host=children.SingleOrDefault(w=>new Edge(w.Start,w.End).Contains(first) && new Edge(w.Start,w.End).Contains(last))
                ??throw new InvalidDataException("Raumkante teilt eine vorhandene Öffnung. Öffnung zuerst versetzen.");
            openings.Add(opening with {WallId=host.Id,OffsetM=Math.Min(
                BuildingGeometry.Distance(host.Start,first),BuildingGeometry.Distance(host.Start,last))});
        }
        return plan with {Walls=[..walls],Openings=[..openings]};

    }

    static WallTerrain ClipTerrain(PlanWall old,Edge edge,bool unchanged,WallTerrain terrain)
    {
        if(unchanged)return terrain;
        double length=BuildingGeometry.Distance(old.Start,old.End);
        double Z(Point p)=>terrain.StartElevationM+(terrain.EndElevationM-terrain.StartElevationM)*
            BuildingGeometry.Distance(old.Start,p)/length;
        return new(Z(edge.A),Z(edge.B));
    }

    public static string SegmentId(Point a,Point b)=>Key(Edge.Sorted(a,b));

    static string Key(Edge e)
    {
        string fixedCoordinates=FormattableString.Invariant($"{e.A.X:G17},{e.A.Y:G17},{e.B.X:G17},{e.B.Y:G17}");
        return "C-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fixedCoordinates)))[..20];
    }
}
