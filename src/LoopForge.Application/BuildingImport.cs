using LoopForge.Core;

namespace LoopForge.Application;

// GEO-001, LOAD-001/002. Produce a proposal only. The original source inventory is retained.
public static class BuildingImport
{
    public static (FloorBuilding Candidate,string[] Notes) Propose(FloorBuilding current)
    {
        if(current.EnvelopeSource is not { Constructions: {} data } source || current.Plan is not {} plan)
            throw new InvalidDataException("Schichten fehlen. Raumdaten mit der aktuellen Revit-Version neu erfassen.");
        var notes=new List<string>();
        var parts=data.ToDictionary(x=>x.ElementId);
        AssemblyInput Use(AssemblyInput existing,ConstructionSource part,string label)
        {
            bool complete=part.Layers.Length>0 && part.Layers.All(l=>l.ThicknessM>0 && l.ConductivityWMK>0);
            if(!complete && part.UWm2K==null){notes.Add(label+" · Daten fehlen, bisheriger Aufbau bleibt.");return existing;}
            notes.Add($"{label} · {part.Name} · "+(part.UWm2K is double u?$"U = {u:G4} W/(m²·K)":"Schichten mit bisherigen Übergangswiderständen")+
                (complete?"":" · Schichten bleiben Annahmen"));
            return new AssemblyInput(part.Name,existing.BoundaryM2KW,complete?
                part.Layers.Select(l=>new Layer(l.Material,l.ThicknessM,l.ConductivityWMK!.Value)).ToArray():existing.Layers)
                {ReviewedUWm2K=part.UWm2K};
        }
        AssemblyInput Horizontal(string side,AssemblyInput existing,string name)
        {
            var faces=source.Faces.Where(f=>f.Side==side).ToArray();
            if(current.Rooms.All(r=>faces.Any(f=>f.RoomId==r.Id)) &&
                faces.All(f=>f.Host!=null && parts.ContainsKey(f.Host.Id)) &&
                faces.Select(f=>f.Host!.TypeId).Distinct().Count()==1)
                return Use(existing,parts[faces[0].Host!.Id],name);
            notes.Add(name+" · Zuordnung fehlt oder ist uneinheitlich. Manuell prüfen.");
            return existing;
        }
        var types=plan.WallTypes.Select(t=>{
            var ids=plan.Walls.Where(w=>w.TypeId==t.Id).Select(w=>w.ModelHostId).OfType<string>().ToArray();
            if(ids.Length==0 || !parts.TryGetValue(ids[0],out var part))return t;
            return t with { Assembly=Use(t.Assembly,part,t.Id) };
        }).ToArray();
        var openings=plan.Openings.ToList();
        foreach(var insert in source.Inserts)
        {
            if(!parts.TryGetValue(insert.Id,out var part) || part.Opening is not { WidthM:>0,HeightM:>0,SillM:>=0 } o ||
                part.UWm2K is not (>=.1 and <=10))
            {notes.Add(insert.Name+" · Maße oder U-Wert fehlen. Öffnung manuell prüfen.");continue;}
            var candidates=new List<WallOpening>();
            foreach(var wall in plan.Walls.Where(w=>w.ModelHostId==insert.ParentWallId))
            {
                double length=BuildingGeometry.Distance(wall.Start,wall.End);
                double along=((o.Centre.X-wall.Start.X)*(wall.End.X-wall.Start.X)+
                    (o.Centre.Y-wall.Start.Y)*(wall.End.Y-wall.Start.Y))/length;
                double start=along-o.WidthM.Value/2;
                if(start<0 || start+o.WidthM.Value>length)continue;
                var id="O-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(insert.Id)))[..16];
                candidates.Add(new(id,wall.Id,o.Kind,start,o.WidthM.Value,o.HeightM.Value,part.UWm2K.Value){SillM=o.SillM.Value});
            }
            if(candidates.Count!=1){notes.Add(insert.Name+" · Keine eindeutige Wand. Manuell prüfen.");continue;}
            var candidate=candidates.Single();
            if(openings.Any(o=>o.Id==candidate.Id)){notes.Add(insert.Name+" · Bereits vorhanden. Maße und U-Wert prüfen.");continue;}
            if(openings.Any(o=>o.WallId==candidate.WallId && o.OffsetM<candidate.OffsetM+candidate.WidthM &&
                candidate.OffsetM<o.OffsetM+o.WidthM)){notes.Add(insert.Name+" · Überlappung. Manuell prüfen.");continue;}
            openings.Add(candidate);
            notes.Add($"{insert.Name} · {candidate.WidthM:G4} × {candidate.HeightM:G4} m · U = {candidate.U:G4} W/(m²·K)");
        }
        var next=current with {ReviewedModelAssumptions=false,Roof=Horizontal("Top",current.Roof,"Oben"),
            Ground=Horizontal("Bottom",current.Ground,"Unten"),Plan=plan with {WallTypes=types,Openings=[..openings]}};
        BuildingFloor.Preview(next);
        return (next,[..notes]);
    }
}
