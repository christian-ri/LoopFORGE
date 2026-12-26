using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Autodesk.Revit.DB;

namespace LoopForge.Revit2027;

public sealed class RibbonApplication : IExternalApplication
{
    const string Tab = "LoopFORGE";
    readonly List<(RibbonButton Button, string Symbol)> buttons = [];
    static readonly string AssemblyPath = typeof(RibbonApplication).Assembly.Location;

    public Result OnStartup(UIControlledApplication app)
    {
        app.CreateRibbonTab(Tab);
        RibbonPanel Panel(string name) => app.CreateRibbonPanel(Tab, name);

        Large(Panel(Tab), Action<HeatingCommand>("Planung\nöffnen", "logo",
            "Raumdaten einer Ebene prüfen, Projekt speichern oder laden und Ergebnisse exportieren. Grundriss öffnen oder bis zu 30 Räume derselben Art auswählen."));

        Stack(Panel("Projekt"),
            Action<LoadProjectCommand>("Projekt laden", "folder", "Eine bearbeitete LPFG-Datei öffnen und mit den erfassten Räumen abgleichen."),
            Action<DesktopCommand>("Desktop öffnen", "sync", "LPFG-Projekt im Desktop öffnen. Nach dem Speichern im Planungsfenster synchronisieren."));

        var building = Panel("Gebäudedaten");
        Large(building, Action<BuildingCommand>("Räume\nerfassen", "rooms",
            "Bis zu 30 Räume oder MEP-Räume einer Ebene als LPFG speichern. Ohne Auswahl werden sichtbare Räume im Grundriss erfasst."));
        Stack(building,
            Action<HeatingCommand>("Bauteile prüfen", "check", "Wandflächen, obere und untere Grenzen sowie offene Kanten je Raum in der Planung prüfen."),
            Action<ImportPartsCommand>("Schichten", "layers", "Aufbauten, U-Werte und Öffnungen aus Revit als Vorschlag prüfen."));

        Stack(Panel("Heizlast"),
            Action<LoadCalculationCommand>("Berechnen", "heat", "Passendes LPFG-Projekt wählen und die Heizlast nach der Revisionsprüfung berechnen."),
            Action<RoomScheduleCommand>("Raumlasten", "table", "Raumlasten aus einer geprüften LPFG-Datei neu berechnen und in Watt anzeigen."));

        var heating=Panel("Heizflächen");
        Large(heating,Action<EditRoomsCommand>("Systeme\nwählen","heat","Heizkörper, Fußbodenheizung und Mischbetrieb je Raum festlegen."));
        Stack(heating,
            Action<EmitterCommand>("Auslegen","coil","Raumlasten, Heizleistungen und Defizite prüfen."),
            Action<PlaceSystemCommand>("Platzieren","rooms","Positionen wählen und ein neues Zweirohrsystem nach Vorschau anlegen. Nur in einer Testkopie verwenden."));

        Stack(Panel("Rohrnetz"),
            Action<ExportCommand>("Netz erfassen", "network", "Rohre, Formteile und Geräte auswählen. Anschlüsse und Verbindungen als JSON speichern.", typeof(SelectionAvailable)),
            Action<HeaderCommand>("Verteiler", "manifold", "FBH-Verteilerposition im Grundriss wählen und neue LPFG-Datei speichern. HK-Verteiler beim Platzieren wählen."),
            Action<ProfileCommand>("Anlagendaten", "flow", "Kennlinien, Rohrdaten und Ventilprofile für das Zweirohrnetz eingeben."));

        Stack(Panel("Optimierung"),
            Action<BalanceCommand>("Abgleich", "valve", "Erstelltes System prüfen, Einstellwerte berechnen und Netz exportieren. Keine Modelländerung."),
            Pending("Optimieren", "sliders", "Systemvarianten können in Revit noch nicht verglichen werden."));

        Stack(Panel("Ergebnisse"),
            Action<HighlightCommand>("Bauteil zeigen", "target", "Auswahldatei aus LoopFORGE öffnen und das geprüfte Bauteil im aktuellen Projekt markieren."),
            Action<BalanceCommand>("Prüfbericht", "report", "Hydraulische Prüfung ausführen und Prüfbericht exportieren."),
            Action<WriteResultsCommand>("Zurückschreiben", "warning", "Nach Prüfung nur LF-Parameter der erzeugten Bauteile aktualisieren. Änderungen einzeln in der Vorschau prüfen."));

        var exchange = (PulldownButton)Panel("Datenaustausch").AddItem(
            new PulldownButtonData("LF.Exchange", "Import und\nExport") { ToolTip = "Dateien mit LoopFORGE Desktop austauschen." });
        Register(exchange, "exchange");
        foreach (var item in new[] {
            Action<LoadProjectCommand>("Projekt importieren (.lpfg)", "folder", "Desktop-Projekt mit der aktuellen Raumauswahl abgleichen.", scope: "Exchange"),
            Action<BuildingCommand>("Räume exportieren (.lpfg)", "rooms", "Raumdaten für die Desktop-Anwendung speichern.", scope: "Exchange"),
            Action<ExportCommand>("Netz exportieren (.json)", "network", "Ausgewählte Anschlüsse für LoopFORGE Desktop speichern.", typeof(SelectionAvailable), "Exchange") })
            Register(exchange.AddPushButton(item.Data), item.Symbol);

        Stack(Panel("Werkzeuge"),
            Action<HelpCommand>("Kurzhilfe", "help", "Schritte für Gebäudeplanung und Rohrnetzerfassung anzeigen.", typeof(AlwaysAvailable)),
            Action<RulebookCommand>("Regelwerk", "book", "Das mitgelieferte englische Physik-Regelwerk öffnen.", typeof(AlwaysAvailable)),
            Action<CatalogCommand>("Herstellerdaten", "layers", "Lokale VDI-, ETIM- und DATANORM-Daten durchsuchen. Heizkörper unter Systeme wählen zuordnen.",typeof(AlwaysAvailable)));

        RefreshIcons();
        app.ThemeChanged += ThemeChanged;
        app.ControlledApplication.DocumentChanged+=ModelWatch.Changed;
#if REVIT_LAB
        if(Environment.GetEnvironmentVariable("LOOPFORGE_REVIT_SMOKE")=="1")app.Idling+=ModelSystem.NativeSmoke;
#endif
        return Result.Succeeded;
    }

    record Item(PushButtonData Data, string Symbol);

    static Item Action<T>(string text, string symbol, string tip, Type? availability = null, string scope = "LF") where T : IExternalCommand =>
        new(new PushButtonData($"{scope}.{typeof(T).Name}.{symbol}", text, AssemblyPath, typeof(T).FullName)
        {
            ToolTip = tip,
            AvailabilityClassName = (availability ?? typeof(ProjectAvailable)).FullName
        }, symbol);

    static Item Pending(string text, string symbol, string reason) =>
        Action<UnavailableCommand>(text, symbol, reason, typeof(Unavailable));

    void Register(RibbonButton button, string symbol) => buttons.Add((button, symbol));

    void Large(RibbonPanel panel, Item item) => Register((PushButton)panel.AddItem(item.Data), item.Symbol);

    void Stack(RibbonPanel panel, Item first, Item second, Item? third = null)
    {
        var items = third == null ? panel.AddStackedItems(first.Data, second.Data)
                                  : panel.AddStackedItems(first.Data, second.Data, third.Data);
        Register((PushButton)items[0], first.Symbol);
        Register((PushButton)items[1], second.Symbol);
        if (third != null) Register((PushButton)items[2], third.Symbol);
    }

    void ThemeChanged(object? sender, ThemeChangedEventArgs args) => RefreshIcons();

    void RefreshIcons()
    {
        bool dark = UIThemeManager.CurrentTheme == UITheme.Dark;
        foreach (var (button, symbol) in buttons)
        {
            button.Image = RibbonIcons.Render(symbol, 16, dark);
            button.LargeImage = RibbonIcons.Render(symbol, 32, dark);
        }
    }

    public Result OnShutdown(UIControlledApplication app)
    {
        app.ThemeChanged -= ThemeChanged;
        app.ControlledApplication.DocumentChanged-=ModelWatch.Changed;
        buttons.Clear();
        return Result.Succeeded;
    }
}

public class ProjectAvailable : IExternalCommandAvailability
{
    public virtual bool IsCommandAvailable(UIApplication app, CategorySet categories) =>
        app.ActiveUIDocument?.Document is { IsFamilyDocument: false, IsLinked: false };
}

public sealed class SelectionAvailable : ProjectAvailable
{
    public override bool IsCommandAvailable(UIApplication app, CategorySet categories) =>
        base.IsCommandAvailable(app, categories) && !categories.IsEmpty;
}

public sealed class AlwaysAvailable : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication app, CategorySet categories) => true;
}

public sealed class Unavailable : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication app, CategorySet categories) => false;
}
