using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using LoopForge.Core;
using LoopForge.Application;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

[Transaction(TransactionMode.ReadOnly)]
public sealed class EditRoomsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        HeatingCommand.Show(data,ref message,PlanningStep.Edit);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class ImportPartsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        HeatingCommand.Show(data,ref message,PlanningStep.Import);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class ProfileCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        HeatingCommand.Show(data,ref message,PlanningStep.Profile);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class DesktopCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        HeatingCommand.Show(data,ref message,PlanningStep.Desktop);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class HeaderCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        SystemWorkflow.Run(data.Application.ActiveUIDocument,SystemStep.Header);
}

[Transaction(TransactionMode.Manual)]
public sealed class PlaceSystemCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        SystemWorkflow.Run(data.Application.ActiveUIDocument,SystemStep.Place);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class BalanceCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        SystemWorkflow.Run(data.Application.ActiveUIDocument,SystemStep.Balance);
}

[Transaction(TransactionMode.Manual)]
public sealed class WriteResultsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)=>
        SystemWorkflow.Run(data.Application.ActiveUIDocument,SystemStep.Write);
}

internal enum SystemStep { Header,Place,Balance,Write }

internal static class SystemWorkflow
{
    internal static Result Run(UIDocument ui,SystemStep step)
    {
        try
        {
            var doc=ui.Document;
            if(doc.IsFamilyDocument || (doc.IsReadOnly && step is SystemStep.Place or SystemStep.Write))return Result.Cancelled;
            var open=new OpenFileDialog{Title="Geprüften Projektstand wählen",Filter="LoopFORGE-Gebäude|*.lpfg"};
            if(open.ShowDialog()!=true)return Result.Cancelled;
            var bytes=Engine.Read(open.FileName);
            var project=Engine.Parse<FloorBuilding>(bytes);
            void Check()
            {
                if(!Engine.Read(open.FileName).SequenceEqual(bytes))throw new InvalidDataException("Projektdatei wurde geändert.");
                BuildingReview.MatchSnapshot(BuildingCommand.Capture(ui),project);
                ZoneReader.Check(doc,project);
                ModelWatch.Track(doc,project);
            }
            Check();
            if(step==SystemStep.Header)
            {
                if(doc.ActiveView.GenLevel?.UniqueId!=project.EnvelopeSource?.LevelId)
                    throw new InvalidDataException("Grundriss derselben Ebene öffnen.");
                var point=ui.Selection.PickPoint("FBH-Verteilerpunkt im Geschoss wählen");
                var updated=project with {Manifold=new(EquipmentFamily.Metres(point.X),-EquipmentFamily.Metres(point.Y))};
                var save=new SaveFileDialog{FileName=Path.GetFileNameWithoutExtension(open.FileName)+"-Verteiler.lpfg",
                    Filter="LoopFORGE|*.lpfg",DefaultExt=".lpfg",AddExtension=true};
                if(save.ShowDialog()!=true)return Result.Cancelled;
                Check();
                Engine.WriteNew(save.FileName,JsonSerializer.Serialize(updated,Engine.Json));
                TaskDialog.Show("LoopFORGE","Verteilerpunkt gespeichert. Heizflächen mit der neuen Datei erneut auslegen.");
                return Result.Succeeded;
            }
            var system=new ModelSystem(doc,project);
            system.Resolve(step==SystemStep.Place);
            if(step==SystemStep.Place)
            {
                var types=new FilteredElementCollector(doc).OfClass(typeof(FlexPipeType)).Cast<FlexPipeType>().ToArray();
                var systems=new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().ToArray();
                var window=new System.Windows.Window{Title="LoopFORGE · Anschlüsse zuordnen",Width=520,Height=380,
                    WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner};
                new System.Windows.Interop.WindowInteropHelper(window).Owner=ui.Application.MainWindowHandle;
                var panel=new System.Windows.Controls.StackPanel{Margin=new(20)};
                window.Content=panel;
                System.Windows.Controls.ComboBox Choose(string title,IEnumerable<Element> choices)
                {
                    var items=choices.OrderBy(x=>x.Name).ToArray();
                    if(items.Length==0)throw new InvalidDataException($"Typ fehlt im Revit-Projekt · {title}");
                    panel.Children.Add(new System.Windows.Controls.TextBlock{Text=title});
                    var field=new System.Windows.Controls.ComboBox{ItemsSource=items,DisplayMemberPath="Name",SelectedIndex=0,Margin=new(0,4,0,12)};
                    panel.Children.Add(field);return field;
                }
                var pipe=Choose("Flexrohr für die Anschlüsse",types);
                var supply=Choose("Vorlauf",systems.Where(s=>s.SystemClassification==MEPSystemClassification.SupplyHydronic));
                var ret=Choose("Rücklauf",systems.Where(s=>s.SystemClassification==MEPSystemClassification.ReturnHydronic));
                panel.Children.Add(new System.Windows.Controls.TextBlock{Text="Anschließend Erzeuger, ggf. HK-Verteiler und Heizkörpermittelpunkte im Grundriss wählen. Esc bricht ab.",TextWrapping=System.Windows.TextWrapping.Wrap});
                var ok=new System.Windows.Controls.Button{Content="Positionen wählen",Margin=new(0,14,0,0),Padding=new(6)};
                ok.Click+=(_,_)=>window.DialogResult=true;
                panel.Children.Add(ok);
                if(window.ShowDialog()!=true)return Result.Cancelled;
                string template=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "Autodesk","RVT 2027","Family Templates","English","Metric Mechanical Equipment.rft");
                if(!File.Exists(template))
                {
                    var select=new OpenFileDialog{Title="Metrische HLS-Bauteilvorlage ohne Basisbauteil",Filter="Revit-Vorlage|*.rft"};
                    if(select.ShowDialog()!=true)return Result.Cancelled;
                    template=select.FileName;
                }
                system.Place(ui,(FlexPipeType)pipe.SelectedItem,(PipingSystemType)supply.SelectedItem,(PipingSystemType)ret.SelectedItem,template,Check);
            }
            else system.Review(step==SystemStep.Write,Check);
            return Result.Succeeded;
        }
        catch(Autodesk.Revit.Exceptions.OperationCanceledException){return Result.Cancelled;}
        catch(Exception ex)
        {
            TaskDialog.Show("LoopFORGE · Vorgang abgebrochen",ex.Message);
            return Result.Cancelled;
        }
    }
}
