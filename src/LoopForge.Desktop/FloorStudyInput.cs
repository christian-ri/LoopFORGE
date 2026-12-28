using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        static readonly FilePickerFileType SaveType=new("LoopFORGE Projekt"){Patterns=[ProjectFormat.Pattern]};

        Task SaveStudy()=>SaveStudyTo(false);
        Task SaveCopy()=>SaveStudyTo(true);
        async Task SaveStudyTo(bool copy)
        {
            string? path=copy?null:location;
            string? expected=copy?null:savedHash;
            if(path==null)
            {
                var name=string.Concat(project.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
                var file=await owner.StorageProvider.SaveFilePickerAsync(new(){Title="Gebäudestudie speichern",
                    SuggestedFileName=name+"."+ProjectFormat.Extension,DefaultExtension=ProjectFormat.Extension,
                    ShowOverwritePrompt=true,FileTypeChoices=[SaveType]});
                path=file?.TryGetLocalPath();
                if(path==null)return;
                if(copy && location!=null && string.Equals(Path.GetFullPath(path),Path.GetFullPath(location),
                    OperatingSystem.IsLinux()?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Für die Kopie einen anderen Dateinamen wählen.");
                if(File.Exists(path))expected=ProjectFiles.Fingerprint(Engine.Read(path));
            }
            string target=Path.GetFullPath(path);
            var snapshot=project;
            savedHash=await Task.Run(()=>ProjectFiles.Save(target,snapshot,expected));
            location=target;
            owner.RememberBuilding(target,snapshot);
            savedModel=snapshot;dirty=!ReferenceEquals(snapshot,project);
            fileConflict=false;
            if(copy && calculationError!=null)StopGuide();
            note=dirty?"Weitere Änderungen noch ungespeichert":"Gespeichert · "+target;
            Rebuild();
            owner.SaveRecovery(dirty?project:null,null,location,savedHash);
        }
        string? savedHash;
        Task ExportStudy()=>ExportStudy(false);
        async Task ExportStudy(bool onlyLoads)
        {
            var computed=result;
            var snapshot=project;
            if(!CanExport || computed==null)return;
            var picked=await owner.StorageProvider.OpenFolderPickerAsync(new(){Title="Ziel für den Ausgabeordner wählen"});
            if(picked.FirstOrDefault()?.TryGetLocalPath() is not string folder)return;
            string path=Path.Combine(folder,"LoopFORGE-Fußboden-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            if(!CanExport || !ReferenceEquals(snapshot,project) || !ReferenceEquals(computed,result))
                throw new InvalidDataException("Projekt geändert. Erneut berechnen.");
            ProjectFiles.CheckRevision(location,savedHash);
            var loads=heatLoads;
            if((onlyLoads || !routed) && loads!=null)await Task.Run(()=>BuildingExport.WriteHeatLoad(loads,path));
            else await Task.Run(()=>BuildingExport.Write(computed,path,snapshot));
            SetNote("Export abgeschlossen · "+path);
        }
        async Task<bool> ConfirmClose()
        {
            bool discard=false;
            bool ok=await Form("Änderungen an der Gebäudestudie",Stack(12,Note("Die Studie enthält ungespeicherte Eingaben."),
                new CheckBox{Content="Änderungen verwerfen"}.ListenChecked(value=>discard=value)),
                ()=>Task.FromResult(true),"Fortfahren");
            if(!ok)return false;
            if(discard){owner.files.Forget();return true;}
            await SaveStudy();
            return !dirty;
        }

        async Task<bool> Form(string name,Control form,Func<Task<bool>> apply,string label="Übernehmen",double width=530,double height=590,Control? confirmation=null)
        {
            var w=new Window{Title=name,Width=width,Height=height,MinHeight=420,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ShowInTaskbar=false,Background=B(Paper)};
            var alert=Note("", "#A44121");
            var accept=ButtonFor(label,async()=>{
                try {if(await apply())w.Close(true);}
                catch(Exception e){alert.Text=Describe(e);}
            },true);
            var toolbar=Row(ButtonFor("Abbrechen",()=>w.Close(false)),accept);
            toolbar.HorizontalAlignment=HorizontalAlignment.Right;
            Control actions=toolbar;
            if(confirmation!=null)
            {
                w.MinWidth=590;
                actions=GridOf("*,Auto",confirmation,toolbar);
            }
            var panel=Vertical("Auto,*,Auto,Auto",T(name,19,Ink,true),new ScrollViewer{Content=form},alert,actions);
            panel.Margin=new(18);
            w.Content=panel;
            return await w.ShowDialog<bool>(owner);
        }

        static TextBox Entry(StackPanel panel,string title,string? text)
        {
            var t=new TextBox{Text=text,FontSize=14};
            panel.Children.Add(Stack(4,T(title,12,Muted),t));
            return t;
        }

        static Func<double> NumberEntry(StackPanel panel,string title,double value)
        {
            // A rounded display must not change imported geometry when editing another field.
            var displayed=value.ToString("G10");
            var field=Entry(panel,title,displayed);
            return ()=>field.Text==displayed && double.IsFinite(value)?value:ParseNumber(field.Text,title);
        }
    }
}

internal static class FloorCheckBoxEvents
{
    public static CheckBox ListenChecked(this CheckBox box,Action<bool> changed)
    {
        box.IsCheckedChanged+=(_,_)=>changed(box.IsChecked==true);
        return box;
    }
}
