using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        void GoTo(PlanningStage target)
        {
            if(busy)return;
            stage=target;CancelDrawing();Rebuild();
        }

        Control GuideWorkspace()
        {
            var steps=Enum.GetValues<PlanningStage>().Select(s=>{
                var button=StudioAction($"{(int)s+1}   {PlanningGuide.Label(s)}",()=>GoTo(s),stage==s);
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
                button.HorizontalContentAlignment=HorizontalAlignment.Center;
                button.Margin=new(0,0,6,0);
                return button;
            }).ToArray();
            var header=GridOf("*,*,*,*,*",steps);
            header.Margin=new(0,0,-6,12);
            var body=stage switch
            {
                PlanningStage.Building=>GuideBuilding(),
                PlanningStage.Rooms=>GuideRooms(false),
                PlanningStage.Emitters=>GuideRooms(true),
                PlanningStage.Results=>GuideResults(),
                _=>GuideDocuments()
            };
            var back=StudioAction("Zurück",()=>GoTo(stage-1));
            back.IsVisible=stage!=PlanningStage.Building;
            var next=fileConflict && location!=null?StudioAction("Kopie speichern",()=>_=Try(SaveCopy),true):
                stage==PlanningStage.Documents?StudioAction("Projekt speichern",()=>_=Try(SaveStudy),true):
                StudioAction("Weiter · "+PlanningGuide.Label(stage+1),()=>GoTo(stage+1),true);
            var msg=scheduled!=null?"Heizlast und Auslegung werden aktualisiert …":
                guideProblem??"Auslegung berechnet · Annahmen und Nachweise prüfen.";
            var status=Note(msg.Split('\n')[0],guideProblem!=null && scheduled==null?"#954315":Muted);
            status.MaxLines=2;status.VerticalAlignment=VerticalAlignment.Center;
            ToolTip.SetTip(status,msg);
            status.Margin=new(10,0);
            var related=attention==PlanningStage.Emitters && routed && result!=null?
                PlanningGuide.FirstEmitterIssue(result)?.Input.Id:null;
            var fix=StudioAction("Prüfen",()=>{
                if(attention==PlanningStage.Rooms && Layout.Levels.FirstOrDefault(
                    level=>Layout.Project(project,level.Id).Rooms.Length==0) is {} empty)SwitchLevel(empty.Id);
                if(related!=null)roomId=related;
                GoTo(attention);
            });
            fix.IsVisible=scheduled==null && guideProblem!=null && (attention!=stage || related!=null && roomId!=related);
            var footer=GridOf("Auto,*,Auto",back,status,Row(fix,next));footer.Margin=new(0,12,0,0);
            return Vertical("Auto,*,Auto",header,body,footer);
        }

        Control GuideBuilding()
        {
            var levels=Layout.Levels.OrderByDescending(x=>x.BaseM).ToArray();
            var count=levels.Sum(x=>Layout.Project(project,x.Id).Rooms.Length);
            var climate=Box(Stack(9,T("Standort",17,Ink,true),
                Note(model.Site is {} site?$"{site.PostalCode} {site.Municipality} · {project.OutsideC:N1} °C\n{ClimateSource(site)}":
                    "Ort und Auslegungstemperatur sind die Grundlage der Heizlast."),
                StudioAction(model.Site==null?"Standort festlegen":"Standort ändern",()=>_=Try(EditSite),model.Site==null)));
            var floorInfo=Stack(8,T("Geschosse",17,Ink,true));
            foreach(var level in levels)
            {
                var rooms=Layout.Project(project,level.Id).Rooms.Length;
                var pick=StudioAction("",()=>{SwitchLevel(level.Id);GoTo(PlanningStage.Rooms);});
                pick.HorizontalAlignment=pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                pick.Content=GridOf("*,Auto",T(level.Name,13,Ink,true),T($"{level.HeightM:N2} m · {rooms} Räume",12,Muted));
                floorInfo.Children.Add(pick);
            }
            if(project.EnvelopeSource==null)floorInfo.Children.Add(StudioAction("Geschosse bearbeiten",()=>_=Try(EditLayout)));
            else floorInfo.Children.Add(Note("Geometrie aus Revit · Änderungen im Modell synchronisieren."));
            var envelope=Box(Stack(9,T("Gebäudehülle",17,Ink,true),
                Note(!IfcReview.Current(project)?"IFC-Import · Zuordnungen und Annahmen vor der Heizlast prüfen.":
                    project.EnvelopeSource!=null && !project.ReviewedModelAssumptions?"Revit-Aufbauten und Randbedingungen prüfen.":
                    "Wände, Boden, Decken und Fenster beeinflussen die Wärmeverluste."),
                StudioAction(project.IfcSource==null?"Bauteile prüfen":"IFC-Import prüfen",()=>Navigate(InputView))));
            Control preview=count==0?Stack(14,T("Mit dem Grundriss beginnen",19,Ink,true),
                Note("Räume auf einer Unterlage nachzeichnen oder die Eckpunkte direkt im Grundriss setzen."),
                WrapPanelFor(StudioAction("Raum zeichnen",()=>StartDraw("room"),true),
                    StudioAction("Unterlage laden",BeginImport))):
                Vertical("Auto,*,Auto",T(project.Name,18,Ink,true),new BuildingView(project,levelId,buildingCamera,false),
                    Note($"{count} Räume · Mit gedrückter Maustaste drehen und mit dem Mausrad zoomen."));
            return GridOf("*,14,336",Box(preview),new Border(),
                new ScrollViewer{Content=Stack(10,climate,Box(floorInfo),envelope)});
        }

        async Task EditSetpoint()
        {
            if(Room is not {} room)return;
            var pane=Stack(10,Note(room.Name+" · Die übrigen Raumdaten bleiben erhalten."));
            var value=NumberEntry(pane,"Gewünschte Raumtemperatur · °C",room.SetpointC);
            await Form("Solltemperatur",pane,()=>{
                ReplaceRoom(room with {SetpointC=value()});
                return Task.FromResult(true);
            });
        }

        async Task ChooseHeating()
        {
            if(Room is not {} room)return;
            var current=room.Heating?.FloorShare??1;
            var existing=room.Heating?.Groups().Length>0;
            var system=new ComboBox{ItemsSource=new[]{
                    existing?"Fußbodenheizung zuerst, Heizkörper für die Restlast":"Fußbodenheizung",
                    "Heizkörper","Fußbodenheizung und Heizkörper mit festem Anteil"},
                SelectedIndex=current==1?0:current==0?1:2,HorizontalAlignment=HorizontalAlignment.Stretch};
            var split=Stack(6,Note("Welchen Anteil des Auslegungsziels soll die Fußbodenheizung übernehmen?"));
            var percent=Entry(split,"Anteil Fußbodenheizung · %",current is >0 and <1?(current*100).ToString("R"):null);
            system.Name="GuideSystem";percent.Name="GuideFloorShare";
            var hint=Note("");
            void DescribeChoice()
            {
                split.IsVisible=system.SelectedIndex==2;
                hint.Text=system.SelectedIndex switch
                {
                    0=>existing?"Heizkörper decken nur die verbleibende Leistung. Du kannst einzelne Positionen in ihren Details entfernen.":
                        "Für die Auslegung werden Heizflächen, Systemkennlinie und Einbaubedingungen benötigt.",
                    1=>"Die Raumlast wird den Heizkörpern zugeordnet. Vorhandene Bodenflächen bleiben im Projekt.",
                    _=>"Die Heizkörper übernehmen auch die Leistung, die der Boden bei der gewählten Temperatur nicht liefern kann."
                };
                if(!existing && system.SelectedIndex!=0)hint.Text+=" Anschließend einen Heizkörper hinzufügen.";
            }
            system.SelectionChanged+=(_,_)=>DescribeChoice();
            DescribeChoice();
            await Form("Heizsystem wählen",Stack(12,T(room.Name,16,Ink,true),system,split,hint),()=>{
                double share=system.SelectedIndex switch
                {
                    0=>1,1=>0,
                    _=>ParseNumber(percent.Text,"Anteil Fußbodenheizung") is >0 and <100 and var number?number/100:
                        throw new InvalidDataException("Für beide Systeme einen Anteil über 0 und unter 100 % angeben.")
                };
                if(current!=share)ReplaceRoom(PlanningGuide.WithFloorShare(room,share));
                return Task.FromResult(true);
            });
        }

        Control GuideRooms(bool emitters)
        {
            var list=Stack(10,T(emitters?"Wärme verteilen":"Raum auswählen",17,Ink,true));
            if(model.Rooms.Length==0)
            {
                list.Children.Add(Note("Auf diesem Geschoss fehlen die Räume."));
                list.Children.Add(StudioAction("Raum zeichnen",()=>StartDraw("room"),true));
                return Box(list);
            }
            var room=Room??model.Rooms[0];
            roomId=room.Id;
            var selection=new ComboBox{ItemsSource=model.Rooms.Select(r=>r.Name+" · "+r.Id).ToArray(),
                SelectedIndex=Array.IndexOf(model.Rooms,room),HorizontalAlignment=HorizontalAlignment.Stretch};
            selection.SelectionChanged+=(_,_)=>{if(selection.SelectedIndex>=0)Select(model.Rooms[selection.SelectedIndex].Id);};
            list.Children.Add(selection);
            var value=result?.Rooms.Single(x=>x.Input.Id==room.Id);
            list.Children.Add(Note($"{room.FloorAreaM2:N1} m² · {room.HeightM:N2} m Raumhöhe · {room.SetpointC:G} °C"));
            list.Children.Add(T(value==null?"Heizlast offen":$"{value.DesignLoadW:N0} W Heizlast",19,Ink,true));
            if(!emitters)
            {
                list.Children.Add(StudioAction("Solltemperatur ändern",()=>_=Try(EditSetpoint),true));
                list.Children.Add(StudioAction("Alle Raumwerte",()=>_=Try(EditRoom)));
                if(RoomDefaults.Missing(room) is {Length:>0} missing)
                    list.Children.Add(Note(missing+" · In den Raumwerten ergänzen.","#954315"));
                if(issues.FirstOrDefault(x=>x.RoomId==room.Id) is {} issue)
                    list.Children.Add(Note(issue.Describe(room),"#954315"));
                if(project.EnvelopeSource==null)list.Children.Add(StudioAction("Raum hinzufügen",()=>StartDraw("room")));
                list.Children.Add(StudioAction("Grundriss bearbeiten",()=>{showIssues=issues.Length>0;Navigate(PlanView);}));
            }
            else
            {
                var groups=room.Heating?.Groups()??[];
                var share=room.Heating?.FloorShare??1;
                list.Children.Add(Note($"Anteil Fußbodenheizung {share:P0} · {groups.Sum(g=>g.Input.Count)} Heizkörper"));
                list.Children.Add(StudioAction("Heizsystem wählen",()=>_=Try(ChooseHeating),true));
                foreach(var group in groups)
                    list.Children.Add(StudioAction(group.Input.Product??"Heizkörper bearbeiten",()=>_=Try(()=>EditRoomHeating(group))));
                if(share<1 && groups.Length==0)
                    list.Children.Add(Note("Ein Heizkörper mit belegten Leistungsdaten fehlt noch.","#954315"));
                list.Children.Add(StudioAction(groups.Length==0?"Heizkörper hinzufügen":"Heizkörper ergänzen",()=>_=Try(()=>EditRoomHeating(null))));
                if(share>0)
                {
                    bool curve=room.EffectiveCurves?.Length>0 && room.Exchange!=null;
                    list.Children.Add(Note(curve?"Systemkennlinie hinterlegt.":"Für die Berechnung fehlen Systemkennwerte der Fußbodenheizung.",
                        curve?Muted:"#954315"));
                    list.Children.Add(StudioAction("FBH-System wählen",()=>_=Try(()=>EditFloorSystem(room)),true));
                    list.Children.Add(StudioAction(curve?"Kennlinie prüfen":"Kennlinie erfassen",
                        ()=>_=Try(()=>EditSurfaceCharacteristic(room,room.EffectiveCurves?.FirstOrDefault()))));
                    list.Children.Add(StudioAction("Einbaubedingungen",()=>_=Try(EditCircuitBoundary)));
                }
                list.Children.Add(StudioAction("Heizflächen und Zonen",()=>Navigate(SurfacesView)));
                list.Children.Add(StudioAction($"Vorlauf/Rücklauf · {project.FlowC:G}/{project.ReturnC:G} °C",()=>_=Try(EditBuilding)));
                if(routed)list.Children.Add(StudioAction("Anlage und Anschlüsse",()=>_=Try(EditDistribution)));
            }
            var map=MakePlan();
            var line=GridOf("*,Auto",Note("Raum im Plan anklicken · "+ActiveLevel.Name),StudioAction("Einpassen",map.Fit));
            return GridOf("*,14,310",Box(Vertical("Auto,*",line,map),pad:12),new Border(),Box(new ScrollViewer{Content=list},pad:14));
        }

        Control GuideResults()
        {
            if(result is not {} study)
                return Box(Stack(10,T("Heizlast noch offen",18,Ink,true),
                    Note(scheduled!=null?"Die Berechnung läuft.":guideProblem??"Eingaben prüfen."),
                    StudioAction("Eingaben öffnen",()=>GoTo(attention))));
            var review=PlanningGuide.Delivery(study);
            bool predicted=review.Point!=null;
            double Missing(RoomFloor room)=>review.Find(room.Input.Id)?.DeficitW??room.DeficitW;
            var header=Metrics(Metric("Heizlast · "+ActiveLevel.Name,$"{study.Rooms.Sum(x=>x.DesignLoadW)/1000:N2} kW",
                    $"{study.Rooms.Length} Räume"),
                Metric("Fehlleistung",routed?$"{study.Rooms.Sum(Missing):N2} W":"offen",
                    predicted?"Am berechneten Durchfluss":"Auslegung der Heizflächen"),
                Metric("Volumenstrom",study.Hydraulics?.Links.Single(x=>x.Id=="pump") is {} pump?$"{pump.FlowM3S*3600000:N1} l/h":"offen","Berechneter Pumpenbetrieb"));
            var rooms=Stack(8,T("Deckung je Raum",17,Ink,true),
                Note(predicted?"Abgabe am berechneten Durchfluss · Fehlleistung und Überschuss je Raum":
                    "Kapazität bei Auslegungstemperaturen · Die Abgabe am Betriebspunkt ist noch offen."));
            foreach(var r in study.Rooms.OrderByDescending(Missing))
            {
                var point=review.Find(r.Input.Id);
                bool shortfall=point?.UnderTarget??(r.DeficitW>0);
                string value=!routed?"offen":shortfall?$"{Missing(r):N2} W fehlen":
                    point!=null?$"{point.SurplusW:N2} W Überschuss":$"{r.CombinedReserveW:N1} W Reserve";
                var button=ButtonFor("",()=>{roomId=r.Input.Id;GoTo(PlanningStage.Emitters);});
                button.HorizontalAlignment=button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.Content=GridOf("*,110,140",T(r.Input.Name,13,Ink,true),T($"{r.DesignLoadW:N0} W Last",12,Muted),
                    T(value,13,routed && shortfall?"#A44121":StudioAccent,true));
                if(point!=null)ToolTip.SetTip(button,$"{point.UsefulW:N2} W von {point.TargetW:N2} W · Deckung {point.Coverage?.ToString("P2")??"–"}");
                rooms.Children.Add(button);
            }
            var checks=Stack(10,T("Prüfungen",17,Ink,true),
                Note(guideProblem??"Auslegung berechnet. Prüfung und Freigabe stehen aus.",guideProblem==null?Muted:"#954315"));
            if(heatLoads is {} loads)
            {
                checks.Children.Add(Note($"Summe aller Raumziele · {loads.RoomTargetsW/1000:N2} kW"));
                if(loads.RoomsWithOpenAllowances>0)checks.Children.Add(Note($"{loads.RoomsWithOpenAllowances} Räume mit offenen Zuschlägen.","#954315"));
            }
            if(study.DistributionStudy is {} network)checks.Children.Add(Note(BuildingCalculation.DistributionLabel(network)));
            checks.Children.Add(StudioAction("Heizlast im Grundriss",()=>Navigate(LoadsView)));
            checks.Children.Add(StudioAction("Rohrnetz und Hydraulik",()=>Navigate(GraphView)));
            if(project.Layout?.Levels.Length>1 && routed)
                checks.Children.Add(StudioAction("Gemeinsame Anlage prüfen",()=>_=Try(CheckParallelPlant)));
            checks.Children.Add(StudioAction("Abgleich und Varianten",()=>Navigate(OptimizeView)));
            checks.Children.Add(StudioAction("Vorlauf vergleichen",()=>_=Try(CompareTemperatures)));
            return new ScrollViewer{Content=Stack(12,header,GridOf("*,12,290",Box(rooms),new Border(),Box(checks)))};
        }

        Control GuideDocuments()
        {
            var exportStudy=StudioAction(routed?"Auslegung exportieren":"Heizlast exportieren",()=>_=Try(ExportStudy),true);
            exportStudy.IsEnabled=CanExport && scheduled==null;
            var loads=StudioAction("Nur Heizlastbericht",()=>_=Try(()=>ExportStudy(true)));
            loads.IsEnabled=heatLoads!=null && exportStudy.IsEnabled;loads.IsVisible=routed;
            var info=Stack(10,T("Unterlagen vorbereiten",17,Ink,true),
                Note(!CanExport?"Für den Export zuerst die offenen Eingaben ergänzen.":
                    routed?$"{ActiveLevel.Name} · Bericht und vorhandene Pläne mit IFC und DXF. Bei berechnetem Netz zusätzlich Schema, Graph und Pfade.":
                    "Heizlast aller Geschosse mit raumweiser Aufschlüsselung."),
                Note("Jede Ausgabe enthält den Verfahren-B-Entwurf und das Eingabeverzeichnis. Personenbezogene Angaben vor Weitergabe prüfen."),
                WrapPanelFor(exportStudy,loads));
            if(routed && result is {} design && PlanningGuide.Delivery(design).Problem is {} problem)
                info.Children.Add(Note(problem,"#954315"));
            if(routed && result?.CalculationState!="Calculated")
                info.Children.Add(Note("Auslegung unvollständig · Die Unterlagen enthalten offene Prüfpunkte.","#954315"));
            return new ScrollViewer{Content=Stack(12,Box(info),EvidencePanel(),
                Box(Stack(7,T("Projektdatei",16,Ink,true),Note(location??"Noch nicht gespeichert"),
                    Note("Die Projektdatei bleibt für die weitere Bearbeitung in Desktop oder Revit verfügbar."))))};
        }
    }
}
