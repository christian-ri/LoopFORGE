using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace LoopForge.Revit2027;

internal enum PlanningStep { Review, Load, Calculate, Schedule, Design, Desktop, Edit, Profile, Import }

[Transaction(TransactionMode.ReadOnly)]
public sealed class LoadProjectCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) =>
        HeatingCommand.Show(data, ref message, PlanningStep.Load);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class LoadCalculationCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) =>
        HeatingCommand.Show(data, ref message, PlanningStep.Calculate);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class RoomScheduleCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) =>
        HeatingCommand.Show(data, ref message, PlanningStep.Schedule);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class EmitterCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) =>
        HeatingCommand.Show(data, ref message, PlanningStep.Design);
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class UnavailableCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) => Result.Cancelled;
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class HelpCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        TaskDialog.Show("LoopFORGE · Kurzhilfe",
            "Gebäude und Heizlast\n1. Grundriss öffnen. Bis zu 30 Räume oder MEP-Räume einer Ebene auswählen.\n" +
            "2. „Planung öffnen“ → „Standort und Hülle“. Klima per PLZ suchen. Aufbauten, Öffnungen und Grenzen prüfen. Fehlende Daten in LoopFORGE Desktop ergänzen.\n" +
            "3. „Heizlast prüfen“ wählen. „Kopie speichern“ sichert die Eingaben als LPFG. Zum Laden dieselben Räume auswählen.\n\n" +
            "Rohrnetz\nRohre und Formteile auswählen. „Netz erfassen“ speichert die Anschlüsse als JSON für die Prüfung in LoopFORGE Desktop.\n\n" +
            "4. Heizsysteme je Raum und Anlagendaten eingeben, auslegen und das Projekt als neue Datei speichern.\n"+
            "5. FBH-Verteilerpunkt wählen. Mit der neuen Datei prüfen und nur in einer Modellkopie platzieren.\n"+
            "6. Abgleich prüfen. „Platzieren“ und „Zurückschreiben“ ändern nach Bestätigung das Revit-Modell. Alle Werte dienen der Vorplanung.");
        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class CatalogCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)
    {
        try
        {
            var window=new CatalogWindow();
            new System.Windows.Interop.WindowInteropHelper(window).Owner=data.Application.MainWindowHandle;
            window.ShowDialog();
            return Result.Succeeded;
        }
        catch(Exception ex){message=ex.Message;return Result.Failed;}
    }
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class RulebookCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        using var stream = typeof(RulebookCommand).Assembly.GetManifestResourceStream("Physics.md")!;
        using var reader = new System.IO.StreamReader(stream);
        var window = new System.Windows.Window
        {
            Title = "LoopFORGE · Physik-Regelwerk (Entwurf, Englisch)",
            Width = 850, Height = 650,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Content = new System.Windows.Controls.TextBox
            {
                IsReadOnly = true, Text = reader.ReadToEnd(), Padding = new(18),
                TextWrapping = System.Windows.TextWrapping.Wrap,
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto
            }
        };
        new System.Windows.Interop.WindowInteropHelper(window).Owner = data.Application.MainWindowHandle;
        window.ShowDialog();
        return Result.Succeeded;
    }
}
