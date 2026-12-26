using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    static string IfcSummary(IfcSnapshot source)
    {
        int Count(string kind)=>source.Elements.Count(x=>x.Kind==kind);
        int Used(string kind)=>source.Elements.Count(e=>e.Kind==kind && source.Links.Any(l=>l.GlobalId==e.GlobalId));
        return $"{source.Schema} · {Count("Space")} Räume · {Used("Wall")}/{Count("Wall")} Wände zugeordnet\n"+
            $"{Used("Window")}/{Count("Window")} Fenster · {Used("Door")}/{Count("Door")} Türen · "+
            $"{Count("Slab")} Decken/Böden · {Count("Roof")} Dächer";
    }

    static string IfcDetails(IfcSnapshot source)
    {
        var links=source.Links.ToLookup(l=>l.GlobalId,l=>l.Level+" / "+l.Target);
        string Label(string kind)=>kind switch
        {
            "Space"=>"Raum","Wall"=>"Wand","Door"=>"Tür","Window"=>"Fenster","Opening"=>"Öffnung",
            "Storey"=>"Geschoss","Roof"=>"Dach","Slab"=>"Decke/Boden",_=>kind
        };
        var rows=source.Elements.Select(o=>$"{Label(o.Kind)} · {o.Name} · {o.GlobalId}"+
            (o.HeightM is {} height?$" · {height:G6} m hoch":"")+
            (o.ThermalDeclaration is {} raw?$" · ThermalTransmittance {raw} (Rohwert)":"")+
            (o.HostId!=null?" · Bezug "+o.HostId:"")+
            (o.SpaceIds.Length>0?"\nRaumbezug · "+string.Join(", ",o.SpaceIds):"")+
            (links.Contains(o.GlobalId)?"\n→ "+string.Join(", ",links[o.GlobalId]):"\n→ Nur Quelle"));
        return $"IFC-Projekt {source.ProjectId}\nSHA-256 {source.Revision}\n"+
            $"1 Einheit = {source.MetresPerUnit:G} m · Bezugshöhe {source.DatumM:G} m\n\n"+
            string.Join("\n",source.Warnings)+"\n\n"+string.Join("\n\n",rows);
    }

    const string IfcAssumptions="Die Räume bleiben bearbeitbar. Raumtemperaturen, Lüftung, Bauteilaufbauten und U-Werte sind Startannahmen. "+
        "Dach, Boden und Geschossdecken anhand der Quelle prüfen. Die IFC-Datei bleibt unverändert.";

    // Returns false only when the user requests the independent drawing workflow.
    async Task<bool> OpenIfc(string path,bool explicitImport=false)
    {
        FloorBuilding candidate;
        try{candidate=await Task.Run(()=>IfcBuildingImport.Read(path));}
        catch(LoopForge.Exchange.IfcWithoutSpacesException) when(!explicitImport){return false;}
        catch(Exception e) when(e is InvalidDataException or LoopForge.Exchange.IfcWithoutSpacesException)
        {
            return await Ask("IFC-Gebäude nicht übernommen",e.Message,"Als Zeichnung öffnen","Zurück")!=1;
        }
        var source=candidate.IfcSource!;
        var w=new Window{Title="IFC-Gebäude prüfen",Width=980,Height=680,MinWidth=780,MinHeight=570,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,Background=B(Paper)};
        var summary=Stack(10,T("Geschosse und Räume",17,Ink,true),Note(IfcSummary(source)));
        foreach(var level in candidate.Layout!.Levels.OrderByDescending(x=>x.BaseM))
        {
            var rooms=candidate.Layout.Project(candidate,level.Id).Rooms;
            summary.Children.Add(T(level.Name+" · "+level.BaseM.ToString("+0.00;-0.00;0.00")+" m",14,Ink,true));
            foreach(var room in rooms)
                summary.Children.Add(GridOf("*,Auto",T(room.Name,13),T($"{room.FloorAreaM2:N2} m² · {room.HeightM:N2} m",12,Muted)));
        }
        var details=new TextBox{IsReadOnly=true,TextWrapping=Avalonia.Media.TextWrapping.Wrap,Text=IfcDetails(source),
            AcceptsReturn=true,FontSize=12,IsVisible=false};
        var preview=new BuildingView(candidate,BuildingLayout.GroundId,new(),false);
        var toggle=StudioAction("Quellverzeichnis und Hinweise",()=>{});
        toggle.Click+=(_,_)=>{
            preview.IsVisible=!preview.IsVisible;
            details.IsVisible=!preview.IsVisible;
            toggle.Content=preview.IsVisible?"Quellverzeichnis und Hinweise":"Gebäude anzeigen";
        };
        var left=Box(Vertical("*,Auto",new Grid{Children={preview,details}},Row(toggle)),pad:10);
        var right=Box(new ScrollViewer{Content=summary},pad:14);
        var controls=GridOf("*,Auto",Note("Quelle und Zuordnungen bleiben in der Projektkopie erhalten."),
            Row(StudioAction("Abbrechen",()=>w.Close(0)),StudioAction("Nur Zeichnung",()=>w.Close(1)),
                StudioAction("Gebäude übernehmen",()=>w.Close(2),true)));
        var page=Vertical("Auto,12,*,12,Auto,12,Auto",T(candidate.Name+" · IFC-Import",21,Ink,true),new Border(),
            GridOf("*,12,330",left,new Border(),right),new Border(),
            Box(Stack(6,T($"{source.Warnings.Length} Prüfhinweise · Vorplanung",14,"#8A431A",true),
                Note(IfcAssumptions)),pad:12),new Border(),controls);
        page.Background=B(Paper);page.Margin=new(18);
        w.Content=page;
        var action=await w.ShowDialog<int>(this);
        if(action==1)return false;
        if(action!=2)return true;
        await Task.Run(()=>{
            using var stream=File.OpenRead(path);
            if(source.Revision!=Convert.ToHexString(SHA256.HashData(stream)))
                throw new IOException("Die IFC-Datei wurde geändert. Bitte erneut öffnen.");
        });
        if(await Leave())
        {
            ShowBuilding(candidate);
            buildingWorkspace!.MarkUnsaved();
        }
        return true;
    }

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

        Control IfcPanel(IfcSnapshot source)
        {
            bool reviewed=IfcReview.Current(project);
            var view=Stack(9,T("IFC · Import prüfen",17,Ink,true),Note(IfcSummary(source)),Note(IfcAssumptions),
                Note(reviewed?"Zuordnung bestätigt · Vorplanung ohne Freigabe.":
                    "Raumgrenzen, Zuordnungen, Öffnungen und thermische Annahmen vor der Berechnung prüfen.",
                    reviewed?StudioAccent:"#954315"));
            view.Children.Add(StudioAction("Quelle und Zuordnungen",()=>_=Try(async()=>{
                var box=new TextBox{Text=IfcDetails(source),AcceptsReturn=true,IsReadOnly=true,
                    TextWrapping=Avalonia.Media.TextWrapping.Wrap,FontSize=12};
                await Form("IFC · ursprüngliche Zuordnung",box,()=>Task.FromResult(true),"Schließen");
            })));
            view.Children.Add(StudioAction(reviewed?"Bestätigung zurücknehmen":"Zuordnung und Annahmen geprüft",
                ()=>_=Try(()=>{Change(model with {IfcReviewRevision=reviewed?null:IfcReview.Revision(project)});return Task.CompletedTask;})));
            return Box(view);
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
