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
