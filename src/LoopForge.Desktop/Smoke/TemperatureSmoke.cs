using Avalonia.Controls;
using Avalonia.VisualTree;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task VerifyTemperatureDialog(string folder)
        {
            var pending=CompareTemperatures();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            var modal=owner.OwnedWindows.Single(w=>w.Title=="Vorlauftemperatur vergleichen");
            var body=(Control)modal.Content!;
            Button Action(string title)=>body.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string==title);
            var run=Action("Berechnen");
            run.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for(int i=0;!run.IsEnabled && i<1200;i++)await Task.Delay(50);
            if(!Action("Vergleich speichern").IsEnabled)
                throw new InvalidDataException("Temperature comparison missing.");
            body.UpdateLayout();
            using var image=new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)body.Bounds.Width,(int)body.Bounds.Height));
            image.Render(body);
            image.Save(Path.Combine(folder,"temperatures.png"));
            modal.Close();
            await pending;
            if(dirty)throw new InvalidDataException("Temperature preview changed the project.");
        }
    }
}
