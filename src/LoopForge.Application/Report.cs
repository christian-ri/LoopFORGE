using System.Reflection;
using System.Text;
using LoopForge.Core;
using static LoopForge.Application.Graphics;

namespace LoopForge.Application;

public static class Report
{
    private static string Resource(string suffix)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith(suffix, StringComparison.Ordinal)))!;
        return new StreamReader(stream).ReadToEnd();
    }

    public static string Render(Run run, bool de)
    {
        string L(string en, string german) => de ? german : en;
        var n = run.Input;
        var study = run.Hydraulic;
        var result = study.Result;
        var page = new StringBuilder();
        void Add(string s) => page.Append(s);
        void Header(string title) => Add($"<h2>{Escape(title)}</h2>");
        void Table(params string[] labels) => Add("<div class='scroll'><table><thead><tr>" +
            string.Concat(labels.Select(label => $"<th>{Escape(label)}</th>")) + "</tr></thead><tbody>");
        void Row(params string?[] values) => Add("<tr>" + string.Concat(values.Select(text =>
            $"<td>{Escape(text ?? "—")}</td>")) + "</tr>");
        void End() => Add("</tbody></table></div>");
        void Metric(string title, string? value, string unit) =>
            Add($"<div><span>{title}</span><b>{value ?? "—"}</b> <small>{unit}</small></div>");
        void Issues(IEnumerable<Diagnostic> issues)
        {
            foreach (var issue in issues) Add($"<p class='issue'>{issue.Status} · {Escape(issue.Component)} {Escape(issue.Message)}</p>");
        }

        Add($"""
        <!doctype html><html lang='{L("en","de")}'><head><meta charset='utf-8'>
        <meta name='viewport' content='width=device-width, initial-scale=1'>
        <title>LoopFORGE · {Escape(n.Name)}</title><style>{Resource("Report.css")}</style></head>
        <body><header><nav><div class='brand'>{Resource("LoopFORGE.svg")}</div>
        <span>Flow Optimization, Routing and Graph Engineering</span>
        <a href='schedule.xlsx' download>XLSX ↓</a><a href='results.json' download>JSON ↓</a><a href='network.svg' download>SVG ↓</a>
        <button onclick='print()'>{L("Print","Drucken")} / PDF</button></nav></header>
        <main><div class='overline'>LoopFORGE &nbsp; / &nbsp; {L("Engineering study","Berechnungsbericht")} &nbsp; / &nbsp; 01</div>
        <h1>{Escape(n.Name)}</h1><p>{Escape(n.Origin)}</p>
        <div class='notice'>{L("Research prototype · No compliance or commissioning approval","Forschungsprototyp · Kein Normnachweis oder Inbetriebnahmeprotokoll")}</div>
        """);
        void Verdict()
        {
            Add($"<div class='notice'><b>{L("Overall","Gesamt")} · {run.Status} · {L("No installation release","Keine Montagefreigabe")}</b>");
            foreach (string reason in run.Blockers) Add($"<div>{Escape(reason)}</div>");
            Add("</div>");
        }
        Verdict();
        if (study.Candidates > 0)
            Add($"<p>{study.Candidates} {L("attempted","geprüft")} · {study.Rejected} {L("rejected","verworfen")} · {study.Unresolved} {L("unresolved","ungeklärt")}</p>");
        if (study.Candidates > 0 && study.Baseline != null && run.BaselineHeat != null)
        {
            Add($"""
            <div class='switch' role='group' aria-label='{L("Comparison","Vergleich")}'>
            <button aria-pressed='false' onclick='showRun(0)'>{L("Initial settings","Ausgangszustand")}</button>
            <button aria-pressed='true' onclick='showRun(1)'>{L("Balancing result","Abgleich")}</button>
            <span>{study.Candidates} {L("combinations","Kombinationen")} &nbsp; · &nbsp; {L("Tolerance","Toleranz")} {n.TargetTolerance:P1}</span></div>
            """);
            View(study.Baseline, run.BaselineHeat, true);
        }
        View(result, run.Heat, false);
        if (run.Coverage.Length > 0)
        {
            Header(L("Emitter capacity at operating flow","Heizleistung am Betriebspunkt"));
            Table("ID",L("Room","Raum"),L("Product","Produkt"),L("Load W","Bedarf W"),L("Available W","Verfügbar W"),L("Unmet W","Fehlend W"),"Status");
            foreach (var c in run.Coverage) Row(c.Emitter,c.Room,c.Product,c.RequestedW?.ToString("F1"),
                c.AvailableW?.ToString("F1"),c.UnmetW?.ToString("F1"),c.Status.ToString());
            End();
        }
        if (run.Review.Paths.Length > 0)
        {
            Header(L("Operating paths","Fließwege am Betriebspunkt"));
            Table("ID",L("Passive Pa","Passiv Pa"),L("Valve Pa","Ventil Pa"),L("Valve share","Ventilanteil"),L("Highest passive loss","Höchster passiver Verlust"));
            foreach (var p in run.Review.Paths) Row(p.Emitter,p.PassivePa.ToString("F1"),p.ValvePa.ToString("F1"),
                p.OperatingValveShare?.ToString("P2"),p.Critical ? "●" : "");
            End();
        }

        void View(Solution s, HeatBalance heat, bool before)
        {
            var temps = heat.Links.ToDictionary(t => t.Id);
            var pumps = n.Links.OfType<Pump>().Select(p => s.Links.Single(f => f.Id == p.Id)).ToArray();
            Add($"<article {(before ? "hidden" : "")}><div class='metrics'>");
            Metric(L("Design load","Soll-Heizlast"), n.Links.OfType<Emitter>().All(e => e.Design != null) ?
                n.Links.OfType<Emitter>().Sum(e => e.Design!.LoadW).ToString("F0") : null, "W");
            Metric(L("Pump flow","Volumenstrom"), pumps.Length == 1 ? (pumps[0].FlowM3S * 3.6e6).ToString("F1") : null, "L/h");
            Metric(L("Pump rise","Druckerhöhung"), pumps.Length == 1 ? (-pumps[0].DropPa / 1000).ToString("F2") : null, "kPa");
            Metric(L("Max. flow error","Max. Abweichung"), s.Links.Any(f => f.TargetM3S != null) ?
                (s.MaxRelativeError * 100).ToString("F4") : null, "%");
            Add("</div><section>");
            Header(L("Hydraulic network","Hydraulisches Netz"));
            Add($"<p>{n.Nodes.Length} {L("nodes","Knoten")} · {n.Links.Length} {L("components","Bauteile")} · {s.CycleCount} {L("independent cycles","unabhängige Kreise")} · {(before ? L("Initial","Ausgangszustand") : study.Status)}</p>");
            Add($"<div class='scroll diagram'>{Graphics.Network(n, s, de,run.Status)}</div>");
            Add($"<p class='legend'>{L("Arrows indicate flow. Negative loss denotes a pressure gain.","Pfeile zeigen die Flussrichtung. Negative Verluste bedeuten Druckgewinn.")} <span>{L("Select a symbol for component details.","Symbol für Bauteildetails auswählen.")}</span></p></section>");
            if (!before) Issues(study.Diagnostics);
            Add($"<h2 class='newpage'>{L("Component schedule","Bauteilliste")}</h2>");
            Verdict();
            Table("ID", L("Flow path","Fließweg"), "L/h", L("Target L/h","Soll L/h"), "Δp · kPa", "m/s", "Re", L("Setting","Stufe"), L("In / out °C","Ein / aus °C"));
            foreach (var f in s.Links)
            {
                var e = n.Links.Single(v => v.Id == f.Id);
                var t = temps.GetValueOrDefault(f.Id);
                Row(f.Id, f.FlowM3S >= 0 ? $"{e.From} → {e.To}" : $"{e.To} → {e.From}",
                    (Math.Abs(f.FlowM3S) * 3.6e6).ToString("F2"), (f.TargetM3S * 3.6e6)?.ToString("F2"),
                    ((e is Pump ? f.DropPa : Math.Abs(f.DropPa)) / 1000).ToString("F3"),
                    f.VelocityMS is double v ? Math.Abs(v).ToString("F3") : null, f.Reynolds?.ToString("F0"),
                    f.Setting, t == null ? null : $"{t.InletK - 273.15:F2} / {t.OutletK - 273.15:F2}");
            }
            End();
            Add($"<details><summary>{L("Node pressures & residuals","Knotendrücke und Residuen")}</summary>");
            Table("ID", "z · m", "p · Pa", "Δṁ · kg/s");
            foreach (var v in s.Nodes) Row(v.Id, n.Nodes.Single(a => a.Id == v.Id).ElevationM.ToString("G5"),
                v.PressurePa.ToString("F3"), v.MassResidualKgS.ToString("G3"));
            End();
            Add($"</details><p>{s.Iterations} {L("iterations","Iterationen")} · {L("Loop residual","Kreisresiduum")} {s.MaxLoopResidualPa:G4} Pa · Δṁ {s.MaxMassResidualKgS:G4} kg/s · ΔQ {heat.EnergyResidualW:G4} W</p>");
            Issues(heat.Diagnostics);
            Add("</article>");
        }

        if (n.Links.OfType<Pipe>().Any(p => p.Geometry != null))
        {
            Header(L("Adopted centrelines","Übernommene Rohrlängen"));
            Table("ID",L("Drawing","Zeichnung"),"Layer",L("Source ID","Quell-ID"),"m");
            foreach (var p in n.Links.OfType<Pipe>().Where(p => p.Geometry != null))
                Row(p.Id,p.Geometry!.Drawing,p.Geometry.Layer,p.Geometry.SourceId,p.LengthM.ToString("F3"));
            End();
        }
        if (run.Original.AcceptedDiameterM is double chosen)
            Add($"<p>{L("Accepted bore","Gewählter Innendurchmesser")} · {chosen*1000:G5} mm · {run.DesignSha256}</p>");
        if (run.Design is { } design)
        {
            Header(L("Pipe & radiator study","Rohr- und Heizkörperauswahl"));
            Add($"<p>{L("Separate recalculations for","Separate Neuberechnungen für")} {Escape(string.Join(", ", run.Catalog!.SizePipes))} · {design.Status}</p>");
            Table("Ø mm", run.Catalog.Currency, L("Hydraulic W","Hydraulisch W"), "m/s", "Pa/m", L("Products","Produkte"), L("Assessment","Bewertung"));
            foreach (var a in design.Candidates)
                Row((a.DiameterM * 1000).ToString("G4"), a.PipeCost.ToString("F2"), a.PumpHydraulicW.ToString("F4"),
                    a.PeakVelocityMS.ToString("F3"), a.PeakGradientPaM.ToString("F1"),
                    string.Join(", ", a.Radiators.Select(r => $"{r.Emitter} / {r.Product ?? "—"}")),
                    design.ParetoDiametersM.Contains(a.DiameterM) ? "Pareto" : a.Rejections.Length == 0 ? "FEASIBLE" : string.Join(", ", a.Rejections));
            End();
        }
        if (run.Floor is { } floor)
        {
            Add($"<h2>{L("Floor panel study","Verlegestudie")}</h2>");
            Add($"<p>{Escape(run.Panel!.Room)} · {floor.Status} · {L("Independent panel, excluding leads and manifold. No installation release.","Separates Feld ohne Anbindung und Verteiler. Keine Verlegefreigabe.")}</p>");
            if (floor.Preview is { } preview)
            {
                Add($"<div class='panel'><div>{Graphics.Floor(run.Panel, preview)}</div><div><h3>{run.Panel.WidthM} × {run.Panel.HeightM} m</h3><p>{preview.LengthM:F2} m · {preview.SpacingM * 1000:F0} mm</p><p>{preview.FlowM3S * 3.6e6:F1} L/h · {preview.DropPa / 1000:F2} kPa</p><span class='downloads'><a href='panel.svg' download>SVG ↓</a> · <a href='panel.ifc' download>IFC ↓</a> · <a href='panel.dxf' download>DXF ↓</a></span></div></div>");
            }
            foreach (var reason in floor.Rejections) Add($"<p>{Escape(reason)}</p>");
        }
        if (run.Work is { } work)
        {
            Add($"<h2 class='work-start'>{L("Proposed work sequence","Vorgeschlagene Montagefolge")}</h2>");
            Add($"<p>{Escape(run.Plan!.Origin)} · {L("Design settings only","Nur Auslegungswerte")}</p>");
            Verdict();
            Table(L("Stage","Stufe"), "ID", L("Task","Aufgabe"), L("Requires","Voraussetzung"), L("Components","Bauteile"), "Status");
            foreach (var task in work.Items)
                Row(task.Stage.ToString(), task.Definition.Id, task.Definition.Title, string.Join(", ", task.Definition.Requires),
                    string.Join(", ", task.Calculated.Select(f => f.Id + (f.Setting == null ? "" : $" ({f.Setting})"))), task.Inspection.ToString());
            End();
            if (work.Unassigned.Length > 0) Add($"<p>⚠ {Escape(string.Join(", ", work.Unassigned))}</p>");
        }
        if (run.Inspection is { } inspection)
        {
            Header(L("Recorded vs calculated flow","Messwerte und Berechnung"));
            Add($"<p>{Escape(inspection.Input.Origin)} · {L("Tolerance","Toleranz")} {inspection.Input.Tolerance:P1} · {inspection.Status}</p>");
            Verdict();
            Table("ID", L("Design L/h","Berechnet L/h"), L("Recorded L/h","Erfasst L/h"),
                "Δ %", L("Design / recorded setting","Stufe Soll / Ist"), L("Review","Prüfen"));
            foreach (var item in inspection.Comparisons)
                Row(item.Measured.Component, (item.CalculatedM3S * 3.6e6).ToString("F1"),
                    (item.Measured.FlowM3S * 3.6e6).ToString("F1"), (item.RelativeError * 100).ToString("F2"),
                    $"{item.CalculatedSetting ?? "—"} / {item.Measured.Setting ?? "—"}",
                    !item.WithinTolerance || item.SettingMatches == false ? L("Deviation","Abweichung") : "—");
            End();
        }
        Add($"""
        <footer><b>LoopFORGE · {Escape(run.Version)}</b>
        <p>{L("Steady state · Uniform fluid properties · Control-limited withdrawals where curves are available · Only declared pipe losses · No compliance approval",
            "Stationär · Konstante Stoffwerte · Kennlinien soweit vorhanden · Nur hinterlegte Rohrwärmeverluste · Kein Normnachweis")}</p>
        <p>ρ {n.Fluid.DensityKgM3} kg/m³ · μ {n.Fluid.ViscosityPaS} Pa·s · cₚ {n.Fluid.HeatCapacityJKgK} J/(kg·K)</p>
        <code>Design · {run.DesignSha256}</code><br><code>Input · {run.InputSha256}</code></footer></main><script>{Resource("Report.js")}</script></body></html>
        """);
        return page.ToString();
    }
}
