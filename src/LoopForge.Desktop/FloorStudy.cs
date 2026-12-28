using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;
using Point = LoopForge.Core.Point;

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
        bool busy, dirty, leads=true;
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
            var timer=new Avalonia.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
            timer.Tick+=async (_,_)=>await MonitorRevision();
            AttachedToVisualTree+=(_,_)=>timer.Start();
            DetachedFromVisualTree+=(_,_)=>timer.Stop();
            if(input.Rooms.Any(r=>r.FloorSystem!=null)||
               input.Layout?.Levels.Any(l=>l.Draft?.Rooms.Any(r=>r.FloorSystem!=null)==true)==true)
            {
                var catalog=FloorCatalog.Load().GetAwaiter().GetResult();
                input=FloorSystems.Bind(input,catalog.Products);
                if(input.Rooms.Concat(input.Layout?.Levels.SelectMany(l=>l.Draft?.Rooms??[])??[])
                    .Any(r=>r.FloorSystem is {Bound:null}))
                    note="Lokale Heizkennlinien fehlen. Unter Heizflächen → FBH-System wählen die Herstellerdaten laden und Projekt erneut öffnen.";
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
    }
}
