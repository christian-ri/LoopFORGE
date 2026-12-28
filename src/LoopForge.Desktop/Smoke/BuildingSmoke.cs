using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using LoopForge.Application;
using LoopForge.Core;
using Point = LoopForge.Core.Point;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        internal async Task Verify(string folder)
        {
            if(Environment.GetEnvironmentVariable("LOOPFORGE_UFH_SMOKE")=="1")
            {
                if(Environment.GetEnvironmentVariable("LOOPFORGE_UFH_DOWNLOAD_SMOKE")=="1")
                {
                    var fetch=await FloorCatalog.Load(true,System.IO.Path.Combine(folder,"local-ufh"));
                    if(fetch.Errors.Length>0)throw new InvalidDataException(string.Join(" / ",fetch.Errors));
                }
                var catalog=await FloorCatalog.Load();
                foreach(var product in catalog.Products)
                    Console.WriteLine($"{product.Supplier} · {product.Name} · {product.Curves.Length}");
                if(catalog.Errors.Length>0||catalog.Products.Length!=7||catalog.Products.Sum(p=>p.Curves.Length)!=62)
                    throw new InvalidDataException("Local UFH import failed. "+string.Join(" / ",catalog.Errors));
                await VerifyFloorCatalog(folder);
            }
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
            async Task VerifyEquipment(bool calculated)
            {
                var beforeEquipment=model;
                var equipmentEdit=EditEquipment();
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
                var equipmentWindow=owner.OwnedWindows.Single(w=>w.Title=="LoopFORGE · Bauteilbibliothek");
                var editor=(Control)equipmentWindow.Content!;
                var menu=editor.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.ItemCount==(calculated?8:7));
                foreach(var section in calculated?new[]{7}:new[]{0,1,2,3,4,5,6})
                {
                    menu.SelectedIndex=section;
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{},Avalonia.Threading.DispatcherPriority.Background);
                    editor.UpdateLayout();
                    if(editor.GetVisualDescendants().OfType<Image>().All(i=>!i.IsVisible||i.Source==null))
                        throw new InvalidDataException("Missing equipment preview.");
                    using var capture=new RenderTargetBitmap(new PixelSize((int)editor.Bounds.Width,(int)editor.Bounds.Height));
                    capture.Render(editor);
                    using var output=File.Open(Path.Combine(folder,$"equipment-{section}.png"),FileMode.CreateNew);
                    capture.Save(output);
                }
                equipmentWindow.Close(false);await equipmentEdit;
                if(!ReferenceEquals(model,beforeEquipment))throw new InvalidDataException("Preview changed the project.");
            }
            await VerifyEquipment(false);
            await Calculate(false);
            if(result?.Rooms.Length!=7 || result.Hydraulics!=null)throw new InvalidDataException("Building load step failed.");
            await Calculate(true);
            if(result?.Hydraulics==null || result.Rooms.Single(r=>r.Input.Id=="BAD").Input.Name!="Bad" ||
                !result.Rooms.SelectMany(r=>r.Runs).All(r=>r.CorridorRouted))
                throw new InvalidDataException("Building circuit step failed.");
            await VerifyEquipment(true);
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
    }
}
