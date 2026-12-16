using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;
using Point = LoopForge.Core.Point;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow : Window
    {
        FloorBuilding model, project, savedModel;
        string levelId=BuildingLayout.GroundId;
        readonly EditHistory<FloorBuilding> history=new();
        BuildingFloorResult? result, geometry;
        BuildingHeatLoadResult? heatLoads;
        string? roomId;
        PlanBackdrop? reference;
        Point? first;
        string? draw;
        bool busy, dirty, leads;
        int view;
        const int InputView=0, PlanView=1, LoadsView=2, OverviewView=3, RoomView=4, GraphView=5;
        bool routed;
        readonly Dictionary<string,PlanViewport> viewports=new(StringComparer.Ordinal);
        PlanViewport viewport
        {
            get
            {
                if(!viewports.TryGetValue(levelId,out var stored))viewports.Add(levelId,stored=new());
                return stored;
            }
        }

        string? location;
        string note="Standort und Aufbauten prüfen. Danach den Grundriss erfassen.";
        TextBlock footer=T("",13,Muted);
        FloorRoom? Room=>model.Rooms.FirstOrDefault(r=>r.Id==roomId);
        BuildingFloorResult Plan=>result??(geometry??=BuildingFloor.Preview(model));

        public FloorStudyWindow(FloorBuilding input,string? existingPath=null,string? existingHash=null,bool configureLayout=false)
        {
            input.Layout?.Validate();
            model=project=savedModel=input;
            RefreshUnderlay(input.Underlay);roomId=model.Rooms.LastOrDefault()?.Id;
            location=existingPath!=null && ProjectFormat.IsCurrent(existingPath)?existingPath:null;
            savedHash=location==null?null:existingHash;
            Title="LoopFORGE · Fußbodenplanung";
            Width=1320;Height=844;MinWidth=1060;MinHeight=680;Background=B(Paper);
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Rebuild();
            if(configureLayout)Opened+=async (_,_)=>await Try(EditLayout);
            Closing+=async (_,e)=>{
                if(!dirty && !busy)return;
                e.Cancel=true;
                if(busy)return;
                await Try(async()=>{
                    if(await ConfirmClose())
                    {
                        dirty=false;
                        Avalonia.Threading.Dispatcher.UIThread.Post(Close);
                    }
                });
            };
            KeyDown+=(_,e)=>{
                if(e.Key==Key.Escape && draw!=null){CancelDrawing();Rebuild();e.Handled=true;}
                if(e.Key==Key.Enter && IsPolygonTool){_=Try(FinishSketch);e.Handled=true;}
                if(e.Handled || e.KeyModifiers.HasFlag(KeyModifiers.Alt) ||
                    (e.KeyModifiers & (KeyModifiers.Meta|KeyModifiers.Control))==0)return;
                if(e.Key is Key.Z or Key.Y){Restore(e.Key==Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift));e.Handled=true;}
                if(e.Key==Key.S){_=Try(SaveStudy);e.Handled=true;}
            };
            Closed+=(_,_)=>reference?.Dispose();
        }

        internal async Task Verify(string folder)
        {
            async Task Capture(string name)
            {
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
                var control=(Control)Content!;
                control.UpdateLayout();
                using var image=new RenderTargetBitmap(new PixelSize((int)control.Bounds.Width,(int)control.Bounds.Height));
                image.Render(control);
                using var file=File.Open(Path.Combine(folder,name+".png"),FileMode.CreateNew);
                image.Save(file);
            }
            await Calculate(false);
            if(result?.Rooms.Length!=7 || result.Hydraulics!=null)throw new InvalidDataException("Building load step failed.");
            await Calculate(true);
            if(result?.Hydraulics==null || result.Rooms.Single(r=>r.Input.Id=="BAD").Input.Name!="Bad" ||
                !result.Rooms.SelectMany(r=>r.Runs).All(r=>r.CorridorRouted))
                throw new InvalidDataException("Building circuit step failed.");
            view=PlanView;Rebuild();await Capture("bungalow");
            view=RoomView;leads=true;Rebuild();await Capture("bungalow-bath");
            view=GraphView;Rebuild();await Capture("bungalow-graph");
            view=InputView;Rebuild();await Capture("bungalow-inputs");
            BuildingExport.Write(result,Path.GetFullPath(Path.Combine(folder,"bungalow-report")));
            var bath=Room!;
            ReplaceRoom(bath with { SetpointC=bath.SetpointC-1 });
            Restore(false);
            if(Room?.SetpointC!=bath.SetpointC || dirty)throw new InvalidDataException("Building undo failed.");
            Restore(true);
            if(Room?.SetpointC!=bath.SetpointC-1 || !dirty)throw new InvalidDataException("Building redo failed.");
            if(result!=null)throw new InvalidDataException("Building results were not invalidated.");
            await Calculate(true);
            // Run native PDF rendering from the unpacked application, including page selection.
            using var pdf=new MemoryStream();
            void Write(string content)=>pdf.Write(System.Text.Encoding.ASCII.GetBytes(content));
            string stream="0 0 0 RG 5 5 m 95 45 l S\n";
            string[] objects=[
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 5 0 R >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 50] /Contents 5 0 R >>",
                $"<< /Length {stream.Length} >>\nstream\n{stream}endstream"];
            Write("%PDF-1.4\n");
            var offsets=new List<long>();
            for(int i=0;i<objects.Length;i++)
            {
                offsets.Add(pdf.Position);
                Write($"{i+1} 0 obj\n{objects[i]}\nendobj\n");
            }
            long xref=pdf.Position;
            Write($"xref\n0 {objects.Length+1}\n0000000000 65535 f \n");
            foreach(long offset in offsets)Write($"{offset:D10} 00000 n \n");
            Write($"trailer\n<< /Size {objects.Length+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            if(PdfPlan.Count(pdf.ToArray())!=2)throw new InvalidDataException("PDF page count failed.");
            using var page=PdfPlan.Render(pdf.ToArray(),1);
            if(page.PixelSize!=new PixelSize(300,150))throw new InvalidDataException("PDF page selection failed.");
            using var png=new MemoryStream();
            page.Save(png);
            var buildingLayout=BuildingLayout.Default();
            Change(model with { Layout=buildingLayout with {
                Levels=[..buildingLayout.Levels,new("UG","Keller",StoreyKind.Basement,-2.5,2.5)] } });
            SwitchLevel("UG");
            if(model.Rooms.Length!=0)throw new InvalidDataException("Level projection mixed the room plans.");
            Change(model with { Underlay=new("synthetic.pdf",2,new string('0',64),new(0,0),300,150,.02,true){Image=png.ToArray()} });
            SwitchLevel(BuildingLayout.GroundId);
            if(model.Underlay!=null || model.Rooms.Length!=7)throw new InvalidDataException("Ground level changed during basement edit.");
            SwitchLevel("UG");
            if(reference?.Image?.PixelSize!=page.PixelSize || project.Layout?.Levels.Single(l=>l.Id=="UG").Draft?.Underlay?.Page!=2)
                throw new InvalidDataException("PDF underlay did not persist on the basement level.");
            view=PlanView;Rebuild();await Capture("building-basement-underlay");
            StartDraw("room");
            foreach(var p in new Point[]{new(0,0),new(4,0),new(4,2),new(2,2),new(2,3),new(0,3)})
                await PlanClick(p);
            CloseContour();
            var retained=viewport.Frame;
            StartDraw("room");
            foreach(var p in new Point[]{new(4,0),new(6,0),new(6,2),new(4,2)})
                await PlanClick(p);
            CloseContour();
            var shared=model.Plan!.Walls.Single(w=>w.AdjacentId!=null);
            if(model.Rooms.Length!=2 || shared.Start.X!=4 || shared.End.X!=4 ||
                !model.Rooms.All(r=>r.HeightM==2.5 && r.InheritStoreyHeight) || viewport.Frame!=retained)
                throw new InvalidDataException("Room sketch lost its common wall, height or view frame.");
            await Capture("building-contours");
            var wallPlan=model.Plan;
            Change(model with {Plan=wallPlan with { Openings=[new("passage",shared.Id,OpeningKind.Passage,.3,1.3,2.1,1)] } });
            geometryMode=1;Rebuild();await Capture("building-3d");
            geometryMode=2;Rebuild();await Capture("building-elevation");
            StartDraw("panel");
            foreach(var p in new Point[]{new(4.2,.2),new(5.8,.2),new(5.8,1.8),new(4.2,1.8)})
                await PlanClick(p);
            await FinishSketch();
            if(model.Plan?.Zones.Single().Contour?.Length!=4)
                throw new InvalidDataException("Polygon heating zone was not retained.");
            var basementPlan=model.Plan!;
            Change(model with {InterstoreyU=.6,Plan=basementPlan with {Walls=basementPlan.Walls.Select(w=>
                w.AdjacentId==null?w with {Terrain=new(-2.6,-2.6)}:w).ToArray()}});
            await Calculate(false);
            if(heatLoads?.Storeys.Length!=2 || result?.Rooms.Length!=2)
                throw new InvalidDataException("Building heat load did not calculate two levels.");
            SwitchLevel(BuildingLayout.GroundId);
            if(result?.Rooms.Length!=7 || heatLoads.Storeys.Length!=2)
                throw new InvalidDataException("Changing floor discarded the calculated heat load.");
            view=LoadsView;Rebuild();await Capture("building-storey-loads");
            dirty=false;
        }

        void SetNote(string s,bool error=false)
        {
            note=s;footer.Text=s;footer.Foreground=B(error?"#9C3E21":Muted);
            ToolTip.SetTip(footer,s);
        }
        async Task Try(Func<Task> action)
        {
            if(busy)return;
            busy=true;
            try { await action(); }
            catch(Exception e){SetNote(Describe(e),true);}
            finally {busy=false;}
        }
        void Change(FloorBuilding next)
        {
            next.Layout?.Validate();
            var validated=BuildingFloor.Preview(next);
            var updated=next.Layout?.Merge(project,next,levelId)??next;
            RefreshUnderlay(next.Underlay);
            history.Record(project);
            ApplyRevision(updated,next,validated);
            note="Eingaben geändert. Heizlast und Kreise neu berechnen.";
            Rebuild();
        }
        void ApplyRevision(FloorBuilding snapshot,FloorBuilding active,BuildingFloorResult validated)
        {
            project=snapshot;model=active;geometry=validated;result=null;heatLoads=null;routed=false;
            dirty=!ReferenceEquals(project,savedModel);
        }

        void SwitchLevel(string id)
        {
            if(levelId==id || project.Layout is not {} layout)return;
            var cached=heatLoads;
            LoadProjection(project,id);
            heatLoads=cached;
            result=cached?.Storeys.Single(l=>l.Id==levelId).Study;
            Rebuild();
        }

        void LoadProjection(FloorBuilding snapshot,string id)
        {
            if(snapshot.Layout?.Levels.Any(l=>l.Id==id)!=true)id=BuildingLayout.GroundId;
            var active=snapshot.Layout?.Project(snapshot,id)??snapshot;
            var validated=BuildingFloor.Preview(active);
            RefreshUnderlay(active.Underlay);
            ApplyRevision(snapshot,active,validated);
            levelId=id;
            roomId=model.Rooms.FirstOrDefault()?.Id;
            CancelDrawing();activeWall=null;
        }

        void RefreshUnderlay(PlanUnderlay? source)
        {
            if(ReferenceEquals(reference?.Source,source))return;
            var next=source==null?null:new PlanBackdrop(source);
            reference?.Dispose();
            reference=next;
        }

        void Restore(bool forward)
        {
            if(busy || history.Move(project,forward) is not {} snapshot)return;
            string? selected=roomId;
            LoadProjection(snapshot,levelId);
            if(model.Rooms.Any(r=>r.Id==selected))roomId=selected;
            note=forward?"Änderung wiederhergestellt.":"Änderung rückgängig gemacht.";
            Rebuild();
        }

        void Select(string id)
        {
            roomId=id;CancelDrawing();Rebuild();
        }

        void Rebuild()
        {
            footer=T(note,13,Muted);
            ToolTip.SetTip(footer,note);
            var heading=Stack(4,T(model.Name+(dirty?"  •":""),22,Ink,true),T("Fußbodenplanung    ·    Vorplanung mit editierbaren Annahmen",12,Muted));
            var undo=ButtonFor("Rückgängig",()=>Restore(false));
            var redo=ButtonFor("Wiederholen",()=>Restore(true));
            undo.IsEnabled=history.CanUndo;redo.IsEnabled=history.CanRedo;
            var buttons=Row(undo,redo,
                ButtonFor("Öffnen",async()=>await Try(Open)),
                ButtonFor("Speichern",async()=>await Try(SaveStudy)),
                ButtonFor("Exportieren",async()=>await Try(ExportStudy)));
            ((Button)buttons.Children[^1]).IsEnabled=result!=null;
            buttons.Spacing=6;
            var header=GridOf("*,Auto",heading,buttons);
            header.Margin=new(20,14);
            var tabs=Row();
            foreach(var (label,i) in new[]{"Eingaben","Grundriss","Heizlast","Übersicht","Raumdetails","Hydraulik"}.Select((x,i)=>(x,i)))
            {
                var tab=ButtonFor(label,()=>{view=i;CancelDrawing();Rebuild();});
                if (i==view)tab.Background=B("#DFF1F3");
                tabs.Children.Add(tab);
            }
            var level=model.Layout?.Levels.FirstOrDefault(l=>l.Id==levelId);
            var sub=GridOf("*,Auto",tabs,T($"{(level==null?"":level.Name+"   ·   ")}{model.OutsideC:N0} °C außen   ·   {model.FlowC:N0}/{model.ReturnC:N0} °C Heizwasser",13,Muted));
            sub.Margin=new(20,4,20,12);
            var body=view switch
            {
                InputView=>Settings(),
                PlanView=>DrawingWorkspace(),
                LoadsView=>LoadWorkspace(),
                OverviewView=>GridOf("*,350",GeometryPane(),new ScrollViewer { Content=RoomOverview() }),
                RoomView=>Overview(),
                _=>Graph()
            };
            body.Margin=new(20,0,20,12);
            var surface=Vertical("Auto,Auto,*,Auto",header,sub,body,Box(footer,pad:10));
            surface.Background=B(Paper);
            Content=surface;
        }

        async Task Calculate(bool circuits)
        {
            if(model.Site==null){view=InputView;Rebuild();SetNote("Standort und Quelle der Auslegungstemperatur zuerst angeben.",true);return;}
            if(model.Rooms.Length==0 && (project.Layout?.Levels.Length??1)==1)
            {view=PlanView;Rebuild();SetNote("Zuerst mindestens einen Raum einzeichnen.",true);return;}
            SetNote(circuits?"Heizlast, Verlegung und Hydraulik werden berechnet …":"Heizlast wird berechnet …");
            var input=model;
            var snapshot=project;
            if(circuits)
            {
                if(BuildingFloor.NeedsEnvelope(snapshot))
                {
                    SetNote("Heizlast ist für unterstützte Gebäude verfügbar. Kreisauslegung mit getrennten Geschossverteilern und komplexen Grenzen folgt separat.",true);
                    return;
                }
                var calculated=await Task.Run(()=>BuildingFloor.Calculate(input,true));
                if(!ReferenceEquals(input,model))return;
                result=calculated;
            }
            else
            {
                var calculated=await Task.Run(()=>BuildingHeatLoad.Calculate(snapshot));
                if(!ReferenceEquals(snapshot,project))return;
                heatLoads=calculated;
                result=calculated.Storeys.Single(l=>l.Id==levelId).Study;
            }
            routed=circuits;
            if(circuits && result.Network==null && result.Rooms.Any(r=>r.Runs.Length>0))
                note="Die Anzahl der Kreise liegt über der Grenze für den Hydraulikgraphen.";
            else note=circuits?model.Plan?.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor)==true
                ?"Kreise mit Trassenprüfung berechnet. Nicht anschließbare Flächen sind in den Raumdetails markiert."
                :"Flächenkreise mit schematischen Anbindungen berechnet. Zuleitungszonen ergänzen."
                :BuildingFloor.NeedsEnvelope(project)
                    ?"Heizlast berechnet. Geschoss im Grundriss auswählen oder Heizlastbericht exportieren."
                    :"Raumheizlast berechnet. „Kreise auslegen“ ergänzt Verlegung, Deckung und Druckverluste.";
            Rebuild();
        }

        FloorStudyPlan MakePlan()
        {
            var plan=new FloorStudyPlan(Plan,roomId,reference,leads,viewport)
            {
                Marker=first,ContourDraft=[..contourPoints],SnapEnabled=snap,
                Tool=draw,OpeningHost=openingWall,SelectedWall=activeWall
            };
            plan.SelectRoom=id=>{activeWall=null;Select(id);};
            plan.SelectWall=id=>{
                activeWall=id;var wall=PlanData.Walls.Single(w=>w.Id==id);Select(wall.RoomId);
            };
            if(draw!=null)plan.DrawPoint=(p,wall)=>_=Try(()=>DrawAt(p,wall));
            return plan;
        }

        Control Overview() =>
            GridOf("*,365",GeometryPane(),Box(new ScrollViewer{Content=Details()},pad:0));

        async Task CompareCircuits()
        {
            var input=model;
            if(input.Site==null)return;
            SetNote("Verlegevarianten werden berechnet …");
            var variants=await Task.Run(()=>BuildingCircuitVariants.Compare(input));
            if(!ReferenceEquals(input,model))return;
            string Label(CircuitObjective objective)=>objective switch
            {
                CircuitObjective.LowPressure=>"Geringer Rohrdruckverlust",
                CircuitObjective.MaximumOutput=>"Hohe Wärmeabgabe",
                _=>"Kurze Rohrwege"
            };
            var labels=variants.Select(v=>$"{Label(v.Objective)} · {v.TotalPipeM:N0} m · " +
                $"{v.PeakPipeDropPa/1000:N1} kPa · {v.UnmetW:N0} W offen · {v.UnroutedM2:N1} m² unverlegt").ToArray();
            var choice=new ComboBox {ItemsSource=labels,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            await Form("Verlegevarianten",Stack(9,Note("Die Varianten verwenden dieselben Verlege-, Rand-, Zuleitungs- und Aussparungszonen. Die Werte stammen aus dem gleichen Rechenmodell."),
                choice,Stack(5,labels.Select(label=>Note(label)).ToArray())),()=>{
                var picked=variants[choice.SelectedIndex];
                Change(input with {CircuitObjective=picked.Objective});
                result=picked.Study;routed=true;
                note=Label(picked.Objective)+" · Variante übernommen";
                Rebuild();
                return Task.FromResult(true);
            });
        }

        Control LoadWorkspace()
        {
            var calculate=ButtonFor("Heizlast berechnen",async()=>await Try(()=>Calculate(false)),true);
            var circuits=ButtonFor("Kreise auslegen",async()=>await Try(()=>Calculate(true)),result!=null);
            circuits.IsEnabled=result!=null && !BuildingFloor.NeedsEnvelope(project);
            var variants=ButtonFor("Varianten vergleichen",async()=>await Try(CompareCircuits));
            variants.IsEnabled=circuits.IsEnabled;
            var top=Box(Stack(8,T("Raumheizlast · Abschätzung",18,Ink,true),
                Note(model.Site is {} site?$"{site.Municipality} · {model.OutsideC:N1} °C · {site.Reference}":
                    "Auslegungs-Außentemperatur zuerst unter Eingaben erfassen."),
                WrapPanelFor(calculate,circuits,variants),
                BuildingFloor.NeedsEnvelope(project)?Note("Die Heizlast prüft die Geschoss- und Hüllflächen. Der Kreisentwurf unterstützt die einfache Gebäudegeometrie."):new Panel()));
            return GridOf("*,370",GeometryPane(),Vertical("Auto,*",top,new ScrollViewer { Content=RoomOverview() }));
        }

        static StackPanel Pad(StackPanel c){c.Margin=new(15);return c;}

        Control RoomOverview()
        {
            var body=Pad(Stack(11,T("Gebäude",17,Ink,true)));
            var computed=result;
            if(computed!=null)
            {
                double load=computed.Rooms.Sum(r=>r.DesignLoadW);
                if(heatLoads is {Storeys.Length:>1} all)
                    body.Children.Add(Note($"Gebäude {all.RoomTargetsW/1000:N2} kW · Summe der Raumziele · {all.Storeys.Length} Geschosse"));
                int count=computed.Rooms.Sum(r=>r.Runs.Length);
                bool circuitScope=BuildingFloor.NeedsEnvelope(project);
                var stats=GridOf("*,*",Stack(3,T($"{load/1000:N2} kW",24,Ink,true),T("Heizlast des Geschosses",12,Muted)),
                    Stack(3,T(count==0?"–":$"{count} Kreise",22,Blue,true),
                        T(count==0?(circuitScope?"Kreisplanung separat":"Kreise auslegen"):$"{computed.Rooms.Sum(r=>r.Runs.Sum(c=>c.LengthM)):N0} m Rohr",12,Muted)));
                body.Children.Add(Box(stats,"#EEF6F8",12,false));
                if(routed)
                {
                    int missing=computed.Rooms.Count(r=>r.CombinedReserveW<-.5);
                    body.Children.Add(T(missing==0?"Wärmebedarf im Modell rechnerisch gedeckt":$"{missing} Räume mit Unterdeckung",
                        14,missing==0?Blue:"#A53E20",true));
                    int unrouted=computed.Rooms.Count(r=>r.UnroutedM2>0);
                    if(unrouted>0)body.Children.Add(Note($"{unrouted} Räume mit unverlegten Teilflächen. Raumdetails öffnen und Zonen oder Kreisgrenzen prüfen.","#A53E20"));
                    if(computed.Rooms.SelectMany(r=>r.Runs).Any(r=>!r.CorridorRouted))
                        body.Children.Add(Note("Anbindungen sind schematisch. Zuleitungszonen im Grundriss ergänzen.","#A53E20"));
                }
            }
            body.Children.Add(T($"{model.Rooms.Length} Räume    ·    {Plan.Rooms.Sum(r=>r.AreaM2):N1} m²",13,Muted));
            foreach(var item in Plan.Rooms)
            {
                var r=item.Input;
                var entry=ButtonFor("",()=>{if(view is LoadsView or OverviewView)view=RoomView;Select(r.Id);});
                entry.Content=GridOf("*,100",Stack(4,T(r.Name,13,Ink,true),T($"{item.AreaM2:N1} m²   ·   {r.SetpointC:N0} °C",12,Muted)),
                    Stack(4,T(computed==null?"–":$"{item.DesignLoadW:N0} W",13,Ink,true),
                        T(!routed?"":$"{item.CombinedReserveW:+0;-0;0} W Reserve",11,item.CombinedReserveW<-.5?"#A53E20":Blue,true)));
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
                    ButtonFor("Heizflächen",async()=>await Try(EditRoomHeating)))));
            if(room.ModelElement!=null)body.Children.Add(Note("Revit-Raum · Hülle, Fenster und thermische Randbedingungen prüfen."));
            if(result==null)body.Children.Add(Note("Heizlast und Kreise über die Schaltflächen oben berechnen."));
            else
            {
                var loss=value.Loss;
                Control Data(string label,double v)=>GridOf("*,84",T(label,12,Muted),T($"{v:N0} W",13,Ink,true));
                body.Children.Add(Box(Stack(6,T("Heizlast und Deckung",15,Ink,true),Data("Außenwand",loss.WallW),
                    Data("Fenster und Türen",loss.OpeningsW),Data("Dach / Außenabschluss",loss.RoofW),
                    Data("Boden gegen Erdreich",loss.GroundW),
                    loss.ExposedFloorW!=0?Data("Boden gegen Außenluft",loss.ExposedFloorW):new Panel(),
                    loss.SoilWallW!=0?Data("Erdberührte Wände",loss.SoilWallW):new Panel(),
                    Data("Nachbarräume",loss.AdjacentW),Data("Lüftung",loss.AirW),Data("Heizlastabschätzung",loss.LoadW),
                    value.Runs.Length>0?T($"Heizfläche {value.AvailableW:N0} W   ·   {value.ReserveW:+0;-0;0} W Reserve",
                        13,value.ReserveW<-.5?"#A63D20":Blue,true):Note("Keine Heizkreise für diesen Raum angezeigt.")),"#EDF5F8",11,false));
                if(room.ExternalLoad is {} external)body.Children.Add(Note($"Für die Kreisauslegung sind {external.Watts:N0} W angesetzt · {external.Reference}"));
                if(routed && value.HeatingResult is {} heating)
                    body.Children.Add(Box(Stack(6,T("Gemeinsame Deckung",15,Ink,true),
                        Note($"Boden angerechnet {heating.FloorCreditedW:N0} W · Heizkörperbedarf {heating.RadiatorTargetW:N0} W"),
                        Note($"Heizkörperleistung {heating.RadiatorAvailableW?.ToString("N0")??"–"} W · Fehlleistung {heating.UnmetW:N0} W"),
                        Note($"Volumenstrom {heating.RadiatorFlowM3S*3600000:N1} l/h · Druckverlust {heating.RadiatorDropPa/1000:N2} kPa"),
                        Note(heating.Issue)),pad:10));
                if(value.UnroutedM2>0)body.Children.Add(Note($"{value.UnroutedM2:N1} m² ohne zulässigen Kreis. "+
                    (value.RoutingIssue!=null?"Breite und Lage der Zuleitungszone, Türen und Kreisgrenzen prüfen.":"Fläche oder Auslegungsgrenzen prüfen."),"#A63D20"));
                foreach(var loop in value.Runs)
                {
                    double flow=loop.DesignFlowM3S*3600000;
                    body.Children.Add(Box(Stack(6,T($"{loop.Id}    ·    {loop.LengthM:N1} m",15,Ink,true),
                        Note($"{loop.Coil.SpacingM*1000:N0} mm Abstand · {flow:N1} l/h · {loop.PipeDropPa/1000:N2} kPa Rohrverlust\n" +
                        $"Heizfläche {loop.Coil.LengthM:N1} m · Anbindung {loop.LengthM-loop.Coil.LengthM:N1} m\n" +
                        $"{loop.UsefulW:N0} W nach oben · {loop.DownW:N0} W nach unten · Bodenmittel {loop.SurfaceC:N1} °C")),pad:11));
                }
            }
            return body;
        }

        Control Graph()
        {
            if(result?.Hydraulics is not {} solved)
                return Box(Stack(9,TitleFor("Hydraulischer Graph"),Note("Kreise erzeugen, damit Verteiler, Vorlauf, Heizschleifen und Rücklauf als Netz erscheinen.")));
            var pump=solved.Links.Single(l=>l.Id=="pump");
            var list=Stack(10);
            list.Children.Add(Box(Stack(5,TitleFor("Hydraulischer Graph"),
                Note($"Verteiler · {pump.FlowM3S*3600000:N1} l/h · {-pump.DropPa/1000:N2} kPa bei idealisierten Ventilen. " +
                "Die Werte beschreiben den Rechenpunkt des Modells. Reale Kennlinien und Armaturen sind separat einzusetzen."))));
            var rows=Stack(0);
            foreach(var r in result.Rooms)
            foreach(var loop in r.Runs)
            {
                var id=loop.Id;
                var v=solved.Links.Single(l=>l.Id==id+"-valve");
                var coil=solved.Links.Single(l=>l.Id==id+"-coil");
                var lin=solved.Links.Single(l=>l.Id==id+"-in");
                var lout=solved.Links.Single(l=>l.Id==id+"-out");
                var card=GridOf("112,42,1*,1*,1.4*,1*,80",
                    T("Vorlauf  │",13,"#B44C23",true),
                    T("→",18,Muted),Stack(3,T("Ventil  →",13,Ink,true),T($"{v.DropPa/1000:N2} kPa",11,Muted)),
                    Stack(3,T("Anbindung  →",13,Ink,true),T($"{lin.DropPa/1000:N2} kPa",11,Muted)),
                    Stack(3,T(id+"   "+r.Input.Name,13,Blue,true),T($"{coil.DropPa/1000:N2} kPa   ·   {coil.FlowM3S*3600000:N1} l/h",11,Muted)),
                    Stack(3,T("Anbindung  →",13,Ink,true),T($"{lout.DropPa/1000:N2} kPa",11,Muted)),
                    T("│  Rücklauf",13,"#236A9A",true));
                card.Margin=new(15,9);
                var click=ButtonFor("",()=>{view=RoomView;Select(r.Input.Id);});
                click.Content=card;click.HorizontalAlignment=HorizontalAlignment.Stretch;click.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                click.BorderThickness=new(0,0,0,1);rows.Children.Add(click);
            }
            list.Children.Add(Box(rows,pad:0));
            return new ScrollViewer{Content=list};
        }
    }
}
