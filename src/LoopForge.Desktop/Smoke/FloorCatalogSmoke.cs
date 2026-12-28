using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        // Opt-in lab only. No supplier data is required by CI or bundled with the app.
        async Task VerifyFloorCatalog(string folder)
        {
            var box=new PlanBox(0,0,4,3);
            var input=BuildingFloor.Empty("Synthetic") with
            {
                Rooms=[new FloorRoom("R","Musterraum",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                    {ExternalLoad=new(420,"Synthetic")}],
                Manifold=new(-1,1),Site=new("Synthetic","","Deutschland","Synthetic",true)
            };
            var study=new FloorStudyWindow(owner,input);
            var edit=study.EditFloorSystem();
            Window? window=null;
            for(int i=0;i<200 && window==null;i++)
            {
                await Task.Delay(50);
                window=owner.OwnedWindows.SingleOrDefault(w=>w.Title=="FBH-System wählen");
                if(edit.IsFaulted)await edit;
            }
            if(window==null)throw new InvalidDataException("System dialog not shown.");
            var editor=(Control)window.Content!;
            try
            {
                editor.UpdateLayout();
                T Control<T>(string name) where T:Avalonia.Controls.Control=>
                    editor.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
                var menu=Control<ComboBox>("FloorSystem");
                if(menu.ItemCount!=8)throw new InvalidDataException("Missing systems or manual entry.");
                for(int i=7;i>=0;i--)
                {
                    menu.SelectedIndex=i;
                    if(i==7)continue;
                    var cover=Control<ComboBox>("FloorFinish");
                    for(int j=cover.ItemCount-1;j>=0;j--)
                    {
                        cover.SelectedIndex=j;
                        if(Control<ComboBox>("EdgePitch").ItemCount<1)throw new InvalidDataException("No feasible pitch.");
                    }
                }
                Control<ComboBox>("FloorFinish").SelectedIndex=1;
                Control<CheckBox>("ConfirmSystem").IsChecked=true;
                Control<CheckBox>("ConfirmBoundary").IsChecked=true;
                await Task.Delay(150);
                editor.UpdateLayout();
                if(editor is Panel panel)panel.Background=B(Paper);
                using var capture=new RenderTargetBitmap(new PixelSize((int)editor.Bounds.Width,(int)editor.Bounds.Height));
                capture.Render(editor);
                using var output=File.Open(System.IO.Path.Combine(folder,"ufh-dropdown.png"),FileMode.CreateNew);
                capture.Save(output);
                editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string=="Weiter")
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                if(!await edit.WaitAsync(TimeSpan.FromSeconds(4)))throw new InvalidDataException("Selection cancelled.");
                var bytes=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(study.project,Engine.Json);
                var reopened=new FloorStudyWindow(owner,Engine.Parse<FloorBuilding>(bytes));
                var result=BuildingCalculation.Design(BuildingCalculation.Calculate(reopened.project),null);
                var room=result.Rooms.Single();
                if(room.Runs.Length==0)throw new InvalidDataException("Local UFH design failed. "+room.RoutingIssue);
                Console.WriteLine($"UFH-019 · {room.Runs.Length} circuits · {room.AvailableW:G6} W");
            }
            finally{if(window.IsVisible)window.Close(false);}
        }
    }
}
