using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;
using Point = LoopForge.Core.Point;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        string? activeWall;
        BuildingPlan PlanData=>BuildingGeometry.FromLegacy(model);

        static readonly HttpClient ClimateHttp=new(new HttpClientHandler { AllowAutoRedirect=false })
        {
            Timeout=TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize=65536
        };

        async Task EditSite()
        {
            const string temperatureLabel="Auslegungs-Außentemperatur · °C";
            var fields=Stack(10);
            var prior=model.Site;
            var town=Entry(fields,"Ort",prior?.Municipality);
            var code=Entry(fields,"Postleitzahl",prior?.PostalCode);
            var country=Entry(fields,"Land",prior?.Country??"Deutschland");
            var status=Note("");
            var climate=prior?.Bwp;
            var local=prior?.Local;
            var token=Environment.GetEnvironmentVariable("LOOPFORGE_BWP_TOKEN")?.Trim();
            using var lookupLifetime=new CancellationTokenSource();
            var tokenForLookup=lookupLifetime.Token;
            bool lookingUp=false;
            var offline=ButtonFor("Klimawert offline suchen",primary:true);
            var lookup=ButtonFor("BWP online abrufen");
            lookup.IsVisible=!string.IsNullOrEmpty(token);
            fields.Children.Add(WrapPanelFor(offline,lookup));
            fields.Children.Add(status);
            var temp=Entry(fields,temperatureLabel,prior==null?null:model.OutsideC.ToString("R"));
            var source=Entry(fields,"Quelle oder Begründung",prior?.Reference);
            var assumed=new CheckBox { Content="Vorläufiger Klimawert",IsChecked=prior?.Assumed??true };
            fields.Children.Add(assumed);
            var manual=ButtonFor("Klimawert manuell bearbeiten");
            fields.Children.Add(manual);
            fields.Children.Add(ButtonFor("BWP-Klimakarte öffnen",async()=>
            {
                if(!await owner.Launcher.LaunchUriAsync(new Uri("https://www.waermepumpe.de/werkzeuge/klimakarte/")))
                    status.Text="Die Klimakarte konnte nicht geöffnet werden.";
            }));

            string? boundCode=prior?.PostalCode;
            string? boundCountry=prior?.Country;
            void ApplyLookup(ClimateLocation found)
            {
                climate=found.Bwp;local=found.Local;
                boundCode=found.PostalCode;boundCountry=found.Country;
                town.Text=found.Municipality;
                temp.Text=(climate?.DesignOutsideC??local!.DesignOutsideC).ToString("R");
                source.Text=found.Reference;
                assumed.IsChecked=found.Assumed;
                RefreshFields();
            }
            void RefreshLookup()
            {
                bool exactCode=country.Text?.Trim()=="Deutschland" && GermanClimate.IsPostalCode(code.Text?.Trim()??"");
                offline.IsEnabled=!lookingUp && exactCode;
                lookup.IsEnabled=!lookingUp && exactCode && !string.IsNullOrEmpty(token);
            }
            void RefreshFields()
            {
                bool fromCatalog=climate!=null || local!=null;
                town.IsReadOnly=temp.IsReadOnly=source.IsReadOnly=fromCatalog;
                assumed.IsEnabled=!fromCatalog;
                manual.IsVisible=fromCatalog;
                status.Text=local!=null
                    ? $"Lokaler Schätzwert · Datensatz {local.Version} · Jahresmittel {local.AnnualMeanC:N1} °C · Bezugshöhe {local.ReferenceAltitudeM:N0} m"
                    : climate!=null
                        ? $"BWP-Datensatz für {climate.PostalCode} · abgerufen am {climate.RetrievedAt.LocalDateTime:d}"
                        : "Die Offline-Suche nutzt abgeleitete Auslegungswerte. Für einen Tabellenwert die Quelle prüfen und manuell übernehmen.";
                RefreshLookup();
            }
            void AddressChanged()
            {
                if(boundCountry!=null && (boundCode!=code.Text?.Trim() || boundCountry!=country.Text?.Trim()))
                {
                    climate=null;local=null;boundCode=boundCountry=null;
                    town.Text=temp.Text=source.Text="";
                    assumed.IsChecked=true;
                }
                RefreshFields();
            }
            offline.Click+=(_,_)=>{
                var found=LocalClimate.Find(code.Text?.Trim()??"");
                if(found==null)status.Text="Keine exakte PLZ im lokalen Datensatz. Bitte eine dokumentierte Quelle verwenden.";
                else ApplyLookup(found);
            };
            lookup.Click+=async(_,_)=>{
                string requested=code.Text?.Trim()??"";
                lookingUp=true;
                RefreshLookup();
                status.Text="BWP-Klimadaten werden abgerufen …";
                try
                {
                    var found=await new GermanClimate(ClimateHttp).LookupAsync(requested,token!,tokenForLookup);
                    if(tokenForLookup.IsCancellationRequested)return;
                    if(requested!=code.Text?.Trim() || country.Text?.Trim()!="Deutschland")
                    {
                        status.Text="Standort geändert. Bitte die aktuelle PLZ abrufen.";
                        return;
                    }
                    ApplyLookup(found);
                }
                catch(OperationCanceledException) when(tokenForLookup.IsCancellationRequested) { }
                catch(ClimateLookupException e)
                {
                    status.Text=e.Error switch {
                        ClimateLookupError.Access=>"Der BWP-Zugang dieser Installation wurde abgelehnt.",
                        ClimateLookupError.Rejected=>"BWP konnte diese PLZ nicht auflösen oder hat die Anfrage abgelehnt.",
                        ClimateLookupError.InvalidResponse=>"Die BWP-Antwort enthält keinen passenden gültigen Klimawert.",
                        _=>"BWP ist gerade nicht erreichbar."
                    }+" Bitte erneut versuchen oder den Wert aus einer dokumentierten Quelle eingeben.";
                }
                finally
                {
                    lookingUp=false;
                    if(!tokenForLookup.IsCancellationRequested)RefreshLookup();
                }
            };
            manual.Click+=(_,_)=>{
                climate=null;local=null;
                source.Text="";
                assumed.IsChecked=true;
                RefreshFields();
                temp.Focus();
            };
            code.TextChanged+=(_,_)=>AddressChanged();
            country.TextChanged+=(_,_)=>AddressChanged();
            RefreshFields();

            await Form("Standort und Auslegungsklima",fields,()=>{
                string postal=code.Text?.Trim()??"";
                string nation=country.Text?.Trim()??"";
                if(nation=="Deutschland" && (postal.Length!=0 || assumed.IsChecked!=true) && !GermanClimate.IsPostalCode(postal))
                    throw new InvalidDataException("Für Deutschland eine fünfstellige Postleitzahl eingeben.");
                double outside=ParseNumber(temp.Text,temperatureLabel);
                var site=new ClimateLocation(town.Text?.Trim()??"",postal,nation,source.Text?.Trim()??"",assumed.IsChecked==true)
                    {Bwp=climate,Local=local};
                Change(model with {OutsideC=outside,Site=site});
                return Task.FromResult(true);
            });
            await lookupLifetime.CancelAsync();
        }

        static string ClimateSource(ClimateLocation site) => site.Local is {} local
            ? $"{site.Reference} · {local.Version} · Jahresmittel {local.AnnualMeanC:N1} °C · Bezugshöhe {local.ReferenceAltitudeM:N0} m"
            : site.Bwp is {} snapshot
            ? $"{site.Reference} · {snapshot.RetrievedAt.LocalDateTime:d}" +
                (snapshot.AnnualMeanC is double mean?$" · Jahresmittel {mean:N1} °C":"") +
                (snapshot.ReferenceAltitudeM is double altitude?$" · Bezugshöhe {altitude:N0} m":"")
            : site.Reference+(site.Assumed?" · Vorläufig":" · Manuell erfasst");

        static string Category(WallCategory c)=>c==WallCategory.Exterior?"Außenwand":"Innenwand";

        Control WallTypeSettings()
        {
            var plan=PlanData;
            var rows=Stack(8,T("Wandtypen",15,Ink,true));
            foreach(var type in plan.WallTypes)
            {
                if(type.SourceDepthM is double depth)rows.Children.Add(Note($"IFC-Wandbreite {depth*100:N1} cm · Schichten für die Wärmeberechnung separat prüfen."));
                rows.Children.Add(AssemblyRow($"{type.Id} · {Category(type.Category)}",type.Assembly,assembly=>
                    model with {Plan=plan with {WallTypes=plan.WallTypes.Select(t=>t.Id==type.Id?t with {Assembly=assembly}:t).ToArray()}}));
            }
            rows.Children.Add(Row(
                ButtonFor("Außenwandtyp hinzufügen",async()=>await Try(()=>AddType(WallCategory.Exterior))),
                ButtonFor("Innenwandtyp hinzufügen",async()=>await Try(()=>AddType(WallCategory.Interior)))));
            return rows;
        }

        async Task AddType(WallCategory category)
        {
            var plan=PlanData;
            var id=NewId(category==WallCategory.Exterior?"AW":"IW",plan.WallTypes.Select(t=>t.Id));
            var seed=plan.WallTypes.First(t=>t.Category==category).Assembly with {Name=Category(category)+" "+id.Split('-')[1]};
            await EditAssembly($"{Category(category)} · {id}",seed,assembly=>model with {
                Plan=plan with {WallTypes=[..plan.WallTypes,new(id,category,assembly)]}});
        }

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
                WrapPanelFor(Tool("Verlegefläche","panel"),Tool("Randzone","perimeter"),Tool("Zuleitungszone","corridor"),
                    Tool("Aussparung","exclusion"),Tool("Verteiler","manifold")):
                WrapPanelFor(StudioAction("Auswahl",()=>{CancelDrawing();Rebuild();}),Tool("Raumkontur","room"),
                    Room?.Contour==null?Tool("Wand","wall"):new Panel(),Tool("Teilwand","partition"),
                    Tool("Fenster","window"),Tool("Tür","door"),Tool("Durchgang","passage"),
                    StudioAction("Unterlage",()=>_=Try(OpenUnderlay)),Tool("Maßstab","scale"));
            if(!surfaces && model.Underlay!=null)
                toolbar.Children.Add(StudioAction("Unterlage entfernen",()=>Change(model with {Underlay=null})));
            if(surfaces)
            {
                toolset.Children.Add(Note($"{ActiveLevel.Name} · eigener Geschossverteiler"));
                toolset.Children.Add(StudioAction("Einbaubedingungen",()=>_=Try(EditCircuitBoundary)));
                if(ActiveLevel.CircuitBoundary is {} boundary)
                    toolset.Children.Add(Note($"Unter der Heizfläche {boundary.TemperatureC:N1} °C · R {boundary.ResistanceM2KW:N3} m²K/W"));
                else if(ActiveLevel.BaseM>0 || Layout.Levels.Any(l=>l.BaseM<ActiveLevel.BaseM) || model.Rooms.Any(r=>r.SurfaceCharacteristics!=null))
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
                    toolset.Children.Add(StudioAction("Systemkennlinie hinzufügen",()=>_=Try(()=>EditSurfaceCharacteristic(roomSelection))));
                    foreach (var curve in roomSelection.SurfaceCharacteristics ?? [])
                        toolset.Children.Add(StudioAction($"{curve.PitchM * 1000:N0} mm · {curve.Assembly}",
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
            if(modelPlan.Zones.Length>0)toolset.Children.Add(ButtonFor("Zonen verwalten",async()=>await Try(EditZones)));
            if(modelPlan.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor))
                toolset.Children.Add(Note("Zuleitungszone in Blau. Der Verteiler wird vom gesetzten Ursprung aus nach rechts belegt."));
            return WithInspector(Vertical("Auto,*",toolbar,map),toolset);
        }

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

        async Task EditWall(FloorRoom room,Point a,Point b,PlanWall? existing=null,bool partition=false)
        {
            if(BuildingGeometry.Distance(a,b)<.01)throw new InvalidDataException("Wand braucht zwei verschiedene Punkte.");
            var plan=PlanData;
            bool free=partition || existing?.Form==WallForm.Partition;
            bool shared=existing?.AdjacentId!=null;
            var options=plan.WallTypes.Where(t=>t.Category==(shared||free?WallCategory.Interior:WallCategory.Exterior)).ToArray();
            var types=new ComboBox{ItemsSource=options.Select(t=>$"{t.Assembly.Name} · {(t.SourceDepthM??t.Assembly.Layers.Sum(l=>l.ThicknessM))*100:N1} cm · {t.Id}").ToArray(),
                SelectedIndex=existing==null?0:Array.FindIndex(options,t=>t.Id==existing.TypeId)};
            string id=existing?.Id??NewId("W",plan.Walls.Select(w=>w.Id));
            var control=Stack(10,Note($"{room.Name} · {BuildingGeometry.Distance(a,b):N2} m"),
                T("Wandaufbau",13,Ink,true),types);
            var form=new ComboBox{ItemsSource=new[]{"Durchgehende Wand","Offene Raumgrenze","Niedrige Wand"},
                SelectedIndex=existing?.Form switch {WallForm.OpenBoundary=>1,WallForm.Low=>2,_=>0}};
            if(shared)control.Children.Add(Stack(4,T("Abgrenzung",13,Ink,true),form));
            var heightFields=Stack(5);
            double maximum=Math.Min(room.HeightM,model.Rooms.FirstOrDefault(r=>r.Id==existing?.AdjacentId)?.HeightM??room.HeightM);
            var height=NumberEntry(heightFields,"Wandhöhe · m",existing?.HeightM??(free?maximum:Math.Min(1.1,maximum)));
            heightFields.IsVisible=free || shared && form.SelectedIndex==2;
            form.SelectionChanged+=(_,_)=>heightFields.IsVisible=free || shared && form.SelectedIndex==2;
            control.Children.Add(heightFields);
            await Form(free?"Teilwand":"Wand bearbeiten",control,()=>{
                var picked=options[types.SelectedIndex];
                WallForm shape=free?WallForm.Partition:shared?(WallForm)form.SelectedIndex:WallForm.Full;
                var item=new PlanWall(id,picked.Id,room.Id,existing?.AdjacentId,a,b)
                {
                    FaceOffsetM=existing?.FaceOffsetM,Unheated=existing?.Unheated,Terrain=existing?.Terrain,FromContour=existing?.FromContour??false,Form=shape,
                    HeightM=heightFields.IsVisible?height():null
                };
                activeWall=id;
                Change(model with {Plan=plan with {Walls=[..plan.Walls.Where(w=>w.Id!=id),item]}});
                return Task.FromResult(true);
            });
        }

        static (double Offset,double Error) ProjectOnWall(PlanWall w,Point p)
        {
            double length=BuildingGeometry.Distance(w.Start,w.End);
            double distance=((p.X-w.Start.X)*(w.End.X-w.Start.X)+(p.Y-w.Start.Y)*(w.End.Y-w.Start.Y))/length;
            double offset=Math.Clamp(distance,0,length);
            return (offset,BuildingGeometry.Distance(p,BuildingGeometry.Along(w,offset)));
        }

        async Task CreateOpening(PlanWall wall,Point a,Point b,OpeningKind kind)
        {
            var plan=PlanData;
            double first=ProjectOnWall(wall,a).Offset,second=ProjectOnWall(wall,b).Offset;
            double width=Math.Abs(second-first);
            if(width<.05)throw new InvalidDataException("Öffnungsbreite muss mindestens 5 cm betragen.");
            double top=wall.HeightM??model.Rooms.Where(r=>r.Id==wall.RoomId||r.Id==wall.AdjacentId).Min(r=>r.HeightM);
            double sill=kind==OpeningKind.Window?Math.Min(.9,top*.4):0;
            double height=Math.Min(top-sill,kind==OpeningKind.Window?1.2:2.05);
            var opening=new WallOpening(NewId("O",plan.Openings.Select(o=>o.Id)),wall.Id,kind,
                Math.Min(first,second),width,height,model.OpeningUw){SillM=sill};
            await SaveOpening(opening);
        }

        static string OpeningLabel(OpeningKind kind)=>kind switch
        {OpeningKind.Door=>"Tür",OpeningKind.Passage=>"Durchgang",_=>"Fenster"};

        async Task SaveOpening(WallOpening input)
        {
            var plan=PlanData;
            var fields=Stack(9,Note($"{input.WallId} · {input.Id}"));
            var kind=new ComboBox {ItemsSource=Enum.GetValues<OpeningKind>().Select(OpeningLabel).ToArray(),SelectedIndex=(int)input.Kind};
            fields.Children.Add(kind);
            var position=NumberEntry(fields,"Abstand vom Wandanfang · m",input.OffsetM);
            var width=NumberEntry(fields,"Breite · m",input.WidthM);
            var height=Entry(fields,"Lichte Laibungshöhe · m",input.HeightM.ToString("G10"));
            var sill=Entry(fields,"Unterkante der Laibung über Fertigfußboden · m",input.SillM.ToString("G10"));
            var head=Note("");
            fields.Children.Add(head);
            double ReadHeight()=>ParseNumber(height.Text,"Laibungshöhe");
            double ReadSill()=>kind.SelectedIndex==(int)OpeningKind.Window?ParseNumber(sill.Text,"Unterkante"):0;
            void UpdateHead()
            {
                try { head.Text=$"Oberkante der Laibung · {ReadSill()+ReadHeight():N2} m über Fertigfußboden"; }
                catch(FormatException) {head.Text="Unterkante und Laibungshöhe vervollständigen.";}
            }
            height.TextChanged+=(_,_)=>UpdateHead();
            sill.TextChanged+=(_,_)=>UpdateHead();
            kind.SelectionChanged+=(_,_)=>UpdateHead();
            UpdateHead();
            var thermal=Stack(5);
            var u=NumberEntry(thermal,"U-Wert · W/(m²K)",input.U);
            thermal.IsVisible=input.Kind!=OpeningKind.Passage;
            kind.SelectionChanged+=(_,_)=>thermal.IsVisible=kind.SelectedIndex!=(int)OpeningKind.Passage;
            fields.Children.Add(thermal);
            await Form("Öffnung auf der Wand",fields,()=>{
                var choice=(OpeningKind)kind.SelectedIndex;
                Change(model with {Plan=plan with {Openings=[..plan.Openings.Where(o=>o.Id!=input.Id),
                    input with {Kind=choice,OffsetM=position(),WidthM=width(),HeightM=ReadHeight(),
                        SillM=ReadSill(),U=thermal.IsVisible?u():input.U}]}});
                activeWall=input.WallId;return Task.FromResult(true);
            });
        }

        async Task ManageOpenings(PlanWall wall)
        {
            var work=PlanData.Openings.Where(o=>o.WallId==wall.Id).ToArray();
            if(work.Length==0){SetNote("Fenster oder Tür direkt auf dieser Wand einzeichnen.");return;}
            var select=new ComboBox {ItemsSource=work.Select(o=>$"{o.Id} · {OpeningLabel(o.Kind)} · {o.WidthM:N2} m").ToArray(),SelectedIndex=0};
            var remove=new CheckBox{Content="Ausgewählte Öffnung entfernen"};
            bool chosen=await Form("Öffnung auswählen",Stack(9,select,remove),()=>Task.FromResult(true),"Weiter");
            if(!chosen)return;
            var item=work[select.SelectedIndex];
            if(remove.IsChecked==true){var p=PlanData;Change(model with {Plan=p with {Openings=p.Openings.Where(o=>o.Id!=item.Id).ToArray()}});}
            else await SaveOpening(item);
        }

        async Task DeleteWall(PlanWall wall)
        {
            var plan=PlanData;
            await Form("Wand entfernen",Note($"{wall.Id} und zugehörige Öffnungen entfernen."),()=>{
                Change(model with {Plan=plan with {Walls=plan.Walls.Where(w=>w.Id!=wall.Id).ToArray(),
                    Openings=plan.Openings.Where(o=>o.WallId!=wall.Id).ToArray()}});
                activeWall=null;return Task.FromResult(true);},"Entfernen");
        }

        static string ZoneName(FloorZoneKind kind)=>kind switch
        { FloorZoneKind.Corridor=>"Zuleitungszone",FloorZoneKind.Perimeter=>"Randzone",FloorZoneKind.Heating=>"Verlegefläche",_=>"Aussparung" };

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
            if(kind!=FloorZoneKind.Perimeter){Save(null);return;}
            var fields=Stack(8,Note($"{zone.AreaM2:N2} m²"));
            var pitchInput=NumberEntry(fields,"Maximaler Rohrabstand · cm",12);
            await Form(ZoneName(kind),fields,()=>{Save(pitchInput()/100);return Task.FromResult(true);});
        }

        async Task EditZones()
        {
            var plan=PlanData;
            var zones=plan.Zones;
            var pick=new ComboBox {ItemsSource=zones.Select(z=>$"{ZoneName(z.Kind)} · {z.Id} · {z.AreaM2:N2} m²").ToArray(),SelectedIndex=0};
            await Form("Zone entfernen",Stack(10,pick),()=>{
                Change(model with {Plan=plan with {Zones=zones.Where(z=>z.Id!=zones[pick.SelectedIndex].Id).ToArray()}});
                return Task.FromResult(true);
            },"Entfernen");
        }
    }
}
