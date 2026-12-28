using Avalonia.Controls;
using LoopForge.Core;
using LoopForge.Application;
using Point = LoopForge.Core.Point;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task ClearHeatingAreas()
        {
            if(Room is not {} room)return;
            bool confirmed=await Form("Verlegeflächen ersetzen",Note($"Verlegeflächen in „{room.Name}“ zurücksetzen."),
                ()=>Task.FromResult(true),"Zurücksetzen");
            if(!confirmed)return;
            var plan=PlanData;
            Change(model with {Rooms=model.Rooms.Select(r=>r.Id==room.Id?r with {HeatingAreas=[]}:r).ToArray(),
                Plan=plan with {Zones=plan.Zones.Where(z=>z.Kind!=FloorZoneKind.Heating||z.RoomId!=room.Id).ToArray()}});
            StartDraw("panel");
        }

        static string ZoneName(FloorZoneKind kind)=>kind switch
        { FloorZoneKind.Corridor=>"Zuleitungszone",FloorZoneKind.Perimeter=>"Randzone",FloorZoneKind.Heating=>"Hauptzone",_=>"Blindfläche" };

        static string ObstacleName(ObstacleKind kind)=>kind switch
        {
            ObstacleKind.Column=>"Stütze",ObstacleKind.FloorOpening=>"Deckenöffnung / Schacht",
            ObstacleKind.FixedEquipment=>"Fester Einbau",ObstacleKind.MovementJoint=>"Bewegungsfuge",
            ObstacleKind.ExistingService=>"Bestandsleitung",_=>"Sonstige Aussparung"
        };

        async Task CreateZone(string mode,Point[] contour)
        {
            if(RoomContour.Panels(contour).Length==0)
                throw new InvalidDataException("Für die Kreisplanung eine rechtwinklige Zone zeichnen. L- und U-Formen sind möglich.");
            var kind=mode switch
            {
                "panel"=>FloorZoneKind.Heating,"corridor"=>FloorZoneKind.Corridor,"perimeter"=>FloorZoneKind.Perimeter,_=>FloorZoneKind.Exclusion
            };
            var plan=PlanData;
            var zone=new FloorZone(NewId("Z",plan.Zones.Select(z=>z.Id)),kind,RoomContour.Bounds(contour),
                kind==FloorZoneKind.Corridor?null:roomId) {Contour=contour};
            void Save(double? pitch)
            {
                var draft=model with {Plan=plan with {Zones=[..plan.Zones,zone with {PitchM=pitch}]}};
                BuildingFloor.Preview(draft);
                CancelDrawing();
                Change(draft);
            }
            if(kind==FloorZoneKind.Exclusion)
            {
                var kinds=Enum.GetValues<ObstacleKind>();
                var choose=new ComboBox{ItemsSource=kinds.Select(ObstacleName).ToArray(),SelectedIndex=0};
                var options=Stack(8,Note($"Grundfläche · {zone.AreaM2:N2} m²"),choose,
                    Note("Die gesamte Fläche bleibt für Heizkreise und Zuleitungen gesperrt. Einen zusätzlichen Schutzabstand nach Planvorgabe eingeben. Fugen dürfen hier nicht gekreuzt werden."));
                var gap=NumberEntry(options,"Zusätzlicher Schutzabstand · mm",0);
                await Form("Blindfläche festlegen",options,()=>{
                    zone=zone with {Obstacle=kinds[choose.SelectedIndex],SetbackM=gap()/1000};
                    Save(null);
                    return Task.FromResult(true);
                });
                return;
            }
            if(kind!=FloorZoneKind.Perimeter){Save(null);return;}
            var fields=Stack(8,Note($"{zone.AreaM2:N2} m²"));
            var pitchInput=NumberEntry(fields,"Maximaler Rohrabstand · cm",FloorSystems.PreferredEdge(model,Room)*100);
            await Form(ZoneName(kind),fields,()=>{Save(pitchInput()/100);return Task.FromResult(true);});
        }

        static string PatternName(CoilPattern kind)=>kind switch {
            CoilPattern.DoubleMeander=>"Doppelmäander",CoilPattern.Bifilar=>"Bifilare Schnecke",
            CoilPattern.Hybrid=>"Schnecke mit Mäanderkern",_=>"Mäander"};
        async Task EditPattern()
        {
            var plan=PlanData;
            var options=Enum.GetValues<CoilPattern>();
            var select=new ComboBox{ItemsSource=options.Select(PatternName).ToArray(),
                SelectedIndex=Array.IndexOf(options,plan.Pattern?.Pattern??CoilPattern.Meander)};
            var fields=Stack(8,select,Note("Die Auswahl gilt für dieses Geschoss. Schnecken benötigen genügend Bahnen. Bei zu wenig Platz bleibt die Teilfläche offen. Für den Standardmäander können die Angaben leer bleiben."));
            var quarter=Entry(fields,"Einzelverlust ζ · 90°",plan.Pattern?.QuarterTurnK.ToString("R"));
            var half=Entry(fields,"Einzelverlust ζ · 180°",plan.Pattern?.HalfTurnK.ToString("R"));
            var source=Entry(fields,"Quelle für die Bogenverluste",plan.Pattern?.Reference);
            await Form("Verlegemuster",fields,()=>{
                var pattern=options[select.SelectedIndex];
                PatternSpec? choice=pattern==CoilPattern.Meander&&
                    new[]{quarter.Text,half.Text,source.Text}.All(string.IsNullOrWhiteSpace)?null:
                    new(pattern,ParseNumber(quarter.Text,"90°"),ParseNumber(half.Text,"180°"),source.Text??"");
                var draft=model with {Plan=plan with {Pattern=choice}};
                BuildingFloor.Preview(draft);
                Change(draft);
                return Task.FromResult(true);
            });
        }

        async Task EditInstallation()
        {
            var current=model.Installation;
            string? Mm(double? m)=>m is double value?(value*1000).ToString("G10"):null;
            var use=new CheckBox{Content="Montagevorgaben im gesamten Projekt anwenden",IsChecked=true};
            var fields=Stack(8,Note("Die Zuleitungszone und die belegbaren Anschlüsse werden je Geschoss geprüft. Es gilt jeweils die kleinere Anschlusszahl."),use);
            var count=Entry(fields,"Maximale Anzahl Verteilerpaare",current?.OutletPairs.ToString());
            var lower=Entry(fields,"Kleinste Anbindetiefe · mm",Mm(current?.MinLeadDepthM));
            var upper=Entry(fields,"Größte Anbindetiefe · mm",Mm(current?.MaxLeadDepthM));
            var pitches=Entry(fields,"Befestigungsraster · mm, mit Leerzeichen trennen",
                current==null?null:string.Join(" ",current.FixingPitchesM.Select(p=>Mm(p))));
            var bend=Entry(fields,"Mindestbiegeradius im Heizfeld · mm (optional)",Mm(current?.CoilBendRadiusM));
            var margin=Entry(fields,"Mindestabstand Rohrmantel zum Feldrand · mm (optional)",Mm(current?.PanelClearanceM));
            var evidence=Entry(fields,"Quelle und Stand",current?.Evidence);
            fields.Children.Add(Note($"Anbindetiefe im Heizsystem · {model.LeadDepthM*1000:N1} mm. Raster und Kennlinie müssen zusammenpassen. Die Vorschau behält mindestens 60 mm Biegeradius und 65 mm Randabstand bei. Die Biegungen der Zuleitungen sind gesondert zu prüfen."));
            if(current!=null)fields.Children.Add(Note("Zum Entfernen der Vorgaben das Häkchen lösen und übernehmen."));
            await Form("Montagevorgaben",fields,()=>{
                if(use.IsChecked!=true){Change(model with {Installation=null});return Task.FromResult(true);}
                if(!int.TryParse(count.Text,out int n))throw new InvalidDataException("Anzahl der Verteilerpaare als ganze Zahl eingeben.");
                double? Optional(TextBox box,string name)=>string.IsNullOrWhiteSpace(box.Text)?null:ParseNumber(box.Text,name)/1000;
                var raster=(pitches.Text??"").Split([' ',';'],StringSplitOptions.RemoveEmptyEntries)
                    .Select(v=>ParseNumber(v,"Befestigungsraster")/1000).Distinct().ToArray();
                var limits=new InstallationLimits(n,ParseNumber(lower.Text,"Kleinste Anbindetiefe")/1000,
                    ParseNumber(upper.Text,"Größte Anbindetiefe")/1000,raster,evidence.Text??"")
                    {CoilBendRadiusM=Optional(bend,"Mindestbiegeradius"),PanelClearanceM=Optional(margin,"Randabstand")};
                limits.Validate(model.LeadDepthM,model.CoilSize.OuterM);
                Change(model with {Installation=limits});
                return Task.FromResult(true);
            });
        }

        async Task ProposeZones()
        {
            var active=model with {Plan=PlanData};
            var fields=Stack(8,Note("Die Maße sind Projektvorgaben. Der Vorschlag ergänzt freie Bereiche an Außenwänden. Ohne vorhandene Trasse sucht er Wege ab dem Verteiler durch Türen und Durchgänge."));
            var width=Entry(fields,"Breite der Randzone · cm",null);
            var pitch=NumberEntry(fields,"Maximaler Rohrabstand · cm",active.Rooms.Where(r=>r.Heating is not {FloorShare:0}).Select(r=>FloorSystems.PreferredEdge(active,r)).DefaultIfEmpty(active.PitchM.Min()).Max()*100);
            var corridor=Entry(fields,"Breite der Zuleitungszone · cm",null);
            var pairs=Entry(fields,"Anzahl der Verteilerpaare",(active.Plan!.OutletPairs??active.Installation?.OutletPairs??active.Equipment?.FloorHeader.Outlets)?.ToString());
            ProposedZones? proposal=null;
            if(!await Form("Zonen vorschlagen",fields,async()=>{
                double w=ParseNumber(width.Text,"Breite der Randzone"),c=ParseNumber(corridor.Text,"Breite der Zuleitungszone");
                if(!int.TryParse(pairs.Text,out int count))
                    throw new InvalidDataException("Maße und Verteilerpaare eingeben.");
                var request=new ZoneRequest(w/100,pitch()/100,c/100,count);
                proposal=await Task.Run(()=>ZoneProposal.Create(active,request));
                return true;
            },"Wege prüfen")||proposal==null)return;
            var notes=Stack(10,T($"{proposal.Added} neue Zonen",17,Ink,true),
                Note("Bestehende Zonen bleiben erhalten. Die Einzelkreise anschließend neu auslegen und prüfen."));
            if(proposal.Unreachable.Length>0)notes.Children.Add(Note("Ohne erreichbare Trasse · "+string.Join(", ",proposal.Unreachable),"#945017"));
            foreach(var kind in proposal.Plan.Zones.Skip(active.Plan!.Zones.Length).GroupBy(z=>z.Kind))
                notes.Children.Add(Note($"{ZoneName(kind.Key)} · {kind.Count()} Flächen · {kind.Sum(z=>z.AreaM2):N2} m²"));
            if(await Form("Vorschlag prüfen",notes,()=>Task.FromResult(true),"Übernehmen"))
                Change(active with {Plan=proposal.Plan});
        }

        async Task EditZones()
        {
            var plan=PlanData;
            var zones=plan.Zones;
            string Caption(FloorZone z)=>z.Kind==FloorZoneKind.Exclusion
                ? $"{ObstacleName(z.Obstacle)} · {z.Id} · {z.AreaM2:N2} m² · +{z.SetbackM*1000:N1} mm"
                : $"{ZoneName(z.Kind)} · {z.Id} · {z.AreaM2:N2} m²";
            var pick=new ComboBox {ItemsSource=zones.Select(Caption).ToArray(),SelectedIndex=0};
            await Form("Zone entfernen",Stack(10,pick),()=>{
                Change(model with {Plan=plan with {Zones=zones.Where(z=>z.Id!=zones[pick.SelectedIndex].Id).ToArray()}});
                return Task.FromResult(true);
            },"Entfernen");
        }
    }
}
