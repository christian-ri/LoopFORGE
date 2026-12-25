using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LoopForge.Revit2027;

internal static class RibbonIcons
{
    // Original 24-unit line drawings. Render at the actual Revit button size.
    static string PathFor(string symbol) => symbol switch
    {
        "folder" => "M3 19V5H10L12 8H21V10 M3 19L6 11H22L19 19Z",
        "sync" => "M4 10A8 8 0 0 1 19 8H14 M19 8V3 M20 14A8 8 0 0 1 5 16H10 M5 16V21",
        "building" => "M3 21H21 M5 21V3H15V21 M15 9H20V21 M8 7H12 M8 11H12 M8 15H12",
        "rooms" => "M3 3H21V21H3Z M12 3V11H21 M3 14H8 M12 15V21 M6 6H9V10H6Z",
        "check" => "M11 20H4V4H19V10 M8 8H15 M8 12H11 M12 17L15 20L22 13",
        "layers" => "M2 7L12 2L22 7L12 12Z M2 12L12 17L22 12 M2 17L12 22L22 17",
        "radiator" => "M2 5H22V19H2Z M6 5V19 M10 5V19 M14 5V19 M18 5V19 M4 19V22 M20 19V22",
        "heat" => "M7 14V5A3 3 0 0 1 13 5V14A5 5 0 1 1 7 14 M10 10V18 M17 5H21 M17 10H20 M17 15H21",
        "table" => "M3 4H21V20H3Z M3 9H21 M3 14H21 M10 9V20",
        "coil" => "M3 22V5Q3 3 5 3H19Q21 3 21 5V17Q21 19 19 19H9Q7 19 7 17V9Q7 7 9 7H15Q17 7 17 9V13Q17 15 15 15H11V11H13 M9 22H21",
        "network" => "M2 3H8V9H2Z M16 3H22V9H16Z M9 16H15V22H9Z M8 6H16 M12 6V16",
        "manifold" => "M2 6H22V12H2Z M6 12V20 M12 12V20 M18 12V20",
        "flow" => "M3 8H21L16 3 M21 16H3L8 21",
        "valve" => "M3 7L21 19V7L3 19Z M12 13V4 M8 4H16",
        "sliders" => "M3 7H7 M11 7H21 M7 4H11V10H7Z M3 17H13 M17 17H21 M13 14H17V20H13Z",
        "target" => "M12 4A8 8 0 1 0 12 20A8 8 0 1 0 12 4 M12 2V8 M12 16V22 M2 12H8 M16 12H22",
        "report" => "M5 3H15L20 8V21H5Z M15 3V8H20 M9 12H16 M9 16H14",
        "warning" => "M12 3L22 21H2Z M12 10V14 M12 17V17.5",
        "exchange" => "M3 7H18L14 3 M18 7L14 11 M21 17H6L10 13 M6 17L10 21",
        "help" => "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2 M9 9A3 3 0 1 1 14 11L12 13V14 M12 17V17.5",
        "book" => "M12 6Q7 3 2 5V19Q7 17 12 20Q17 17 22 19V5Q17 3 12 6V20",
        _ => throw new ArgumentOutOfRangeException(nameof(symbol))
    };

    internal static BitmapSource Render(string symbol, int size, bool dark)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var hex = symbol switch
            {
                "heat" or "table" or "coil" or "radiator" => dark ? "#FFAA62" : "#BD520F",
                "check" => dark ? "#68D9AE" : "#147451",
                "warning" => dark ? "#FFD06C" : "#A46600",
                _ => dark ? "#71D7E6" : "#08647B"
            };
            var ink = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            if (symbol == "logo")
            {
                // GitHub README mark, first group of docs/assets/LoopFORGE.svg.
                dc.PushTransform(new ScaleTransform(size / 100d, size / 100d));
                dc.PushTransform(new TranslateTransform(3, 2));
                var orange = new SolidColorBrush(Color.FromRgb(228,124,53));
                dc.DrawGeometry(null, new Pen(orange, 3), Geometry.Parse("M47 4L85 26V70L47 92L9 70V26Z"));
                dc.DrawGeometry(null, new Pen(orange, size == 16 ? 4 : 2), Geometry.Parse("M9 26L47 48L85 26M47 4V92M9 70L47 48L85 70"));
                foreach (var point in new Point[] { new(47,4), new(85,26), new(85,70), new(47,92), new(9,70), new(9,26), new(47,48) })
                    dc.DrawEllipse(orange, null, point, 4.5, 4.5);
                dc.Pop();
            }
            else
            {
                dc.PushTransform(new ScaleTransform(size / 24d, size / 24d));
                var pen = new Pen(ink, size == 16 ? 2 : 1.5)
                {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
                };
                dc.DrawGeometry(null, pen, Geometry.Parse(PathFor(symbol)));
            }
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
