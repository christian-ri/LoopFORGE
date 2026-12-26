using Avalonia.Controls;
using Avalonia.VisualTree;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        const int GuideView=9;
        PlanningStage stage;
        readonly SemaphoreSlim calculationSlot=new(1,1);
        CancellationTokenSource? scheduled;
        Task automatic=Task.CompletedTask;
        FloorBuilding? scheduledInput;
        string? scheduledLevel;
        string? guideProblem;
        PlanningStage attention;
        bool released;

        internal async Task VerifyGuide(Func<string,Task> capture)
        {
            if(view!=GuideView)throw new InvalidDataException("Guide not available on first use.");
            await automatic;
            if(!CanExport || !routed || result?.Rooms.Length!=7)throw new InvalidDataException("No automatic design · "+guideProblem);
            var initial=result;
            foreach(var s in Enum.GetValues<PlanningStage>())
            {
                GoTo(s);
                await capture("guide-"+s);
                if(!ReferenceEquals(result,initial))throw new InvalidDataException("Stage changed the result.");
            }
            SetGuide(false);
            if(!ReferenceEquals(result,initial) || owner.files.ReadStudio().Guided)throw new InvalidDataException("Expert mode lost revision.");
            SetGuide(true);
            GoTo(PlanningStage.Emitters);
            var modal=ChooseHeating();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            var form=(Control)owner.OwnedWindows.Single(w=>w.Title=="Heizsystem wählen").Content!;
            var fields=form.GetVisualDescendants().ToArray();
            fields.OfType<ComboBox>().Single(x=>x.Name=="GuideSystem").SelectedIndex=2;
            fields.OfType<TextBox>().Single(x=>x.Name=="GuideFloorShare").Text="62,5";
            fields.OfType<Button>().Single(b=>b.Content as string=="Übernehmen")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await modal.WaitAsync(TimeSpan.FromSeconds(5));
            await automatic;
            if(Room?.Heating?.FloorShare!=.625 || !dirty || !CanExport || ReferenceEquals(initial,result))
                throw new InvalidDataException("Mixed heating did not refresh the revision.");
            Restore(false);
            await automatic;
            if(dirty || !CanExport || Room?.Heating?.FloorShare==.625)throw new InvalidDataException("Heating undo failed.");
            Change(model with {Site=null});
            var invalid=automatic;
            if(CanExport || result!=null)throw new InvalidDataException("Stale export.");
            Restore(false);
            await Task.WhenAll(invalid,automatic);
            if(!CanExport || dirty || !ReferenceEquals(heatLoads?.Input,project))throw new InvalidDataException("Newer study lost after undo.");
            Restore(true);
            await automatic;
            if(CanExport || attention!=PlanningStage.Building || result!=null)throw new InvalidDataException("Missing climate accepted.");
            Restore(false);
            SetGuide(false);
            await automatic;
            if(view==GuideView || dirty || result!=null)throw new InvalidDataException("Old guide computation escaped cancellation.");
        }

        void StopGuide()
        {
            scheduled?.Cancel();
            scheduled=null;
            scheduledInput=null;
        }

        void SetGuide(bool enabled)
        {
            if(busy)return;
            owner.preferGuide=enabled;
            owner.SaveStudioPreferences();
            Navigate(enabled?GuideView:OverviewView);
        }

        // UX-07. Coalesce committed edits, never hold the UI while the core is solving.
        // An older computation may finish after a revision change. It cannot publish a result.
        void RefreshGuide()
        {
            if(view!=GuideView || released){StopGuide();return;}
            if(ReferenceEquals(project,scheduledInput) && scheduledLevel==levelId)return;
            StopGuide();
            scheduledInput=project;scheduledLevel=levelId;
            guideProblem=null;
            if(CanExport && routed && result!=null)
            {
                (attention,guideProblem)=PlanningGuide.Describe(result);
                return;
            }
            scheduled=new();
            automatic=ComputeGuide(project,levelId,scheduled);
        }

        async Task ComputeGuide(FloorBuilding snapshot,string level,CancellationTokenSource request)
        {
            bool Current()=>!released && scheduled==request && ReferenceEquals(project,snapshot) &&
                levelId==level && view==GuideView && !request.IsCancellationRequested;
            try
            {
                var token=request.Token;
                await Task.Delay(250,token);
                await calculationSlot.WaitAsync(token);
                GuideState state;
                try
                {
                    ProjectFiles.CheckRevision(location,savedHash);
                    state=await Task.Run(()=>PlanningGuide.Evaluate(snapshot,level,token),token);
                }
                finally{calculationSlot.Release();}
                if(!Current() || !state.Matches(project,levelId))return;
                ProjectFiles.CheckRevision(location,savedHash);
                ModelNotices.Local.Check(snapshot);
                attention=state.Attention;guideProblem=state.Reason;
                issues=EnvelopeReview.Inspect(model);
                calculationError=null;
                heatLoads=state.Loads;result=state.Active;routed=state.Design!=null;
                if(state.Design!=null)storeyDesigns[level]=state.Design;
                else storeyDesigns.Remove(level);
                stale=false;
                note=guideProblem??"Auslegung aktualisiert · Vorplanung ohne Freigabe.";
            }
            catch(OperationCanceledException) when(request.IsCancellationRequested){}
            catch(Exception e)
            {
                if(!Current())return;
                result=null;heatLoads=null;storeyDesigns.Clear();routed=false;stale=true;
                note=guideProblem=calculationError=Describe(e);attention=PlanningStage.Building;
            }
            finally
            {
                if(Current())
                {
                    scheduled=null;
                    Rebuild();
                }
                request.Dispose();
            }
        }
    }
}
