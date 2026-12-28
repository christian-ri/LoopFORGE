using Avalonia.Controls;
using Avalonia.VisualTree;
using LoopForge.Application;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        internal async Task VerifyGuide(Func<string,Task> capture,string folder)
        {
            string GuideStatus()=>$"dirty={dirty}, export={CanExport}, busy={busy}, scheduled={scheduled!=null}, "+
                $"current={ReferenceEquals(scheduledInput,project)}, sameLoad={ReferenceEquals(heatLoads?.Input,project)}, "+
                $"rooms={result?.Rooms.Length}, routed={routed}, view={view}, released={released}, "+
                $"problem={guideProblem}, error={calculationError}, note={note}";
            if(view!=GuideView)throw new InvalidDataException("Guide not available on first use.");
            await automatic;
            if(!CanExport || !routed || result?.Rooms.Length!=7)throw new InvalidDataException("No automatic design · "+GuideStatus());
            location=Path.Combine(folder,"revision-monitor.lpfg");
            savedHash=ProjectFiles.Save(location,project,null);
            await MonitorRevision();
            if(!CanExport)throw new InvalidDataException("Unchanged file reported stale.");
            await File.AppendAllTextAsync(location," ");
            await MonitorRevision();
            if(CanExport || result!=null || heatLoads!=null || storeyDesigns.Count!=0 || calculationError==null)
                throw new InvalidDataException("External project change did not invalidate open results.");
            location=null;savedHash=null;fileConflict=false;
            StopGuide();Rebuild();await automatic;
            if(!CanExport || result==null)throw new InvalidDataException("Guide did not recover after revision check.");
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
            if(!CanExport || dirty || !ReferenceEquals(heatLoads?.Input,project))throw new InvalidDataException("Newer study lost after undo · "+GuideStatus());
            Restore(true);
            await automatic;
            if(CanExport || attention!=PlanningStage.Building || result!=null)throw new InvalidDataException("Missing climate accepted.");
            Restore(false);
            SetGuide(false);
            await automatic;
            if(view==GuideView || dirty || result!=null)throw new InvalidDataException("Old guide computation escaped cancellation.");
        }
    }
}
