using LoopForge.Core;

namespace LoopForge.Application;

// RAD-001. A catalog rating alone never qualifies an operating point.
public static class RadiatorChoices
{
    public record Choice(EmitterInput Input,double? Watts,string Text);

    public static double Required(RoomFloor room,string? replace=null) =>
        Math.Max(0,room.RadiatorTargetW-(room.HeatingResult?.Duties.Where(x=>x.Id!=replace).Sum(x=>x.CapacityW??0)??0));

    public static IEnumerable<Choice> Options(FloorBuilding project,FloorRoom room,string query,int count,
        double? need,bool matchesOnly)
    {
        if(count is <1 or >40)throw new InvalidDataException("Anzahl zwischen 1 und 40 eingeben.");
        var words=query.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<Choice> Enumerate()
        {
            foreach(var entry in project.Rooms.SelectMany(r=>r.Heating?.Groups()??[]).Select(g=>g.Input).Distinct())
            {
                if(entry.Resolve(0).Radiator is not {} p)continue;
                string label=$"Projekt · {p.ProductId} · {entry.WidthM*1000:0} × {entry.HeightM*1000:0} mm";
                if(words.All(w=>label.Contains(w,StringComparison.OrdinalIgnoreCase)))
                    yield return Make(entry,p,label);
            }
            // Filter before allocating text for the remaining catalog rows.
            foreach(var p in PanelLibrary.Find(query))
            {
                if(matchesOnly && PanelConversion.Grid(p)==null)continue;
                var input=p.Select(count,false);
                var curve=input.Resolve(0).Radiator;
                yield return Make(input,curve,p.Label+" (Nennleistung)");
            }
        }
        Choice Make(EmitterInput input,RadiatorSelection? curve,string label)
        {
            double? watts=curve==null?null:RoomHeatingDesign.Capacity(curve,project.FlowC,project.ReturnC,room.SetpointC,input.Catalog?.Audit?.LocalGrid)*count;
            return new(input with {Count=count},watts,(watts is double w?$"{w:N0} W gesamt":curve==null?input.Catalog?.Audit?.Note??"Bereich fehlt":"Betriebspunkt offen")+"   ·   "+label);
        }
        var options=Enumerate();
        if(matchesOnly)return need is >0?options.Where(x=>x.Watts>=need).OrderBy(x=>x.Watts):[];
        return options;
    }
}
