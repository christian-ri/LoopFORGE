using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        FloorStudyPlan MakePlan()
        {
            var plan=new FloorStudyPlan(Plan,roomId,reference,leads,viewport)
            {
                Issues=showIssues?issues.Where(i=>i.RoomId==roomId).ToArray():[],Marker=first,ContourDraft=[..contourPoints],SnapEnabled=snap,
                Tool=draw,OpeningHost=openingWall,SelectedWall=activeWall,
                RoomsOnly=view==GuideView && stage==PlanningStage.Rooms,
                ShowHeatingLoad=(view==LoadsView && loadOverlay || view==GuideView && stage==PlanningStage.Rooms) && heatLoads!=null
            };
            plan.SelectRoom=id=>{activeWall=null;Select(id);};
            plan.SelectWall=id=>{
                activeWall=id;var wall=PlanData.Walls.Single(w=>w.Id==id);Select(wall.RoomId);
            };
            if(draw!=null)plan.DrawPoint=(p,wall)=>_=Try(()=>DrawAt(p,wall));
            return plan;
        }

        Control Overview() => WithInspector(GeometryPane(),Details());

        bool loadOverlay=true, sortRoomsByName;
        Control LoadWorkspace()
        {
            var top=Stack(9,T("Heizlastabschätzung",17,Ink,true),
                Note(model.Site is {} site?$"{site.Municipality} · {model.OutsideC:N1} °C\n{ClimateSource(site)}":
                    "Auslegungs-Außentemperatur unter Standort und Klima erfassen."));
            var overlay=new CheckBox{Content="Heizlast je Fläche im Plan",IsChecked=loadOverlay};
            overlay.IsCheckedChanged+=(_,_)=>{loadOverlay=overlay.IsChecked==true;Rebuild();};
            var sort=StudioAction(sortRoomsByName?"Nach Heizlast sortieren":"Nach Raumname sortieren",()=>{
                sortRoomsByName=!sortRoomsByName;Rebuild();
            });
            var legend=loadOverlay && heatLoads!=null?Note("Planfarben · <25, 25–45, 45–65 und ab 65 W/m²"):new TextBlock();
            return WithInspector(GeometryPane(),Stack(12,top,overlay,legend,sort,RoomOverview(true),Details()));
        }

        static StackPanel Pad(StackPanel c){c.Margin=new(15);return c;}

        Control RoomOverview(bool loadOrder=false)
        {
            var body=Pad(Stack(11,T("Gebäude",17,Ink,true)));
            var computed=result;
            if(computed!=null)
            {
                double load=computed.Rooms.Sum(r=>r.DesignLoadW);
                if(heatLoads is {} all)
                {
                    body.Children.Add(Note($"Summe der Raumziele {all.RoomTargetsW/1000:N2} kW · {all.Storeys.Length} Geschosse"));
                    if(all.RoomsWithOpenAllowances>0)
                        body.Children.Add(Note($"Räume mit offenen Wärmebrücken oder Aufheizleistungen · {all.RoomsWithOpenAllowances}. Die Schätzung enthält nur eingetragene Werte.","#945017"));
                    body.Children.Add(Note(all.Balance is {} balance
                        ? $"Interne Gebäudebilanz {balance.TotalW/1000:N2} kW · Transmission {balance.TransmissionW:N0} W · Luft {balance.AirW:N0} W · Aufheizung {balance.PickupW:N0} W · ohne externe Vorgaben"
                        : "Gebäudebilanz offen · Raumhüllen prüfen"));
                }
                int count=computed.Rooms.Sum(r=>r.Runs.Length);
                bool circuitScope=!routed;
                var stats=GridOf("*,*",Stack(3,T($"{load/1000:N2} kW",24,Ink,true),T("Heizlast des Geschosses",12,Muted)),
                    Stack(3,T(count==0?"–":$"{count} Kreise",22,Blue,true),
                        T(count==0?(circuitScope?"Heizflächen öffnen":"Keine verlegten Kreise"):$"{computed.Rooms.Sum(r=>r.Runs.Sum(c=>c.LengthM)):N0} m Rohr",12,Muted)));
                body.Children.Add(Box(stats,"#EEF6F8",12,false));
                if(routed)
                {
                    int missing=computed.Rooms.Count(r=>r.CombinedReserveW<0);
                    body.Children.Add(T(missing==0?"Wärmebedarf im Modell rechnerisch gedeckt":$"{missing} Räume mit Unterdeckung",
                        14,missing==0?Blue:"#A53E20",true));
                    int unrouted=computed.Rooms.Count(r=>r.UnroutedM2>0);
                    if(unrouted>0)body.Children.Add(Note($"{unrouted} Räume mit unverlegten Teilflächen. Raumdetails öffnen und Zonen oder Kreisgrenzen prüfen.","#A53E20"));
                    if(computed.Rooms.SelectMany(r=>r.Runs).Any(r=>!r.CorridorRouted))
                        body.Children.Add(Note("Anbindungen sind schematisch. Zuleitungszonen im Grundriss ergänzen.","#A53E20"));
                }
            }
            body.Children.Add(T($"{model.Rooms.Length} Räume    ·    {Plan.Rooms.Sum(r=>r.AreaM2):N1} m²",13,Muted));
            foreach(var item in loadOrder?(sortRoomsByName?Plan.Rooms.OrderBy(r=>r.Input.Name):Plan.Rooms.OrderByDescending(r=>r.DesignLoadW)):Plan.Rooms.AsEnumerable())
            {
                var r=item.Input;
                var entry=ButtonFor("",()=>{if(view==OverviewView)view=RoomView;Select(r.Id);});
                entry.Content=GridOf("*,100",Stack(4,T(r.Name,13,Ink,true),T($"{item.AreaM2:N1} m²   ·   {r.SetpointC:N0} °C",12,Muted)),
                    Stack(4,T(computed==null?"–":$"{item.DesignLoadW:N0} W",13,Ink,true),
                        T(!routed?"":$"{item.CombinedReserveW:+0;-0;0} W Reserve",11,item.CombinedReserveW<0?"#A53E20":Blue,true)));
                entry.Padding=new(10,8);
                entry.HorizontalAlignment=HorizontalAlignment.Stretch;entry.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                if(r.Id==roomId)entry.Background=B("#E4F3F4");
                body.Children.Add(entry);
            }
            if(Room!=null)body.Children.Add(ButtonFor("Raumdetails",()=>{view=RoomView;Rebuild();},true));
            else body.Children.Add(ButtonFor("Raum zeichnen",()=>StartDraw("room"),true));
            return body;
        }

        Control Details()
        {
            if(Room is not {} room)return RoomOverview();
            var value=Plan.Rooms.Single(r=>r.Input.Id==room.Id);
            var body=Pad(Stack(12,T(room.Name,19,Ink,true),
                T($"{value.AreaM2:N1} m² Raum   ·   {BuildingGeometry.HeatingPieces(model,room).Sum(b=>b.Area.Area):N1} m² Verlegefläche",13,Muted),
                Row(ButtonFor("Raumwerte",async()=>await Try(EditRoom)),
                    ButtonFor("Heizflächen",async()=>await Try(()=>EditRoomHeating(room.Heating?.Groups().FirstOrDefault()))))));
            body.Children.Add(Note(RoomDefaults.Origin(room)));
            if(RoomDefaults.Missing(room) is {Length:>0} missing)
                body.Children.Add(Note(missing+" · unter Raumwerte ergänzen.","#945017"));
            foreach(var group in room.Heating?.Groups()??[])
            {
                var duty=routed?value.HeatingResult?.Duties.SingleOrDefault(x=>x.Id==group.Id):null;
                body.Children.Add(Box(Stack(4,T($"{group.Input.Count} × {group.Input.Product??"Heizkörper"}",13,Ink,true),
                    Note((group.Input.ViaHeader?"Verteiler":"Direkt")+" · "+(duty?.CapacityW is double watts?$"Kapazität {watts:N0} W · Bedarf {duty.RequestedW:N0} W · Auslegung {duty.LoadW:N0} W · Rücklauf {duty.ReturnC?.ToString("N1")??"–"} °C":"Leistung offen")),
                    ButtonFor("Position bearbeiten",async()=>await Try(()=>EditRoomHeating(group)))),pad:9));
            }
            body.Children.Add(ButtonFor("+ Heizkörper hinzufügen",async()=>await Try(()=>EditRoomHeating(null))));
            if(room.ModelElement!=null)body.Children.Add(Note("Revit-Raum · Hülle, Fenster und thermische Randbedingungen prüfen."));
            if(result==null)body.Children.Add(Note("Heizlast und Kreise über die Schaltflächen oben berechnen."));
            else
            {
                if(value.EnvelopeWarning is {} warning)
                    body.Children.Add(Note((value.EstimateAvailable?"Vereinfachte Beispielhülle · ":"Interne Schätzung entfällt · ")+warning,"#945017"));
                var loss=value.Loss;
                Control Data(string label,double v)=>GridOf("*,84",T(label,12,Muted),T($"{v:N0} W",13,Ink,true));
                if(value.EstimateAvailable)body.Children.Add(Box(Stack(6,T("Heizlast und Deckung",15,Ink,true),Data("Außenwand",loss.WallW),
                    Data("Fenster und Türen",loss.OpeningsW),Data("Dach / Außenabschluss",loss.RoofW),
                    Data("Boden gegen Erdreich",loss.GroundW),
                    loss.ExposedFloorW!=0?Data("Boden gegen Außenluft",loss.ExposedFloorW):new Panel(),
                    loss.SoilWallW!=0?Data("Erdberührte Wände",loss.SoilWallW):new Panel(),
                    Data("Unbeheizte Räume",loss.UnheatedW),Data("Nachbarräume",loss.AdjacentW),Data("Lüftung",loss.AirW),value.MissingBridge?Note("Wärmebrücken offen"):Data("Wärmebrücken",loss.BridgeW),value.MissingPickup?Note("Aufheizung offen"):Data("Aufheizung",loss.PickupW),Data("Heizlastabschätzung",loss.LoadW),
                    routed?Note($"Bodenverlust angerechnet {value.FloorLossCreditW:N0} W · Raumbedarf {value.RoomDemandW:N0} W"):Note("Heizflächen noch offen.")),"#EDF5F8",11,false));
                if(room.ExternalLoad is {} external)body.Children.Add(Note($"Für die Kreisauslegung sind {external.Watts:N0} W angesetzt · {external.Reference}"));
                if(routed)
                {
                    string coverage=value.CoverageFraction?.ToString("P1")??"–";
                    body.Children.Add(Box(Stack(6,T("Gemeinsame Deckung · "+coverage,15,Ink,true),
                        Data("Ziel inkl. Zuschlag",value.EmitterTargetW),
                        Data("Korrektur aus oberem Geschoss",value.IncomingAdjustmentW),
                        Data("Bodenziel",value.FloorTargetW),Data("Bodenleistung",value.AvailableW),
                        Data("Boden angerechnet",value.FloorCreditedW),
                        Data("Rest für Heizkörper",value.RadiatorTargetW),
                        Data("Heizkörperbeitrag",value.RadiatorContributionW),
                        Data("Gesamtreserve",value.CombinedReserveW),Data("Fehlleistung",value.DeficitW)),pad:10));
                    if(value.HeatingResult is {} heating)
                        body.Children.Add(Note($"Heizkörper verfügbar {heating.RadiatorAvailableW?.ToString("N0")??"–"} W · "+
                            $"{heating.RadiatorFlowM3S*3600000:N1} l/h "+(heating.RadiatorDropPa is double drop?$"· {drop/1000:N2} kPa ":"")+heating.Issue));
                }
                if(value.UnroutedM2>0)body.Children.Add(Note($"{value.UnroutedM2:N1} m² ohne zulässigen Kreis. "+
                    (room.FloorSystem is {Bound:null}?"Lokales FBH-System fehlt. Originaldaten laden und Projekt erneut öffnen.":
                    room.EffectiveCurves==null || room.Exchange==null?"Systemkennlinie und Oberflächenwerte im Raum ergänzen.":
                    ActiveLevel.CircuitBoundary?.WaterReferencedWithInsulatedLeads!=true?"Einbaubedingungen ab Heizwasser prüfen und bestätigen.":
                    "Wärmebedarf, Kennlinie, Oberflächengrenze, Temperatur und Leitungsweg prüfen."),"#A63D20"));
                foreach(var loop in value.Runs)
                {
                    double flow=loop.DesignFlowM3S*3600000;
                    body.Children.Add(Box(Stack(6,T($"{loop.Id}    ·    {loop.LengthM:N1} m",15,Ink,true),
                        Note($"{(loop.Perimeter?"Randzone":"Hauptzone")} · {loop.Coil.SpacingM*1000:G4} mm Abstand · {flow:N1} l/h · {loop.PipeDropPa/1000:N2} kPa Rohrverlust\n" +
                        $"Heizfläche {loop.Coil.LengthM:N1} m · Anbindung {loop.LengthM-loop.Coil.LengthM:N1} m\n" +
                        $"{loop.UsefulW:N0} W nach oben · {loop.DownW:N0} W nach unten · Bodenmittel (Schätzung) {loop.SurfaceC:N1} °C"),
                        loop.SurfaceCalculation is {} thermal
                            ?Note($"{(thermal.Case.Mode==SurfaceCircuitMode.TargetUsefulPower?"Raumbedarf":"Fester Rücklauf")} · {thermal.Case.Input.Characteristic.Assembly}\n{thermal.Case.Input.Characteristic.Source}\n"+
                                $"Log. Übertemperatur {thermal.Point.Water.ExcessK:N2} K · Rücklauf {thermal.Point.Water.ReturnK-273.15:N1} °C")
                            :Note("Kein Betriebspunkt belegt"),
                        ButtonFor("Temperaturfeld prüfen",async()=>await Try(()=>SurfaceDialog(loop)))),pad:11));
                }
            }
            return body;
        }
    }
}
