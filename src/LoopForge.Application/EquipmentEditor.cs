using System.Globalization;
using LoopForge.Core;

namespace LoopForge.Application;

// Presentation state only. Both hosts commit a fresh immutable snapshot after validation.
public sealed class SizeField(string label,string value,string[]? choices=null)
{
    public string Label {get;}=label;
    public string Value {get;set;}=value;
    public string[]? Choices {get;}=choices;
}
public class SizeForm(string title)
{
    public string Title {get;}=title;
    public List<SizeField> Fields {get;}=[];
    public Func<double?> Optional(string name,double? value)
    {
        var input=new SizeField(name+" · mm",(value*1000)?.ToString("G12")??"");
        Fields.Add(input);
        string previous=input.Value;
        return ()=>{
            if(previous==input.Value)return value;
            if(string.IsNullOrWhiteSpace(input.Value))return null;
            if(!double.TryParse(input.Value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double mm)||
                !double.IsFinite(mm))throw new InvalidDataException(name+" prüfen.");
            return mm/1000;
        };
    }
    public Func<double> Length(string name,double value)
    {
        var read=Optional(name,value);
        return ()=>read()??throw new InvalidDataException(name+" fehlt.");
    }
    public Func<int> Choice(string name,int current,params string[] items)
    {
        var input=new SizeField(name,items[current],items);
        Fields.Add(input);
        return ()=>Array.IndexOf(items,input.Value) is int i&&i>=0?i:throw new InvalidDataException(name+" wählen.");
    }
    public Func<bool> Toggle(string name,bool value,string off="Nein",string on="Ja")
    {
        var select=Choice(name,value?1:0,off,on);
        return ()=>select()==1;
    }
    public Func<RadiatorPorts> Connection(RadiatorPorts p)
    {
        var end=Choice("Anschluss",(int)p.End,"Unten rechts","Unten links","Unten Mitte","Links","Rechts","Oben");
        var centres=Optional("Achsabstand",p.CentresM);
        var edge=Optional("Randabstand der ersten Achse",p.EdgeM);
        var back=Optional("Achse ab Rückseite",p.BackM);
        var lift=Length("Unterkante über Ebene",p.LiftM);
        var reverse=Toggle("Vorlauf und Rücklauf tauschen",p.Reverse);
        var smooth=Toggle("Vorderseite",p.Smooth,"Profiliert","Glatt");
        return ()=>new((RadiatorEnd)end(),centres(),edge(),back(),reverse(),lift(),smooth());
    }
}

public enum SizeGroup { Pump, FloorHeader, RadiatorHeader, Radiator, Coil, Valve, Cabinet, Project }
public sealed class EquipmentEditor
{
    public const string PortHelp="Leere Anschlussmaße folgen der Baugröße. Unten 50 mm Achsabstand, seitlich Höhe minus 50 mm. Randmaß ab der gewählten Seite, seitlich ab Unterkante. Mittige Paare bleiben zentriert.";
    public static string Hint(SizeGroup section)=>section switch {
        SizeGroup.Project=>"Letzte Berechnung · Änderungen an Vorlagen werden erst nach Übernahme und erneuter Auslegung sichtbar.",
        SizeGroup.Radiator=>PortHelp+" Die Vorlage gilt für neue Positionen. Bestehende Heizkörper im Raum bearbeiten.",
        SizeGroup.FloorHeader or SizeGroup.RadiatorHeader=>"Anzahl leer lassen für automatische Belegung. Ein Abgang ist ein Heizkreispaar. Freie Plätze bleiben verschlossen. Die Vorschau zeigt sechs Beispielkreise oder die eingestellte Größe.",
        SizeGroup.Coil=>"Maße gelten für alle Kreise. Eine passende Systemkennlinie je Raster ist erforderlich. Muster mit dem ersten Raster. Für andere Muster Bogenverluste und Quelle angeben. Flächen und Montagevorgaben in der Flächenplanung bearbeiten.",
        _=>"Die Geometrie ändert keine Leistungswerte oder Pumpenkennlinien. Hydraulische Daten in der Anlagenplanung prüfen."
    };
    public Dictionary<SizeGroup,SizeForm> Forms {get;}=[];
    readonly Dictionary<SizeGroup,Func<EquipmentSizes,EquipmentSizes>> updates=[];
    readonly EquipmentSizes initial;

    readonly FloorBuilding building;
    readonly SizeField pitches;
    readonly Func<double> depthOfLeads;
    readonly Func<int> pattern;
    readonly SizeField quarter,half,reference;
    readonly Func<EquipmentSymbol>? lastStudy;
    readonly Dictionary<SizeField,string> baseline;
    public bool Changed=>baseline.Any(pair=>pair.Key.Value!=pair.Value);
    public EquipmentEditor(FloorBuilding? project,BuildingFloorResult? study=null)
    {
        building=project??BuildingFloor.Empty("Preview");
        initial=building.Equipment??new();
        var p=initial.Pump;
        var pump=Forms[SizeGroup.Pump]=new("Umwälzpumpe");
        var length=pump.Length("Einbaulänge",p.LengthM);
        var union=pump.Length("Verschraubung Ø",p.UnionM);
        var motor=pump.Length("Motor Ø",p.MotorM);
        var extent=pump.Length("Ausladung ab Achse",p.ProjectionM);
        var rear=pump.Toggle("Bedienseite",p.Rear,"Vorn","Hinten");
        var display=pump.Toggle("Display",p.Display);
        updates[SizeGroup.Pump]=s=>s with {Pump=new(length(),union(),motor(),extent(),rear(),display())};
        Header(SizeGroup.FloorHeader,"Fußbodenverteiler",initial.FloorHeader);
        Header(SizeGroup.RadiatorHeader,"Heizkörperverteiler",initial.RadiatorHeader);
        var r=initial.Radiator;
        var rad=Forms[SizeGroup.Radiator]=new("Heizkörper");
        var width=rad.Length("Breite",r.WidthM);
        var height=rad.Length("Höhe",r.HeightM);
        var depth=rad.Length("Tiefe",r.DepthM);
        var ports=rad.Connection(r.Ports);
        updates[SizeGroup.Radiator]=s=>s with {Radiator=new(width(),height(),depth()){Ports=ports()}};
        var coil=Forms[SizeGroup.Coil]=new("Flächenheizung");
        var outer=coil.Length("Außendurchmesser",initial.Coil.OuterM);
        var wall=coil.Length("Wandstärke",initial.Coil.WallM);
        pitches=new("Verlegeabstände · mm · mit Leerzeichen trennen",
            string.Join(" ",building.PitchM.Select(p=>(p*1000).ToString("G12"))));
        coil.Fields.Add(pitches);
        depthOfLeads=coil.Length("Anbindetiefe",building.LeadDepthM);
        var layout=building.Plan?.Pattern;
        pattern=coil.Choice("Verlegemuster · dieses Geschoss",(int)(layout?.Pattern??CoilPattern.Meander),
            "Mäander","Doppelmäander","Bifilare Schnecke","Schnecke mit Mäanderkern");
        quarter=new("Einzelverlust ζ · 90°",layout?.QuarterTurnK.ToString("R")??"");
        half=new("Einzelverlust ζ · 180°",layout?.HalfTurnK.ToString("R")??"");
        reference=new("Quelle für die Bogenverluste",layout?.Reference??"");
        coil.Fields.AddRange([quarter,half,reference]);
        updates[SizeGroup.Coil]=s=>s with {Coil=new(outer(),wall())};
        var v=initial.Valve;
        var valve=Forms[SizeGroup.Valve]=new("Regelventil");
        var vl=valve.Length("Einbaulänge",v.LengthM);
        var vb=valve.Length("Gehäuse Ø",v.BodyM);
        var vh=valve.Length("Handrad Ø",v.HeadM);
        var vp=valve.Length("Ausladung ab Achse",v.ProjectionM);
        var vr=valve.Toggle("Bedienseite",v.Rear,"Vorn","Hinten");
        updates[SizeGroup.Valve]=s=>s with {Valve=new(vl(),vb(),vh(),vp(),vr())};
        var cabinet=Forms[SizeGroup.Cabinet]=new("Wärmeerzeuger");
        var c=initial.Cabinet;
        var cw=cabinet.Length("Breite",c.WidthM);
        var ch=cabinet.Length("Höhe",c.HeightM);
        var cd=cabinet.Length("Tiefe",c.DepthM);
        var cc=cabinet.Length("Anschlussreihen · Achsabstand",c.CentresM);
        var cb=cabinet.Length("Unterkante über Ebene",c.BaseM);
        var screen=cabinet.Toggle("Display",c.Display);
        updates[SizeGroup.Cabinet]=s=>s with {Cabinet=new(cw(),ch(),cd(),cc(),cb(),screen())};
        baseline=Forms.Values.SelectMany(form=>form.Fields).ToDictionary(f=>f,f=>f.Value);
        if(study!=null && EquipmentLibrary.InProject(study,true) is {Count:>0} parts)
        {
            var results=Forms[SizeGroup.Project]=new("Projekt · letzte Berechnung");
            var item=results.Choice("Bauteil oder Heizkreis",0,parts.Select(p=>p.Caption).ToArray());
            lastStudy=()=>parts[item()].Create();
        }
    }
    void Header(SizeGroup group,string name,HeaderSize h)
    {
        var form=Forms[group]=new(name);
        var count=new SizeField("Heizkreispaare · leer = automatisch",h.Outlets?.ToString()??"");
        form.Fields.Add(count);
        int? Pairs()=>string.IsNullOrWhiteSpace(count.Value)?null:int.TryParse(count.Value,out int n)&&n is >=1 and <=60
            ?n:throw new InvalidDataException("1–60 Abgänge eingeben oder das Feld leer lassen.");
        var pitch=form.Length("Abgangsraster",h.PitchM);
        var banks=form.Length("Balkenabstand vertikal",h.BanksM);
        var offset=form.Length("Balkenversatz in der Tiefe",h.StaggerM);
        var tube=form.Length("Balken Ø",h.DiameterM);
        var ends=form.Length("Überstand je Ende",h.EndsM);
        var level=form.Length("Untere Achse über Ebene",h.BaseM);
        var right=form.Toggle("Hauptanschluss",h.FeedRight,"Links","Rechts");
        var order=form.Toggle("Vorlauf",h.SupplyBelow,"Oben","Unten");
        var meters=form.Toggle("Durchflussanzeigen",h.Meters);
        var drains=form.Toggle("Entlüfter und Entleerung",h.Drains);
        updates[group]=s=>{
            var size=new HeaderSize(Pairs(),pitch(),banks(),offset(),tube(),ends(),level(),right(),order(),meters(),drains());
            return group==SizeGroup.FloorHeader?s with {FloorHeader=size}:s with {RadiatorHeader=size};
        };
    }
    double[] Pitches()
    {
        var items=pitches.Value.Split([' ',';', '\t'],StringSplitOptions.RemoveEmptyEntries);
        double Parse(string item)
        {
            if(double.TryParse(item.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double mm)
                &&mm is >=120 and <=350)return mm/1000;
            throw new InvalidDataException("Verlegeabstände in mm von 120 bis 350 eingeben.");
        }
        var values=items.Select(Parse).Distinct().ToArray();
        if(values.Length is <1 or >10)throw new InvalidDataException("1–10 Verlegeabstände eingeben.");
        return values;
    }
    public FloorBuilding Apply()
    {
        var sizes=Read();
        var pitch=Pitches();
        var next=building with {Equipment=sizes,PitchM=pitch,LeadDepthM=depthOfLeads()};
        var selected=(CoilPattern)pattern();
        double Loss(SizeField field)
        {
            if(double.TryParse(field.Value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double value)
                &&double.IsFinite(value)&&value>=0)return value;
            throw new InvalidDataException("Dokumentierten Bogenverlust für "+field.Label+" eingeben.");
        }
        PatternSpec? choice=selected==CoilPattern.Meander&&
            new[]{quarter.Value,half.Value,reference.Value}.All(string.IsNullOrWhiteSpace)?null:
            new(selected,Loss(quarter),Loss(half),reference.Value);
        if(choice!=building.Plan?.Pattern)
            next=next with {Plan=BuildingGeometry.FromLegacy(building) with {Pattern=choice}};
        if(building.Distribution is {FeedBoreM:var bore})
        {
            if(bore>=sizes.Pump.UnionM)throw new InvalidDataException("Verschraubung der Pumpe für den Anschluss zu klein.");
            if(building.Rooms.Any(r=>r.Heating?.Groups().Length>0)&&bore>=sizes.Valve.BodyM||
                building.Rooms.Any(r=>r.Heating is not {FloorShare:0})&&sizes.Coil.Bore()>=sizes.Valve.BodyM)
                throw new InvalidDataException("Ventilkörper für den Anschluss zu klein.");
        }
        BuildingFloor.Preview(next);
        return next;
    }

    public EquipmentSymbol Preview(SizeGroup group)
    {
        if(group==SizeGroup.Project&&lastStudy!=null)return lastStudy();
        var s=Read();
        if(group==SizeGroup.Coil)
            return GenericEquipment.Gallery(s,pitch:Pitches()[0],pattern:(CoilPattern)pattern())[5];
        return Preview(s,group,feed:building.Distribution?.FeedBoreM);
    }

    public EquipmentSizes Read()
    {
        var result=initial;
        foreach(var (group,read) in updates)
            try{result=read(result);}
            catch(InvalidDataException ex){throw new InvalidDataException(Forms[group].Title+" · "+ex.Message);}
        result.Validate();
        return result;
    }

    public string Guidance(SizeGroup group)=>group==SizeGroup.Project
        ?Forms[group].Fields.Single().Value+"\n"+Hint(group):Hint(group);

    public static (double Azimuth,double Elevation) View(EquipmentKind kind)=>kind switch {
        EquipmentKind.Circulator=>(.55,.14),EquipmentKind.FloorCircuit=>(-.53,1),_=>(-.53,.29)};

    public static string Description(EquipmentSymbol s)
    {
        double Span(Func<SymbolPart,double> centre,Func<SymbolPart,double> width)=>
            s.Parts.Max(p=>centre(p)+width(p)/2)-s.Parts.Min(p=>centre(p)-width(p)/2);
        if(s.OutsideM is double d)
            return $"Rohr Ø {1000*d:G5} mm · innen {s.Ports[0].BoreM*1000:G5} mm"+
                $" · Raster {s.DimensionsM.GetValueOrDefault("Pitch")*1000:G5} mm · Feld {s.DimensionsM["FieldLength"]:N2} m";
        var w=Span(p=>p.X,p=>p.WidthM);var depth=Span(p=>p.Y,p=>p.DepthM);
        var h=s.Parts.Max(p=>p.Z+p.HeightM)-s.Parts.Min(p=>p.Z);
        return $"{s.Ports.Length} Anschlüsse · Gehäuse B × H × T   {w*1000:N0} × {h*1000:N0} × {depth*1000:N0} mm";
    }

    public static EquipmentSymbol Preview(EquipmentSizes s,SizeGroup group,double pitch=.15,double? feed=null)
    {
        if(group==SizeGroup.RadiatorHeader)
        {
            var h=s.RadiatorHeader;
            return GenericEquipment.Manifold([("HK",feed??.025),..Enumerable.Range(1,h.Outlets??6).Select(i=>("HK"+i,feed??.015))],h);
        }
        var library=GenericEquipment.Gallery(s,pitch:pitch,feed:feed);
        return library[group switch {
            SizeGroup.Pump=>2,SizeGroup.FloorHeader=>4,SizeGroup.Radiator=>0,
            SizeGroup.Coil=>5,SizeGroup.Valve=>1,SizeGroup.Cabinet=>3,_=>throw new ArgumentOutOfRangeException(nameof(group))}];
    }
}
