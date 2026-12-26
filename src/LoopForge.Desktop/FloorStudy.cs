using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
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
    internal sealed partial class FloorStudyWindow : UserControl
    {
        readonly Workspace owner;
        FloorBuilding model, project;
        FloorBuilding? savedModel;
        public void MarkUnsaved()
        {
            savedModel=null;
            dirty=true;
            Rebuild();
            owner.SaveRecovery(project,null,location,savedHash);
        }
        readonly Dictionary<string,BuildingFloorResult> storeyDesigns=new(StringComparer.Ordinal);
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
        const int InputView=0, PlanView=1, LoadsView=2, OverviewView=3, RoomView=4, GraphView=5, SurfacesView=6, OptimizeView=7, ReviewView=8;
        bool routed;
        bool stale;
        bool showIssues;
        string? calculationError;
        EnvelopeIssue[] issues=[];
        bool CanExport => result!=null && calculationError==null && ReferenceEquals(heatLoads?.Input,project);
        string CalculationLabel => calculationError!=null?"Berechnung fehlgeschlagen":
            !CanExport ? stale?"Neu berechnen":"Eingaben offen":
            BuildingCalculation.StatusLabel(result!);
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

        FloorRoom? Room=>model.Rooms.FirstOrDefault(r=>r.Id==roomId);
        BuildingFloorResult Plan=>result??(geometry??=BuildingFloor.Preview(model));

        public FloorStudyWindow(Workspace owner,FloorBuilding input,string? existingPath=null,string? existingHash=null)
        {
            this.owner=owner;geometryMode=owner.studioGeometryMode;
            input.Layout?.Validate();
            if(input.EnvelopeSource?.Frame!=null)
            {
                var timer=new Avalonia.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
                timer.Tick+=(_,_)=>{if(heatLoads!=null || result!=null)CheckModelRevision();};
                AttachedToVisualTree+=(_,_)=>timer.Start();
                DetachedFromVisualTree+=(_,_)=>timer.Stop();
            }
            model=project=savedModel=input;
            RefreshUnderlay(input.Underlay);roomId=model.Rooms.LastOrDefault()?.Id;
            location=existingPath!=null && ProjectFormat.IsCurrent(existingPath)?existingPath:null;
            savedHash=location==null?null:existingHash;
            view=owner.preferGuide?GuideView:OverviewView;
            HorizontalContentAlignment=HorizontalAlignment.Stretch;
            VerticalContentAlignment=VerticalAlignment.Stretch;
            Rebuild();
            KeyDown+=(_,e)=>{
                if(e.Key==Key.Escape && draw!=null){CancelDrawing();Rebuild();e.Handled=true;}
                if(e.Key==Key.Enter && IsPolygonTool){_=Try(FinishSketch);e.Handled=true;}
                if(e.Handled || e.KeyModifiers.HasFlag(KeyModifiers.Alt) ||
                    (e.KeyModifiers & (KeyModifiers.Meta|KeyModifiers.Control))==0)return;
                if(e.Key is Key.Z or Key.Y){Restore(e.Key==Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift));e.Handled=true;}
                if(e.Key==Key.S){_=Try(SaveStudy);e.Handled=true;}
            };

        }

        public bool Busy=>busy;
        public bool Dirty=>dirty;
        public Task<bool> LeaveStudy()=>busy?Task.FromResult(false):dirty?ConfirmClose():Task.FromResult(true);
        public void Release(){released=true;StopGuide();reference?.Dispose();}
        public void SaveFromShell()=>_=Try(SaveStudy);
        public void UndoFromShell(bool forward)=>Restore(forward);
        public void BeginImport()
        {
            Navigate(PlanView);
            _=Try(OpenUnderlay);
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
            view=PlanView;showIssues=true;Rebuild();await Capture("building-diagnostics");
            showIssues=false;Rebuild();await Capture("bungalow");
            view=RoomView;leads=true;Rebuild();await Capture("bungalow-bath");
            view=GraphView;Rebuild();await Capture("bungalow-graph");
            var drawing=new BuildingDiagram(new BuildingGraph(result));
            foreach(var item in drawing.Items)
            {
                var canvas=networkCanvas!;
                var hit=canvas.Hit(new Avalonia.Point(item.X*canvas.Bounds.Width/BuildingDiagram.Width,item.Y));
                if(hit!=item.Id)throw new InvalidDataException("Missed graph component "+item.Id);
            }
            networkCanvas!.Pick!("BAD-01-coil");
            if(roomId!="BAD" || branchId!="BAD-01")throw new InvalidDataException("Graph branch selection failed.");
            foreach(var mode in Enum.GetValues<NetworkView>().Skip(1))
            {
                networkView=mode;
                if(mode==NetworkView.Critical)
                {
                    branchId=new BuildingGraph(result).Budget.Critical.BranchId;
                    componentId=branchId+"-valve";
                }
                Rebuild();await Capture("hydraulic-"+mode);
            }
            networkView=NetworkView.Schematic;
            initialState=true;Rebuild();await Capture("hydraulic-Before");
            initialState=false;
            roomId="BAD";
            view=InputView;Rebuild();await Capture("bungalow-inputs");
            BuildingExport.Write(result,Path.GetFullPath(Path.Combine(folder,"bungalow-report")));
            await VerifyTemperatureDialog(folder);
            view=ReviewView;Rebuild();await Capture("building-evidence");
            var editing=EditEvidence();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            var modal=owner.OwnedWindows.Single(w=>w.Title=="Eingabebelege");
            var body=(Control)modal.Content!;
            T Field<T>(string name) where T:Control=>body.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            Field<TextBox>("EvidenceSearch").Text="/flowC";
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            Field<ComboBox>("EvidenceStatus").SelectedIndex=1;
            Field<TextBox>("EvidenceSource").Text="Synthetic input";
            body.UpdateLayout();
            using(var image=new RenderTargetBitmap(new PixelSize((int)body.Bounds.Width,(int)body.Bounds.Height)))
            {
                image.Render(body);
                image.Save(Path.Combine(folder,"evidence-dialog.png"));
            }
            body.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string=="Übernehmen")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if(!editing.IsCompleted && modal.IsVisible)throw new InvalidDataException("Evidence dialog did not accept synthetic source.");
            await editing;
            if(!CanExport || !dirty || InputEvidence.Inspect(project).Single(f=>f.Path=="/flowC").Status!=EvidenceStatus.Sourced)
                throw new InvalidDataException("Evidence update changed the calculated state.");
            Restore(false);await Calculate(true);
            var bath=Room!;
            ReplaceRoom(bath with { SetpointC=bath.SetpointC-1 });
            Restore(false);
            if(Room?.SetpointC!=bath.SetpointC || dirty)throw new InvalidDataException("Building undo failed.");
            Restore(true);
            if(Room?.SetpointC!=bath.SetpointC-1 || !dirty)throw new InvalidDataException("Building redo failed.");
            if(result!=null || CanExport)throw new InvalidDataException("Building results were not invalidated.");
            var thermalLayout=Layout;
            Change(model with { Layout=thermalLayout with { Levels=thermalLayout.Levels.Select(l=>l.Id==levelId
                ?l with { CircuitBoundary=new(8,1,"Synthetic smoke boundary"){WaterReferencedWithInsulatedLeads=true} }:l).ToArray() } });
            var thermalRoom=Room!;
            ReplaceRoom(thermalRoom with { Exchange=thermalRoom.Exchange! with {FixedReturn=true},SurfaceCharacteristics=
                [new("Synthetic smoke characteristic","Reference panel",.15,.012,.016,thermalRoom.FinishM2KW,10,40,1,1,40)] });
            await Calculate(true);
            if(result?.Rooms.Single(r=>r.Input.Id==thermalRoom.Id).Runs.Any(r=>r.SurfaceCalculation!=null)!=true)
                throw new InvalidDataException("The selected room characteristic did not reach the storey calculation.");
            view=SurfacesView;Rebuild();await Capture("building-system-characteristic");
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
                Levels=[..buildingLayout.Levels,new("UG","Keller",StoreyKind.Basement,-2.5,2.5){CircuitBoundary=new(8,1,"Synthetic"){WaterReferencedWithInsulatedLeads=true}}] } });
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
            Change(model with {InterstoreyU=.6,Rooms=model.Rooms.Select(r=>r with {
                Exchange=new("Synthetic black enclosure",0,1,r.SetpointC+273.15,true),
                SurfaceCharacteristics=[new("Synthetic","Fixture",.15,.012,.016,r.FinishM2KW,10,40,1,1,40)]}).ToArray(),Plan=basementPlan with {Walls=basementPlan.Walls.Select(w=>
                w.AdjacentId==null?w with {Terrain=new(-2.6,-2.6)}:w).ToArray()}});
            await Calculate(false);
            if(heatLoads?.Storeys.Length!=2 || result?.Rooms.Length!=2)
                throw new InvalidDataException("Building heat load did not calculate two levels.");
            SwitchLevel(BuildingLayout.GroundId);
            if(result?.Rooms.Length!=7 || heatLoads.Storeys.Length!=2)
                throw new InvalidDataException("Changing floor discarded the calculated heat load.");
            SwitchLevel("UG");
            await Calculate(true);
            if(storeyDesigns["UG"].Rooms.Sum(room=>room.Runs.Length)==0)
                throw new InvalidDataException("A routable basement did not receive heating circuits.");
            view=SurfacesView;Rebuild();await Capture("building-surfaces");
            SwitchLevel(BuildingLayout.GroundId);
            view=LoadsView;Rebuild();await Capture("building-storey-loads");
            await Calculate(false);
            if(!CanExport)throw new InvalidDataException("Load report is unavailable.");
            try
            {
                await Calculate(true);
                throw new InvalidDataException("Design without a suspended floor boundary succeeded.");
            }
            catch(InvalidDataException) when(calculationError!=null) { }
            if(CanExport || routed || result!=null)throw new InvalidDataException("Failed design left stale results.");
            var box=new PlanBox(0,0,4,3);
            var importedHeight=Math.BitIncrement(3d);
            var heightInput=NumberEntry(Stack(6),"Height",importedHeight);
            if(heightInput()!=importedHeight)throw new InvalidDataException("Unedited room height changed.");
            var captured=new FloorRoom("R","Revit-Test",[box],[box],[],20,2.5,.5,"Tile",.01,29,box.Center);
            var edges=RoomContour.Edges(RoomContour.Rectangle(box)).Select((edge,index)=>
                new ModelEdge("R",edge.Start,edge.End,new("wall"+index,"1","Wall","type","1","Synthetic"),true,.2)).ToArray();
            var imported=ModelEnvelopeAnalysis.Attach(BuildingFloor.Empty("Revit · synthetischer Test") with {
                Rooms=[captured],Site=new("Test","","Deutschland","Synthetic",true)
            },new("EG",edges,[new("R","Top",12,null)],[]));
            LoadProjection(imported,BuildingLayout.GroundId);
            view=InputView;Rebuild();await Capture("building-revit-review");
            Change(model with { ReviewedModelAssumptions=true });
            await Calculate(false);
            if(!CanExport)throw new InvalidDataException("Reviewed capture did not calculate.");
            var initial=result!.Rooms.Single().DesignLoadW;
            ReplaceRoom(model.Rooms.Single() with {Name="Bad"});
            if(CanExport || !model.ReviewedModelAssumptions)throw new InvalidDataException("Rename lost review or retained results.");
            await Calculate(false);
            if(result?.Rooms.Single().DesignLoadW!=initial)throw new InvalidDataException("Name affected load.");
            ReplaceRoom(model.Rooms.Single() with {SetpointC=24});
            await Calculate(false);
            if(result==null || result.Rooms.Single().DesignLoadW<=initial)throw new InvalidDataException("Setpoint change failed.");
            ReplaceRoom(model.Rooms.Single() with {HeightM=3});
            if(model.ReviewedModelAssumptions)throw new InvalidDataException("Geometry change retained review.");
            dirty=false;
        }

        void SetNote(string s,bool error=false)
        {
            note=s;owner.Tell(s,error);
        }
        async Task Try(Func<Task> action)
        {
            if(busy)return;
            busy=true;
            try { await action(); }
            catch(Exception e){SetNote(Describe(e),true);}
            finally {busy=false;}
        }
        static bool SameEnvelopeRooms(FloorRoom[] current,FloorRoom[] next)
        {
            if(current.Length!=next.Length)return false;
            for(int i=0;i<current.Length;i++)
            {
                var a=current[i];var b=next[i];
                if(a.Id!=b.Id || a.ModelElement!=b.ModelElement || a.ModelRevision!=b.ModelRevision ||
                    a.HeightM!=b.HeightM || a.InheritStoreyHeight!=b.InheritStoreyHeight ||
                    a.Above!=b.Above || a.Below!=b.Below || !a.Outline.SequenceEqual(b.Outline) ||
                    !(a.Contour??[]).SequenceEqual(b.Contour??[]) || !a.Exterior.SequenceEqual(b.Exterior))return false;
            }
            return true;
        }

        void Change(FloorBuilding next)
        {
            if(model.EnvelopeSource!=null && model.ReviewedModelAssumptions &&
                (next.Plan!=model.Plan || !SameEnvelopeRooms(model.Rooms,next.Rooms) || next.Layout!=model.Layout ||
                 next.EnvelopeSource!=model.EnvelopeSource || next.Partitions!=model.Partitions ||
                 next.Ground!=model.Ground || next.Roof!=model.Roof || next.Wall!=model.Wall))
                next=next with { ReviewedModelAssumptions=false };
            ModelSync.CheckGeometry(next);
            next.Layout?.Validate();
            var validated=BuildingFloor.Preview(next);
            var updated=next.Layout?.Merge(project,next,levelId)??next;
            RefreshUnderlay(next.Underlay);
            history.Record(project);
            storeyDesigns.Clear();
            ApplyRevision(updated,next,validated);
            note="Eingaben geändert. Heizlast und Kreise neu berechnen.";
            Rebuild();
        }
        void ApplyRevision(FloorBuilding snapshot,FloorBuilding active,BuildingFloorResult validated)
        {
            componentId=branchId=null;graphOffset=default;initialState=false;
            stale|=heatLoads!=null || result!=null;
            calculationError=null;
            issues=EnvelopeReview.Inspect(active);
            if(issues.Length==0)showIssues=false;
            project=snapshot;model=active;geometry=validated;result=null;heatLoads=null;routed=false;
            dirty=!ReferenceEquals(project,savedModel);
            owner.SaveRecovery(dirty?project:null,null,location,savedHash);
        }

        void SwitchLevel(string id)
        {
            if(levelId==id || project.Layout is not {} layout)return;
            var cached=heatLoads;
            LoadProjection(project,id);
            heatLoads=cached;
            routed=storeyDesigns.TryGetValue(id,out var design);
            result=design??cached?.Storeys.Single(l=>l.Id==levelId).Study;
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
            storeyDesigns.Clear();
            LoadProjection(snapshot,levelId);
            if(model.Rooms.Any(r=>r.Id==selected))roomId=selected;
            note=forward?"Änderung wiederhergestellt.":"Änderung rückgängig gemacht.";
            Rebuild();
        }

        void Select(string id)
        {
            roomId=id;CancelDrawing();Rebuild();
        }

        void Navigate(int target)
        {
            if(busy)return;
            view=target;CancelDrawing();Rebuild();
        }

        void Rebuild()
        {
            RefreshGuide();
            owner.Title=project.Name+" · LoopFORGE";
            owner.Tell(view==GuideView && (scheduled!=null || note==guideProblem)
                ?"Vorplanung · Eingaben und Nachweise vor der Weitergabe prüfen.":note);
            Content=BuildStudio();
        }

        async Task Calculate(bool circuits)
        {
            StopGuide();
            await RunCalculation(()=>CalculateCurrent(circuits));
        }

        void CheckModelRevision()
        {
            try {ModelNotices.Local.Check(project);}
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                heatLoads=null;result=null;storeyDesigns.Clear();stale=true;routed=false;
                note=guideProblem=calculationError=Describe(e);
                attention=PlanningStage.Building;
                Rebuild();
            }
        }

        async Task RunCalculation(Func<Task> calculate)
        {
            var revision=project;
            string selectedLevel=levelId;
            try
            {
                calculationError=null;
                ProjectFiles.CheckRevision(location,savedHash);
                await calculate();
                CheckModelRevision();
                if(ReferenceEquals(project,revision) && selectedLevel==levelId && CanExport)stale=false;
            }
            catch(Exception e)
            {
                if(!ReferenceEquals(project,revision) || selectedLevel!=levelId)return;
                storeyDesigns.Remove(levelId);
                result=null;
                routed=false;
                calculationError=Describe(e);
                issues=EnvelopeReview.Inspect(model);
                if(issues.Length>0 && heatLoads==null)
                {
                    showIssues=true;
                    roomId=issues[0].RoomId;
                    geometryMode=0;
                    view=PlanView;
                }
                note=calculationError;
                Rebuild();
                throw;
            }
        }

        async Task CalculateCurrent(bool circuits)
        {
            if(project.Site==null)
            {
                view=InputView;Rebuild();SetNote("Auslegungs-Außentemperatur unter Standort und Klima erfassen.",true);return;
            }
            if(project.EnvelopeSource!=null && !project.ReviewedModelAssumptions && project.Rooms.Any(r=>r.ExternalLoad==null))
            {
                view=InputView;Rebuild();
                SetNote("Vor der Berechnung die Revit-Hülle unter Standort & Klima prüfen und bestätigen.",true);return;
            }
            if(model.Rooms.Length==0 && (project.Layout?.Levels.Length??1)==1)
            {
                view=PlanView;Rebuild();SetNote("Zuerst mindestens einen Raum einzeichnen.",true);return;
            }
            string level=levelId;
            var snapshot=project;
            SetNote(circuits?"Heizkreise für "+ActiveLevel.Name+" werden ausgelegt …":"Gebäudeheizlast wird berechnet …");
            var loads=heatLoads??await Task.Run(()=>BuildingCalculation.Calculate(snapshot));
            if(!ReferenceEquals(snapshot,project) || level!=levelId)return;
            issues=EnvelopeReview.Inspect(model);
            heatLoads=loads;
            if(circuits)
            {
                var design=await Task.Run(()=>BuildingCalculation.Design(loads,level));
                if(!ReferenceEquals(snapshot,project)||level!=levelId)return;
                storeyDesigns[level]=design;
                result=design;routed=true;
                int count=design.Rooms.Sum(r=>r.Runs.Length);
                note=$"{count} Fußbodenkreise · {ActiveLevel.Name} · "+(design.DistributionStudy is {} study?
                    BuildingCalculation.DistributionLabel(study):"Hydraulik offen · "+design.DistributionIssue);
            }
            else
            {
                routed=storeyDesigns.TryGetValue(level,out var preserved);
                result=preserved??loads.Storeys.Single(l=>l.Id==level).Study;
                note="Heizlastabschätzung aktuell. Unter Heizflächen folgt die Auslegung für das gewählte Geschoss.";
            }
            if(result?.Rooms.Any(r=>r.EnvelopeWarning!=null)==true)
                note="Hülle unvollständig · Annahmen oder externe Lasten in den Raumdetails prüfen. "+note;
            Rebuild();
        }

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

        Task CompareCircuits()=>RunCalculation(CompareCurrent);

        async Task CompareCurrent()
        {
            var input=project;
            string level=levelId;
            if(input.Site==null){SetNote("Standort und Klima zuerst eingeben.",true);return;}
            SetNote("Verlegevarianten werden berechnet …");
            var loads=heatLoads??await Task.Run(()=>BuildingCalculation.Calculate(input));
            var variants=await Task.Run(()=>BuildingCircuitVariants.Compare(loads,level));
            if(!ReferenceEquals(input,project)||level!=levelId)return;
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
                Change(model with {CircuitObjective=picked.Objective});
                heatLoads=loads with {Input=project};
                issues=EnvelopeReview.Inspect(model);
                storeyDesigns[level]=picked.Study;
                result=picked.Study;routed=true;
                note=Label(picked.Objective)+" · Variante übernommen";
                Rebuild();
                return Task.FromResult(true);
            });
        }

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
                    (room.SurfaceCharacteristics==null || room.Exchange==null?"Systemkennlinie und Oberflächenwerte im Raum ergänzen.":
                    ActiveLevel.CircuitBoundary?.WaterReferencedWithInsulatedLeads!=true?"Einbaubedingungen ab Heizwasser prüfen und bestätigen.":
                    "Wärmebedarf, Kennlinie, Oberflächengrenze, Temperatur und Leitungsweg prüfen."),"#A63D20"));
                foreach(var loop in value.Runs)
                {
                    double flow=loop.DesignFlowM3S*3600000;
                    body.Children.Add(Box(Stack(6,T($"{loop.Id}    ·    {loop.LengthM:N1} m",15,Ink,true),
                        Note($"{loop.Coil.SpacingM*1000:N0} mm Abstand · {flow:N1} l/h · {loop.PipeDropPa/1000:N2} kPa Rohrverlust\n" +
                        $"Heizfläche {loop.Coil.LengthM:N1} m · Anbindung {loop.LengthM-loop.Coil.LengthM:N1} m\n" +
                        $"{loop.UsefulW:N0} W nach oben · {loop.DownW:N0} W nach unten · Bodenmittel (Schätzung) {loop.SurfaceC:N1} °C"),
                        loop.SurfaceCalculation is {} thermal
                            ?Note($"{(thermal.Case.Mode==SurfaceCircuitMode.TargetUsefulPower?"Raumbedarf":"Fester Rücklauf")} · {thermal.Case.Input.Characteristic.Assembly}\n{thermal.Case.Input.Characteristic.Source}\n"+
                                $"Log. Übertemperatur {thermal.Point.Water.ExcessK:N2} K · Rücklauf {thermal.Point.Water.ReturnK-273.15:N1} °C")
                            :Note("Kein Betriebspunkt belegt")),pad:11));
                }
            }
            return body;
        }
    }
}
