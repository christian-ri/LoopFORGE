using Avalonia.Controls;
using Avalonia.VisualTree;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    // Test only. The same room identity is intentionally reused on the two levels.
    async Task VerifyParallel(string folder)
    {
        var box=new PlanBox(0,0,3,2);
        var room=new FloorRoom("R","Room",[box],[],[],20,2.5,0,"Tile",.01,29,box.Center){
            ExternalLoad=new(200,"Synthetic"),LoadInputs=new(0,0,"Synthetic"),
            Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,1e12)){Layout=new(1,false,1,.6,.1)}};
        var layout=BuildingLayout.Default();
        var upper=new BuildingStorey("U","Upper",StoreyKind.Upper,2.5,2.5)
            {Draft=new([room],[],null,new(0,0),null)};
        var snapshot=BuildingFloor.Empty("Synthetic · 2 × 200 W") with {Rooms=[room],
            Layout=layout with {Levels=[..layout.Levels,upper]},InterstoreyU=.5,
            FlowC=45,ReturnC=35,Fluid=new(1000,.001,4000),
            Site=new("Synthetic","","Deutschland","Test",true),OutsideC=-10,
            Distribution=new("Synthetic",2075,0,1e12,500,.001,.02,0,0,0,0,
                [new("A",.1289849246900971),new("B",.1624351062775285)],[]),
            DistributionLeads=[new("EG","R-HK01",1,1),new("U","R-HK01",1,1)]};
        string path=Path.Combine(folder,"parallel.lpfg");
        var hash=ProjectFiles.Save(path,snapshot,null);
        var replay=Engine.Parse<FloorBuilding>(Engine.Read(path));
        var system=BuildingDistribution.Parallel(BuildingCalculation.Calculate(replay));
        var draft=Path.Combine(folder,"parallel-draft");
        Directory.CreateDirectory(draft);
        ProcedureB.Write(draft,replay,system);
        var result=Engine.Parse<ProcedureBDraft>(File.ReadAllBytes(Path.Combine(draft,"verfahren-b.json")));
        if(result.Circuit is not {} circuit || Math.Abs(circuit.SolvedLh-36)>1e-5 || result.Outlets.Length!=2)
            throw new InvalidDataException("Parallel draft mismatch.");
        ShowBuilding(replay,path,hash);
        await buildingWorkspace!.VerifyCommonDialog(folder);
    }

    internal sealed partial class FloorStudyWindow
    {
        internal async Task VerifyCommonDialog(string folder)
        {
            await automatic;
            Navigate(OptimizeView);
            var pending=CheckParallelPlant();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            var confirm=owner.OwnedWindows.Single(w=>w.Title=="Gemeinsame Anlage prüfen");
            ((Control)confirm.Content!).GetVisualDescendants().OfType<Button>()
                .Single(x=>x.Content as string=="Parallele Anlage berechnen")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<500 && !pending.IsCompleted && !owner.OwnedWindows.Any(w=>w.Title=="Gesamtanlage · Vorplanung");i++)
                await Task.Delay(20);
            if(pending.IsCompleted)await pending;
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
            var window=owner.OwnedWindows.Single(w=>w.Title=="Gesamtanlage · Vorplanung");
            var body=(Control)window.Content!;
            body.UpdateLayout();
            var labels=body.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).ToArray();
            if(!labels.Contains($"{36d:N1} l/h") || !labels.Any(t=>t?.Contains($"{400d:N1} W")==true))
                throw new InvalidDataException("Missing combined delivery in Desktop.");
            using var image=new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)body.Bounds.Width,(int)body.Bounds.Height));
            image.Render(body);
            image.Save(Path.Combine(folder,"parallel.png"));
            window.Close();
            await pending;
            if(dirty)throw new InvalidDataException("Parallel study changed the saved project.");
        }
    }
}
