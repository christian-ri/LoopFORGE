using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        string? activeWall;
        BuildingPlan PlanData=>BuildingGeometry.FromLegacy(model);

        static string NewId(string prefix,IEnumerable<string> occupied)
        {
            var ids=occupied.ToHashSet();
            // The UUID suffix prevents reusing an old ID when an element is deleted and replaced.
            if(prefix is "W" or "O" or "Z" or "R")return prefix+"-"+Guid.NewGuid().ToString("N")[..10];
            int i=1;
            while(ids.Contains($"{prefix}-{i}"))i++;
            return $"{prefix}-{i}";
        }

        Control DrawingWorkspace()
        {
            bool surfaces=view==SurfacesView;
            var map=GeometryPane();
            var toolset=Stack(11,T(surfaces?"Auslegung":"Auswahl",16,Ink,true));
            if(issues.Length>0)
            {
                var groups=issues.GroupBy(i=>i.RoomId).ToArray();
                toolset.Children.Add(StudioAction(showIssues?"Markierungen ausblenden":$"Raumgrenzen prüfen · {groups.Length} Räume",()=>{
                    showIssues=!showIssues;
                    if(showIssues)
                    {
                        geometryMode=0;
                        Select(groups.Any(g=>g.Key==roomId)?roomId!:groups[0].Key);
                    }
                    else Rebuild();
                }));
                if(showIssues)
                {
                    var selector=new ComboBox {
                        ItemsSource=groups.Select(g=>model.Rooms.Single(r=>r.Id==g.Key).Name+" · "+g.Count()).ToArray(),
                        SelectedIndex=Array.FindIndex(groups,g=>g.Key==roomId),
                        HorizontalAlignment=HorizontalAlignment.Stretch
                    };
                    selector.SelectionChanged+=(_,_)=>{
                        if(selector.SelectedIndex>=0)Select(groups[selector.SelectedIndex].Key);
                    };
                    toolset.Children.Add(selector);
                    if(Room is {} selectedRoom && issues.FirstOrDefault(i=>i.RoomId==roomId) is {} issue)
                        toolset.Children.Add(Note(issue.Describe(selectedRoom),"#A63D20"));
                }
            }
            Button Tool(string name,string action)=>StudioAction(name,()=>StartDraw(action),draw==action);
            var toolbar=surfaces?
                WrapPanelFor(Tool("Hauptzone","panel"),Tool("Randzone","perimeter"),Tool("Zuleitungszone","corridor"),
                    Tool("Blindfläche","exclusion"),Tool("Verteiler","manifold")):
                WrapPanelFor(StudioAction("Auswahl",()=>{CancelDrawing();Rebuild();}),Tool("Raumkontur","room"),
                    Room?.Contour==null?Tool("Wand","wall"):new Panel(),Tool("Teilwand","partition"),
                    Tool("Fenster","window"),Tool("Tür","door"),Tool("Durchgang","passage"),
                    StudioAction("Unterlage",()=>_=Try(OpenUnderlay)),Tool("Maßstab","scale"));
            if(!surfaces && model.Underlay!=null)
                toolbar.Children.Add(StudioAction("Unterlage entfernen",()=>Change(model with {Underlay=null})));
            if(surfaces)
            {
                toolset.Children.Add(Note($"{ActiveLevel.Name} · eigener Geschossverteiler"));
                toolset.Children.Add(StudioAction("FBH-System wählen",()=>_=Try(()=>EditFloorSystem()),true));
                toolset.Children.Add(Note("Ohne eigene Hauptzone gilt die Heizfläche des Raums. Randzonen werden separat belegt. Zuleitungszonen und Blindflächen bleiben frei von Heizschlangen."));
                toolset.Children.Add(StudioAction("Einbaubedingungen",()=>_=Try(EditCircuitBoundary)));
                if(ActiveLevel.CircuitBoundary is {} boundary)
                    toolset.Children.Add(Note($"Unter der Heizfläche {boundary.TemperatureC:N1} °C · R {boundary.ResistanceM2KW:N3} m²K/W"));
                else if(ActiveLevel.BaseM>0 || Layout.Levels.Any(l=>l.BaseM<ActiveLevel.BaseM) || model.Rooms.Any(r=>r.EffectiveCurves!=null))
                    toolset.Children.Add(Note("Temperatur und Wärmewiderstand unter der Heizfläche sind für dieses Geschoss noch offen.","#945017"));
                if(routed && result?.Rooms.SelectMany(r=>r.Runs).Any(run=>!run.CorridorRouted)==true)
                    toolset.Children.Add(Note("Anbindungen schematisch · Zuleitungszonen für eine Trassenprüfung erfassen.","#945017"));
                toolset.Children.Add(Note(result?.Network==null?"Zonen geben die Verlegebereiche und Anbindetrassen vor.":
                    $"{result.Rooms.Sum(r=>r.Runs.Length)} Kreise · {result.Rooms.SelectMany(r=>r.Runs).Sum(r=>r.LengthM):N0} m Rohr"));
            }
            if(IsPolygonTool)
            {
                var close=StudioAction("Kontur schließen",()=>_=Try(FinishSketch),true);
                close.IsEnabled=contourPoints.Count>=3;
                toolbar.Children.Add(close);
                toolbar.Children.Add(StudioAction("Letzten Punkt entfernen",()=>{
                    if(contourPoints.Count>0)contourPoints.RemoveAt(contourPoints.Count-1);Rebuild();
                }));
                toolbar.Children.Add(StudioAction("Abbrechen",()=>{CancelDrawing();Rebuild();}));
            }
            var modelPlan=PlanData;
            var rooms=new ComboBox { ItemsSource=model.Rooms.Select(r=>r.Name).ToArray(),
                SelectedIndex=Array.FindIndex(model.Rooms,r=>r.Id==roomId),HorizontalAlignment=HorizontalAlignment.Stretch };
            rooms.SelectionChanged+=(_,_)=>{if(rooms.SelectedIndex>=0)Select(model.Rooms[rooms.SelectedIndex].Id);};
            toolset.Children.Add(rooms);
            if(Room is {} roomSelection)
            {
                if(surfaces)
                {
                    if(roomSelection.FloorSystem is {} assigned)
                        toolset.Children.Add(Note($"{assigned.Supplier} · {assigned.Assembly}"+
                            (assigned.Bound==null?" · Lokale Datei fehlt oder hat einen anderen Stand.":"")));
                    toolset.Children.Add(StudioAction("Eigene Kennlinie hinzufügen",()=>_=Try(()=>EditSurfaceCharacteristic(roomSelection))));
                    foreach (var curve in roomSelection.EffectiveCurves ?? [])
                        toolset.Children.Add(StudioAction($"{curve.PitchM * 1000:G4} mm · {curve.Use switch { FieldUse.Main=>"Hauptzone",FieldUse.Perimeter=>"Randzone",_=>"Beide Zonen" }}",
                            ()=>_=Try(()=>EditSurfaceCharacteristic(roomSelection,curve))));
                    toolset.Children.Add(Details());
                }
                else
                {
                    var fields=Stack(7,T(roomSelection.Name,17,Ink,true),Note($"{roomSelection.FloorAreaM2:N1} m² · Höhe {roomSelection.HeightM:N2} m"));
                    var name=Entry(fields,"Raumname",roomSelection.Name);
                    var temperature=NumberEntry(fields,"Solltemperatur · °C",roomSelection.SetpointC);
                    Func<double> air=()=>roomSelection.AirChangesPerHour;
                    if(roomSelection.LoadInputs?.Air is {} flows)
                        fields.Children.Add(Note($"Effektive Außenluft {flows.EffectiveM3H:N1} m³/h · unter Weitere Raumwerte ändern"));
                    else air=NumberEntry(fields,"Luftwechsel · 1/h",roomSelection.AirChangesPerHour);
                    fields.Children.Add(StudioAction("Raumwerte übernehmen",()=>_=Try(()=>{
                        ReplaceRoom(roomSelection with {Name=name.Text?.Trim()??"",SetpointC=temperature(),AirChangesPerHour=air()});
                        return Task.CompletedTask;
                    })));
                    toolset.Children.Add(fields);
                }
                toolset.Children.Add(WrapPanelFor(StudioAction("Weitere Raumwerte",()=>_=Try(EditRoom)),
                    Tool("Kontur ändern","reshape"),
                    StudioAction("Raum entfernen",()=>_=Try(RemoveRoom))));
                if(surfaces)toolset.Children.Add(StudioAction("Verlegeflächen ersetzen",()=>_=Try(ClearHeatingAreas)));
            }
            if(modelPlan.Walls.FirstOrDefault(w=>w.Id==activeWall) is {} selected)
            {
                var type=modelPlan.WallTypes.Single(t=>t.Id==selected.TypeId);
                var room=model.Rooms.Single(r=>r.Id==selected.RoomId);
                var dimensions=Stack(4);
                foreach(var opening in modelPlan.Openings.Where(o=>o.WallId==selected.Id).OrderBy(o=>o.OffsetM))
                    dimensions.Children.Add(ButtonFor($"{OpeningLabel(opening.Kind)} · {opening.WidthM:N2} × {opening.HeightM:N2} m\n" +
                        $"UK {opening.SillM:N2} m · OK {opening.SillM+opening.HeightM:N2} m",async()=>await Try(()=>SaveOpening(opening))));
                toolset.Children.Add(Box(Stack(6,T($"{type.Assembly.Name}   ·   {selected.Id}",14,Ink,true),
                    Note($"{BuildingGeometry.Distance(selected.Start,selected.End):N2} m · {modelPlan.WallDepth(selected)*100:N1} cm dick"),
                    Note(selected.AdjacentId is {} other?$"{room.Name} ↔ {model.Rooms.Single(r=>r.Id==other).Name}":room.Name),
                    selected.Unheated is {} space?Note($"Unbeheizt · {space.TemperatureC:G} °C"):selected.Terrain==null?new Panel():Note(ExposureText(selected,room)),dimensions,
                    type.Category==WallCategory.Exterior?ButtonFor("Gelände / unbeheizter Raum",async()=>await Try(()=>EditTerrain(selected))):new Panel(),
                    WrapPanelFor(ButtonFor("Wand bearbeiten",async()=>await Try(()=>EditWall(room,selected.Start,selected.End,selected))),
                        ButtonFor("Öffnungen",async()=>await Try(()=>ManageOpenings(selected))),
                        ButtonFor("Schichtdicken",async()=>await Try(()=>EditAssembly(type.Assembly.Name,type.Assembly,
                            value=>model with {Plan=modelPlan with {WallTypes=modelPlan.WallTypes.Select(t=>
                                t.Id==type.Id?t with {Assembly=value}:t).ToArray()}}))),
                        selected.FromContour?new Panel():ButtonFor("Wand entfernen",async()=>await Try(()=>DeleteWall(selected))))),pad:10));
            }
            if(surfaces)toolset.Children.Add(ButtonFor("3D-Bauteilbibliothek",async()=>await Try(EditEquipment)));
            if(surfaces)toolset.Children.Add(ButtonFor("Verlegemuster · "+PatternName(modelPlan.Pattern?.Pattern??CoilPattern.Meander),async()=>await Try(EditPattern)));
            if(surfaces)toolset.Children.Add(ButtonFor(model.Installation==null?"Montagevorgaben ergänzen":"Montagevorgaben bearbeiten",
                async()=>await Try(EditInstallation)));
            if(surfaces&&modelPlan.Walls.Length>0)
                toolset.Children.Add(ButtonFor("Zonen vorschlagen",async()=>await Try(ProposeZones)));
            if(modelPlan.Zones.Length>0)toolset.Children.Add(ButtonFor("Zonen verwalten",async()=>await Try(EditZones)));
            if(modelPlan.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor))
                toolset.Children.Add(Note("Zuleitungszone in Blau. Der Verteiler wird vom gesetzten Ursprung aus nach rechts belegt."));
            return WithInspector(Vertical("Auto,*",toolbar,map),toolset);
        }
    }
}
