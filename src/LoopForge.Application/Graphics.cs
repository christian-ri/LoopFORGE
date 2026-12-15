using System.Globalization;
using System.Text;
using System.Net;
using LoopForge.Core;

namespace LoopForge.Application;

public static class Graphics
{
    private const string Ink = "#173142", Hot = "#c4561c", Cold = "#177491";
    internal static string Escape(string? text) => WebUtility.HtmlEncode(text ?? "");
    private static string Num(double n) => n.ToString("0.########", CultureInfo.InvariantCulture);

    private static StringBuilder Canvas(double width, double height, string label) =>
        new($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {Num(width)} {Num(height)}' role='img' aria-label='{Escape(label)}' font-family='Arial, sans-serif' fill='{Ink}' text-anchor='middle'><title>{Escape(label)}</title><rect width='100%' height='100%' fill='#fff'/>");

    public static string Floor(FloorInput input, Circuit circuit)
    {
        var svg = Canvas(input.WidthM, input.HeightM, input.Room);
        var first = circuit.Segments[0].Start;
        svg.Append($"<path d='M{Num(first.X)} {Num(first.Y)}");
        foreach (var s in circuit.Segments)
        {
            var r = Num(s.RadiusM);
            svg.Append(s.RadiusM == 0 ? " L" : $" A{r} {r} 0 0 {(s.Clockwise ? 1 : 0)} ");
            svg.Append($"{Num(s.End.X)} {Num(s.End.Y)}");
        }
        svg.Append($"' stroke='{Hot}' fill='none' stroke-width='{Num(input.OuterDiameterM)}'/>");
        foreach (var (point, color) in new[] { (first, Hot), (circuit.Segments[^1].End, Cold) })
            svg.Append($"<circle cx='{Num(point.X)}' cy='{Num(point.Y)}' r='{Num(input.OuterDiameterM * 1.8)}' fill='{color}'/>");
        return svg.Append("</svg>").ToString();
    }

    internal record Part(Link Edge, bool Forward);

    // Collapse only series runs. If the network does not have two common headers,
    // use an explicit connection list instead of inferring a fictitious topology.
    internal static List<List<Part>>? Rows(Network n, out string start, out string end)
    {
        start = end = "";
        var incident = n.Nodes.ToDictionary(v => v.Id, v => n.Links.Where(e => e.From == v.Id || e.To == v.Id).ToArray());
        var headers = incident.Where(p => p.Value.Length > 2).Select(p => p.Key).ToArray();
        if (headers.Length != 2) return null;
        start = headers[0];
        end = headers[1];
        var used = new HashSet<string>();
        var paths = new List<List<Part>>();
        foreach (var first in incident[start])
        {
            string at = start;
            var edge = first;
            var row = new List<Part>();
            while (at != end)
            {
                if (!used.Add(edge.Id)) return null;
                bool forward = edge.From == at;
                row.Add(new(edge, forward));
                at = forward ? edge.To : edge.From;
                if (at == start) return null;
                if (at != end) edge = incident[at].Single(next => next.Id != edge.Id);
            }
            paths.Add(row);
        }
        return used.Count == n.Links.Length ? [.. paths.OrderByDescending(row => row.Any(p => p.Edge is Pump))] : null;
    }

    public static string Network(Network n, Solution solved, bool de, Status? status = null)
    {
        var flows = solved.Links.ToDictionary(f => f.Id);
        var rows = Rows(n, out var from, out var to);
        bool table = rows == null;
        rows ??= [.. n.Links.Select(e => new List<Part> { new(e, true) })];
        int margin = table ? 180 : 90;
        int width = Math.Max(940, rows.Max(r => r.Count) * 218 + margin * 2);
        int right = width - margin;
        int height = rows.Count * 142 + 12 + (status == null ? 0 : 28);
        var svg = Canvas(width, height, n.Name);
        void Text(int x, int y, string value, int size, string color = Ink, int weight = 500)
        {
            int fit = x < margin || x > right || size == 11 ? 76 : 194;
            string squeeze = value.Length * size * 0.62 > fit ? $" textLength='{fit}' lengthAdjust='spacingAndGlyphs'" : "";
            svg.Append($"<text x='{x}' y='{y}' font-size='{size}' font-weight='{weight}' fill='{color}'{squeeze}>{Escape(value)}</text>");
        }
        void Dot(int x, int y) => svg.Append($"<circle cx='{x}' cy='{y}' r='4.5' fill='{Ink}'/>");
        if (!table)
        {
            int last = 71 + (rows.Count - 1) * 142;
            svg.Append($"<path d='M{margin} 71V{last}M{right} 71V{last}' stroke='{Ink}' stroke-width='3'/>");
        }
        for (int row = 0; row < rows.Count; row++)
        {
            var path = rows[row];
            int y = 71 + row * 142;
            if (table) { from = path[0].Edge.From; to = path[0].Edge.To; }
            if (table || row == 0)
            {
                Text(margin - 42, y + 5, from, 16, Ink, 700);
                Text(right + 42, y + 5, to, 16, Ink, 700);
            }
            int Pos(int i) => margin + (right - margin) * i / path.Count;
            for (int i = 0; i < path.Count; i++)
            {
                var (e, forward) = path[i];
                var f = flows[e.Id];
                var q = forward ? f.FlowM3S : -f.FlowM3S;
                string color = e is Pump or Source ? Ink : q >= 0 ? Hot : Cold;
                int a = Pos(i), b = Pos(i + 1), x = (a + b) / 2;
                string name = e switch
                {
                    Source => de ? "Erzeuger" : "Source", Pump => de ? "Pumpe" : "Pump",
                    Pipe p => $"Ø {p.DiameterM * 1000:G4} mm · {p.LengthM:G4} m",
                    Valve => (de ? "Ventil " : "Valve ") + f.Setting,
                    _ => de ? "Heizkörper" : "Emitter"
                };
                svg.Append($"<g data-link='{e.Id}'><title>{e.Id} · {e.From} → {e.To} · {f.FlowM3S * 3.6e6:F2} L/h</title>");
                svg.Append($"<path d='M{a} {y}H{b}' stroke='{color}' stroke-width='3'/>");
                if (q != 0)
                    svg.Append($"<path transform='translate({(q > 0 ? b - 25 : a + 25)} {y}) scale({Math.Sign(q)} 1)' d='M-6 -6L6 0L-6 6Z' fill='{color}'/>");
                svg.Append($"<g transform='translate({x} {y})' stroke='{color}' stroke-width='2.5' fill='white' stroke-linejoin='round'>");
                svg.Append(e switch
                {
                    Pump => $"<circle r='18'/><path transform='scale({(q < 0 ? -1 : 1)} 1)' d='M-6 -9L10 0L-6 9Z' fill='{color}'/>",
                    Valve => "<path d='M-16 -11L16 11V-11L-16 11ZM0 0V-16M-7 -16H7'/>",
                    Emitter => "<rect x='-25' y='-14' width='50' height='28' rx='4'/><path d='M-15 -9V9M-5 -9V9M5 -9V9M15 -9V9'/>",
                    Source => "<rect x='-18' y='-18' width='36' height='36' rx='5'/><path fill='none' d='M-10 5Q-5 -14 0 0T10 -5'/>",
                    _ => "<rect x='-16' y='-5' width='32' height='10' rx='2'/>"
                });
                svg.Append("</g>");
                Text(x, y - 43, e.Id, 16, Ink, 700);
                Text(x, y - 25, name, 13, "#566c78");
                Text(x, y + 40, $"{Math.Abs(q) * 3.6e6:F1} L/h  ·  {(e is Pump ? f.DropPa : Math.Abs(f.DropPa)) / 1000:F2} kPa", 14, color, 600);
                svg.Append("</g>");
                Dot(a, y);
                if (i > 0) Text(a, y - 12, forward ? e.From : e.To, 11, "#5b717c");
            }
            Dot(right, y);
        }
        if (status != null) svg.Append($"<text x='{width/2}' y='{height-12}' font-size='15'>{status} · NOT_VERIFIED · {Escape(de ? "Keine Montagefreigabe" : "No installation release")}</text>");
        return svg.Append("</svg>").ToString();
    }
}
