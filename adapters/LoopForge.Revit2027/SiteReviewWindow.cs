using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal sealed class SiteReviewWindow : Window
{
    internal FloorBuilding Project { get; private set; }

    public SiteReviewWindow(FloorBuilding input)
    {
        Project = input;
        Title = "LoopFORGE · Standort und Gebäudehülle";
        Width = 690;
        Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new StackPanel { Margin = new(22) };
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        TextBlock Note(string text, bool heading = false)
        {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap,
                FontSize = heading ? 16 : 13, FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new(0, heading ? 12 : 5, 0, 5) };
            body.Children.Add(block);
            return block;
        }

        Note("1   Standort und Auslegungsklima", true);
        Note("Deutsche Postleitzahl eingeben oder den Standort aus dem geladenen Projekt übernehmen.");
        var row = new WrapPanel();
        body.Children.Add(row);
        var postal = new TextBox { Width = 110, Padding = new(6), Text = input.Site?.PostalCode ?? "" };
        var lookup = new Button { Content = "Klima offline suchen", Padding = new(10,4,10,4), Margin = new(8,0,0,0) };
        row.Children.Add(postal);
        row.Children.Add(lookup);
        var status = Note("");
        var site = input.Site;
        double outside = input.OutsideC;
        void DisplayClimate()
        {
            status.Text = site == null ? "Noch kein Klimawert gewählt." :
                $"{site.Municipality} · {site.Country} · {outside:G} °C · {(site.Assumed ? "vorläufig" : "Projektwert")}\n{site.Reference}";
        }
        DisplayClimate();
        postal.TextChanged += (_,_) => { site = null; DisplayClimate(); };
        lookup.Click += (_,_) =>
        {
            try
            {
                site = LocalClimate.Find(postal.Text.Trim());
                if (site?.Local is not {} local)
                {
                    status.Text = "Keine exakte PLZ gefunden. PLZ prüfen oder ein Projekt mit dokumentiertem Standort aus LoopFORGE Desktop laden.";
                    return;
                }
                outside = local.DesignOutsideC;
                DisplayClimate();
            }
            catch (Exception ex) { site = null; status.Text = ex.Message; }
        };

        Note("2   Systemtemperaturen für die Heizflächen", true);
        var temperatures=new WrapPanel{Margin=new(0,6,0,8)};
        body.Children.Add(temperatures);
        TextBox Temperature(string label,double degrees)
        {
            temperatures.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});
            var field=new TextBox{Text=degrees.ToString("R"),Padding=new(4),Width=80,Margin=new(8,0,16,0)};
            temperatures.Children.Add(field);return field;
        }
        var flow=Temperature("Vorlauf °C",input.FlowC);
        var ret=Temperature("Rücklauf °C",input.ReturnC);
        Note("3   Annahmen für die Vorplanung prüfen", true);
        Note("Einzelgeschoss mit Flachdach gegen Außenluft und Boden gegen Erdreich. Bei abweichenden Grenzen, etwa in einem Zwischengeschoss, keine interne Schätzung bestätigen.");
        Note($"Erdreich {input.GroundC:G} °C · {input.EnvelopeSource?.Inserts.Length ?? 0} erfasste Einbauten · " +
            $"{input.Plan?.Openings.Length ?? 0} modellierte Öffnungen. Einbauten werden nicht automatisch als Fenster oder Türen berechnet. Fehlende Öffnungen und Schichten in LoopFORGE Desktop ergänzen.").Foreground = Brushes.SaddleBrown;
        var details = new Expander { Header = "Aufbauten und Raumwerte ansehen", Margin = new(0,8,0,8) };
        static string Layers(AssemblyInput a) => a.Name + (a.ReviewedUWm2K is double u?$" · Revit U {u:G4} W/(m²·K) · ":" · ") +
            string.Join(", ", a.Layers.Select(l => $"{l.Name} {l.ThicknessM:G} m / {l.ConductivityWMK:G} W/(m·K)"));
        var walls = input.Plan?.WallTypes.Select(t => $"{t.Id} · {Layers(t.Assembly)}") ?? [Layers(input.Wall)];
        details.Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(8),
            Text = string.Join("\n", walls.Append($"Dach · {Layers(input.Roof)}").Append($"Boden · {Layers(input.Ground)}")
                .Concat(input.Rooms.Select(r => $"{r.Name} · {r.SetpointC:G} °C · Luftwechsel {r.AirChangesPerHour:G} 1/h · {RoomDefaults.Origin(r)} {RoomDefaults.Missing(r)}"))) };
        body.Children.Add(details);
        var review = new CheckBox { Content = "Aufbauten, Öffnungen und Randbedingungen geprüft und für diese Studie passend",
            IsChecked = input.ReviewedModelAssumptions, Margin = new(0,8,0,8) };
        body.Children.Add(review);
        Note("Ohne Bestätigung bleiben interne Heizlasten gesperrt. Dokumentierte externe Raumlasten können verwendet werden.");
        var error = Note("");
        error.Foreground = Brushes.Firebrick;
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        body.Children.Add(buttons);
        buttons.Children.Add(new Button { Content = "Abbrechen", IsCancel = true, Padding = new(12,6,12,6) });
        var apply = new Button { Content = "Übernehmen", Padding = new(12,6,12,6), Margin = new(8,0,0,0) };
        buttons.Children.Add(apply);
        apply.Click += (_,_) =>
        {
            if (site == null) { error.Text = "Zuerst einen Standort wählen."; return; }
            static bool Parse(TextBox field,out double value)=>double.TryParse(field.Text.Replace(',','.'),
                System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out value);
            if(!Parse(flow,out var supply)||!Parse(ret,out var back)){error.Text="Temperaturen prüfen.";return;}
            var candidate = input with { FlowC=supply,ReturnC=back,Site = site, OutsideC = outside, ReviewedModelAssumptions = review.IsChecked == true };
            try { BuildingFloor.Preview(candidate); }
            catch (Exception ex) { error.Text = ex.Message; return; }
            Project = candidate;
            DialogResult = true;
        };
    }
}
