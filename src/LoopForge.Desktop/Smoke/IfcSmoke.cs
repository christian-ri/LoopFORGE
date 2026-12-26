using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        internal async Task VerifyIfcReview(Func<string,Task> shot)
        {
            Navigate(InputView);
            await shot("ifc-review");
            var page=(Control)Content!;
            page.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string=="Zuordnung und Annahmen geprüft")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if(project.IfcSource==null || !IfcReview.Current(project))throw new InvalidDataException("IFC review not recorded.");
            Restore(false);
            if(IfcReview.Current(project))throw new InvalidDataException("Undo retained the IFC review.");
        }
    }

    async Task VerifyIfc(string folder,Func<string,Task> shot)
    {
        var path=Path.Combine(folder,"rooms.ifc");
        if(!File.Exists(path))return;
        var opening=Load(path);
        for(int i=0;i<500 && OwnedWindows.Count==0 && !opening.IsCompleted;i++)await Task.Delay(20);
        await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
        var modal=OwnedWindows.Single(w=>w.Title=="IFC-Gebäude prüfen");
        var page=(Control)modal.Content!;
        page.UpdateLayout();
        using(var image=new RenderTargetBitmap(new PixelSize((int)page.Bounds.Width,(int)page.Bounds.Height)))
        {
            image.Render(page);
            image.Save(Path.Combine(folder,"ifc-preview.png"));
        }
        page.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string=="Gebäude übernehmen")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        if(buildingWorkspace?.Dirty!=true || current!=null)throw new InvalidDataException("IFC import did not create an unsaved building.");
        await shot("ifc-building");
        await buildingWorkspace.VerifyIfcReview(shot);
        files.Forget();
        Home();
    }
}
