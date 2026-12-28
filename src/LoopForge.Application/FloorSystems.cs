using LoopForge.Core;

namespace LoopForge.Application;

// UFH-019. One immutable room/level edit. The building still owns the common tube and pitch list.
public static class FloorSystems
{
    public static SurfaceCharacteristic[] Choices(FloorBuilding b,FloorProduct product,double cover)=>
        product.At(cover).Where(c=>c.PitchM>=2*Math.Max(c.MinBendRadiusM??0,b.Installation?.CoilBendRadiusM??0)
            && !(b.FlowC>c.SupplyLimitC) && (b.Installation==null ||
            b.Installation.FixingPitchesM.Any(p=>Math.Abs(p-c.PitchM)<1e-9))).ToArray();

    public static FloorBuilding Bind(FloorBuilding project,FloorProduct[] products)
    {
        FloorRoom BindRoom(FloorRoom room)
        {
            if(room.FloorSystem is not {} link)return room;
            var product=products.SingleOrDefault(p=>p.Supplier==link.Supplier&&p.Name==link.Assembly&&p.Digest==link.Digest);
            var rows=product?.At(link.CoverM2KW)??[];
            var curves=new List<SurfaceCharacteristic>();
            foreach(var pitch in link.Pitches)
            {
                if(rows.SingleOrDefault(c=>c.PitchM==pitch.PitchM) is not {} curve)
                    return room with {FloorSystem=link with {Bound=null}};
                curves.Add(curve with {Use=pitch.Use});
            }
            return room with {FloorSystem=link with {Bound=curves.ToArray()}};
        }
        var layout=project.Layout;
        if(layout!=null)layout=layout with {Levels=layout.Levels.Select(l=>l.Draft is {} d?
            l with {Draft=d with {Rooms=d.Rooms.Select(BindRoom).ToArray()}}:l).ToArray()};
        return project with {Layout=layout,Rooms=project.Rooms.Select(BindRoom).ToArray()};
    }

    public static double PreferredEdge(FloorBuilding b,FloorRoom? room)=>
        room?.EffectiveCurves?.Where(c=>c.Applies(true)&&c.CoverM2KW==room.FinishM2KW)
            .Select(c=>(double?)c.PitchM).Min()??b.PitchM.Min();

    public static FloorBuilding Apply(FloorBuilding project,string levelId,string[] roomIds,FloorProduct product,
        double cover,double? mainPitch,double edgePitch,CircuitDownwardBoundary boundary,
        bool replace,bool alignEdges,bool meanCurve)
    {
        var layout=project.Layout??BuildingLayout.Default();
        var active=layout.Project(project,levelId);
        var selected=roomIds.ToHashSet();
        var rooms=active.Rooms.Where(r=>selected.Contains(r.Id)).ToArray();
        if(rooms.Length==0 || rooms.Length!=roomIds.Length || rooms.Any(r=>r.Heating is {FloorShare:0}))
            throw new InvalidDataException("Raum mit Fußbodenheizung auswählen.");
        var choices=Choices(active,product,cover);
        if(!choices.Any(c=>c.PitchM==edgePitch)||mainPitch!=null&&!choices.Any(c=>c.PitchM==mainPitch))
            throw new InvalidDataException("Belag, Vorlauf, Befestigungsraster und Biegeradius prüfen. Keine passende Kennlinie.");
        if(mainPitch<edgePitch)throw new InvalidDataException("In der Randzone einen gleichen oder kleineren Rohrabstand als in der Hauptzone wählen.");
        var curves=choices.Where(c=>c.PitchM==edgePitch || (mainPitch==null?c.PitchM>=edgePitch:c.PitchM==mainPitch))
            .Select(c=>c with {Use=c.PitchM!=edgePitch?FieldUse.Main:
                mainPitch==null||mainPitch==edgePitch?FieldUse.Both:FieldUse.Perimeter}).ToArray();
        if(curves.Any(c=>Math.Abs(c.PipeOutsideM-product.Tube.OuterM)>1e-9||
            Math.Abs(c.PipeInsideM-product.Tube.Bore())>1e-9))throw new InvalidDataException("Rohr und Kennlinie widersprechen sich.");
        if(!boundary.WaterReferencedWithInsulatedLeads || boundary.GroundLayerEstimate &&
           boundary!=CircuitDownwardBoundary.FromLayers(active,levelId))
            throw new InvalidDataException("Einbaubedingungen prüfen und bestätigen.");
        var previous=layout.Levels.Single(l=>l.Id==levelId).CircuitBoundary;
        if(!replace&&(rooms.Any(r=>r.FloorSystem!=null || r.EffectiveCurves!=null || r.FinishM2KW!=cover || meanCurve&&r.Exchange!=null)
           || active.CoilSize!=product.Tube || previous!=null&&previous!=boundary))
            throw new InvalidDataException("Änderungen an bestehenden Werten bestätigen.");
        if(active.CoilSize!=product.Tube && layout.Levels.Any(level=>layout.Project(project,level.Id).Rooms
           .Any(r=>(level.Id!=levelId||!selected.Contains(r.Id)) && (r.FloorSystem is {Bound:null} || r.EffectiveCurves?.Any(c=>
               Math.Abs(c.PipeOutsideM-product.Tube.OuterM)>1e-9||Math.Abs(c.PipeInsideM-product.Tube.Bore())>1e-9)==true))))
            throw new InvalidDataException("Das Projekt nutzt ein gemeinsames Rohr. Andere Räume verwenden ein abweichendes Rohrmaß. Alle betroffenen Räume auswählen oder gleiches Rohr wählen.");
        if(!meanCurve&&rooms.Any(r=>r.Exchange==null))
            throw new InvalidDataException("Oberflächenmodell wählen oder eigene Oberflächenwerte erfassen.");
        var pitches=active.PitchM.Concat(curves.Select(c=>c.PitchM)).Distinct().Order().ToArray();
        if(pitches.Length>10)throw new InvalidDataException("Mehr als zehn Abstände. Nicht benötigte Raster unter Heizsystem entfernen.");
        FloorZone Align(FloorZone z)
        {
            if(z.Kind!=FloorZoneKind.Perimeter||z.RoomId==null||!selected.Contains(z.RoomId))return z;
            if(alignEdges)return z with {PitchM=edgePitch};
            if(z.PitchM<edgePitch)throw new InvalidDataException("Eine vorhandene Randzone ist enger. Abstand anpassen oder Übernahme für Randzonen bestätigen.");
            return z;
        }
        var result=active with
        {
            Layout=layout with {Levels=layout.Levels.Select(l=>l.Id==levelId?l with {CircuitBoundary=boundary}:l).ToArray()},
            Equipment=(active.Equipment??new()) with {Coil=product.Tube},PitchM=pitches,
            Rooms=active.Rooms.Select(r=>!selected.Contains(r.Id)?r:r with
            {
                FinishM2KW=cover,SurfaceCharacteristics=null,
                FloorSystem=new FloorSystemLink(product.Supplier,product.Digest,product.Name,cover,
                    curves.Select(c=>new PitchSelection(c.PitchM,c.Use)).ToArray()){Bound=curves},
                Exchange=meanCurve?FloorExchange.Screening(r.SetpointC,r.Exchange?.FixedReturn==true):r.Exchange
            }).ToArray(),
            Plan=active.Plan is {} plan?plan with {Zones=plan.Zones.Select(Align).ToArray()}:null
        };
        result.Layout.Validate();
        BuildingFloor.Preview(result);
        return result;
    }
}
