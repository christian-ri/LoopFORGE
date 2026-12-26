using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using LoopForge.Core;
using LoopForge.Exchange;

namespace LoopForge.Application;

public static partial class BuildingExport
{
    static Vertex At(Point p, double z = 0) => new(p.X,-p.Y,z);
    static string N(double n) => n.ToString("0.###",CultureInfo.InvariantCulture);
    static string Escape(string s) => System.Net.WebUtility.HtmlEncode(s);

    public static Vertex[] CoilPoints(FloorRun run)
    {
        var segments = run.Coil.Segments;
        var points = new List<Vertex> { At(segments[0].Start) };
        foreach (var s in segments)
        {
            if (s.RadiusM > 0)
            {
                double x = (s.Start.X+s.End.X)/2, y = (s.Start.Y+s.End.Y)/2;
                double start = Math.Atan2(s.Start.Y-y,s.Start.X-x);
                int chords = (int)Math.Ceiling(Math.PI / (2 * Math.Acos(1 - .0001/s.RadiusM)));
                for (int i=1;i<chords;i++)
                {
                    double angle = start + (s.Clockwise ? 1 : -1) * Math.PI * i / chords;
                    points.Add(new(x+s.RadiusM*Math.Cos(angle),-y-s.RadiusM*Math.Sin(angle)));
                }
            }
            points.Add(At(s.End));
        }
        return [.. points];
    }

    public static Drawing Geometry(BuildingFloorResult result)
    {
        var traces = new List<Trace>();
        static Vertex[] BoxLine(PlanBox b)=>[new(b.X,-b.Y),new(b.X+b.Width,-b.Y),new(b.X+b.Width,-b.Y-b.Height),
            new(b.X,-b.Y-b.Height),new(b.X,-b.Y)];
        if(result.Input.Plan is {} plan)
        {
            foreach(var wall in plan.Walls)
            {
                var category=plan.WallTypes.Single(t=>t.Id==wall.TypeId).Category.ToString().ToUpperInvariant();
                traces.Add(new(wall.Id,$"LF_WALL_{category}_{wall.TypeId}",[At(wall.Start),At(wall.End)]));
            }
            foreach(var opening in plan.Openings)
            {
                var wall=plan.Walls.Single(w=>w.Id==opening.WallId);
                traces.Add(new(opening.Id,$"LF_OPENINGS_{opening.Kind.ToString().ToUpperInvariant()}",
                    [At(BuildingGeometry.Along(wall,opening.OffsetM)),At(BuildingGeometry.Along(wall,opening.OffsetM+opening.WidthM))]));
            }
            foreach(var zone in plan.Zones)
                traces.Add(new(zone.Id,$"LF_ZONE_{zone.Kind.ToString().ToUpperInvariant()}",
                    zone.Contour is {} zoneLoop ? [..zoneLoop.Select(p=>At(p)),At(zoneLoop[0])] : BoxLine(zone.Area)));
        }
        foreach (var r in result.Rooms)
        {
            foreach(var (area,index) in r.UnroutedAreas.Select((area,index)=>(area,index)))
                traces.Add(new($"{r.Input.Id}-open-{index+1}","LF_UNROUTED",BoxLine(area)));
            if(r.Input.Contour is {} polygon)
                traces.Add(new($"{r.Input.Id}-room-1","LF_ROOMS",[..polygon.Select(p=>At(p)),At(polygon[0])]));
            else
            foreach (var part in r.Input.Outline.Select((box,i)=>(box,i)))
            {
                var (b,i) = part;
                traces.Add(new($"{r.Input.Id}-room-{i+1}","LF_ROOMS",
                    [new(b.X,-b.Y),new(b.X+b.Width,-b.Y),new(b.X+b.Width,-b.Y-b.Height),new(b.X,-b.Y-b.Height),new(b.X,-b.Y)]));
            }
            if(result.Input.Plan==null)
                foreach (var face in r.Input.Exterior.Where(f=>f.OpeningAreaM2>0).Select((face,i)=>(face,i)))
                    traces.Add(new($"{r.Input.Id}-opening-{face.i+1}","LF_OPENINGS",[At(face.face.Start),At(face.face.End)]));
            foreach (var loop in r.Runs)
            {
                double supplyZ = -result.Input.LeadDepthM;
                double returnZ = -result.Input.LeadDepthM;
                var coil = CoilPoints(loop);
                traces.Add(new(loop.Id+"-in","LF_SUPPLY_"+loop.Id,[.. loop.Supply.Select(p=>At(p,supplyZ)),coil[0]]));
                traces.Add(new(loop.Id+"-coil","LF_COIL_"+loop.Id,coil));
                traces.Add(new(loop.Id+"-out","LF_RETURN_"+loop.Id,[coil[^1],.. loop.Return.Reverse().Select(p=>At(p,returnZ))]));
            }
        }
        bool routed=result.Rooms.SelectMany(r=>r.Runs).Any(r=>r.CorridorRouted);
        return new(result.Input.Name,[..traces],[],[routed
            ?"Planar lane reservation. Review lead bend radii, vertical coordination and installation clearances."
            :"Study geometry in metres. Lead traces are conceptual."]);
    }

    public static void Write(BuildingFloorResult study, string destination,FloorBuilding? project=null)
    {
        if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Bitte einen neuen Ausgabeordner wählen.");
        string staging = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(staging);
        string PathFor(string name) => Path.Combine(staging,name);
        try
        {
            ModelNotices.Local.Check(project??study.Input);
            var drawing = Geometry(study);
            Engine.WriteNew(PathFor("building."+ProjectFormat.Extension),JsonSerializer.Serialize(project??study.Input,Engine.Json));
            Engine.WriteNew(PathFor("results.json"),JsonSerializer.Serialize(study,Engine.Json));
            if (drawing.Lines.Length > 0)
            {
                Engine.ExportDrawing(drawing,PathFor("plan.ifc"));
                Engine.ExportDrawing(drawing,PathFor("plan.dxf"));
                Engine.WriteNew(PathFor("plan.svg"),PlanSvg(study,drawing));
            }
            if (study.Network is {} graph)
            {
                Engine.WriteNew(PathFor("hydraulics.json"),JsonSerializer.Serialize(graph,Engine.Json));
                var analysis=new BuildingGraph(study);
                Engine.WriteNew(PathFor("hydraulics.svg"),new BuildingDiagram(analysis).Svg(analysis.After));
                Engine.WriteNew(PathFor("paths.json"),JsonSerializer.Serialize(new {
                    analysis.Budget,After=analysis.After.Details,Before=analysis.Before?.Details,
                    analysis.After.Delivery,analysis.After.DeliveryIssue,BeforeDelivery=analysis.Before?.Delivery,
                    BeforeDeliveryIssue=analysis.Before?.DeliveryIssue},Engine.Json));
                XNamespace ns = "http://graphml.graphdrawing.org/xmlns";
                var content = new XElement(ns+"graph",new XAttribute("edgedefault","directed"),
                    graph.Nodes.Select(n=>new XElement(ns+"node",new XAttribute("id",n.Id))),
                    graph.Links.Select(l=>new XElement(ns+"edge",new XAttribute("id",l.Id),new XAttribute("source",l.From),new XAttribute("target",l.To))));
                Engine.WriteNew(PathFor("hydraulics.graphml"),new XElement(ns+"graphml",content).ToString());
            }
            Engine.WriteNew(PathFor("report.html"),Report(study,drawing));
            ProcedureB.Write(staging,project??study.Input,study);
            LocalFiles.PublishDirectory(staging,destination);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging,true);
        }
    }

    static string PlanSvg(BuildingFloorResult result, Drawing drawing)
    {
        var points = drawing.Lines.SelectMany(t=>t.Points).ToArray();
        if (points.Length==0) return "";
        double x = points.Min(p=>p.X)-.25, top = -points.Max(p=>p.Y)-.25;
        double w = points.Max(p=>p.X)-x+.25, h = -points.Min(p=>p.Y)-top+.25;
        var svg = new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='{N(x)} {N(top)} {N(w)} {N(h)}' role='img' aria-label='Fußbodenheizung im Grundriss'>");
        foreach (var t in drawing.Lines)
        {
            var color = t.Layer switch {
                "LF_ROOMS"=>"#526477",
                "LF_UNROUTED"=>"#BD4A31",
                _ when t.Layer.StartsWith("LF_WALL",StringComparison.Ordinal)=>"#344B61",
                _ when t.Layer.StartsWith("LF_OPENINGS",StringComparison.Ordinal)=>"#007e87",
                _ when t.Layer.StartsWith("LF_ZONE",StringComparison.Ordinal)=>"#9AB7C4",
                _ when t.Layer.StartsWith("LF_RETURN",StringComparison.Ordinal)=>"#27759b",
                _ when t.Layer.StartsWith("LF_SUPPLY",StringComparison.Ordinal)=>"#ae562b",
                _=>"#bd5021"};
            string fill=t.Layer switch { "LF_ROOMS"=>"#f1f5f8","LF_UNROUTED"=>"#FBE0DB",_=>"none" };
            svg.Append($"<polyline fill='{fill}' stroke='{color}' stroke-width='.025' points='{string.Join(' ',t.Points.Select(p=>$"{N(p.X)},{N(-p.Y)}"))}'><title>{Escape(t.Id)}</title></polyline>");
        }
        foreach(var room in result.Rooms)
        {
            var p=room.Input.Outline.OrderByDescending(b=>b.Area).FirstOrDefault()?.Center??room.Input.Contour![0];
            string label=room.Input.Id;
            svg.Append($"<text x='{N(p.X)}' y='{N(p.Y)}' fill='#132a3c' font-size='.23' stroke='#fff' stroke-width='.055' paint-order='stroke' font-family='sans-serif' font-weight='700' text-anchor='middle'>{Escape(label)}</text>");
        }
        return svg.Append("</svg>").ToString();
    }

    static string Report(BuildingFloorResult s, Drawing drawing)
    {
        var html = new StringBuilder("""
            <!doctype html><html lang="de"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>LoopFORGE · Fußbodenplanung</title><style>
            body{font:15px system-ui;color:#122d41;max-width:1100px;margin:2.5rem auto;padding:0 1rem}
            h1,h2{line-height:1.15} p{max-width:78ch}svg{width:100%;max-height:650px}
            table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}th,td{text-align:left;padding:.6rem;border-bottom:1px solid #d4dfe8}
            .bad{color:#aa3d19} .frame{overflow:auto} small{color:#4d657b}meter{width:7rem}
            .graph svg{display:block;max-height:none;min-width:540px}
            @media print {body{margin:0}tr,svg{break-inside:avoid}}
            </style>
            """);
        html.Append("<nav><a href='verfahren-b.html'>Verfahren B · Entwurf</a> · <a href='evidence.json'>Eingabebelege</a></nav>");
        html.Append($"<h1>{Escape(s.Input.Name)}</h1><p>{Escape(s.Input.Origin)}</p><p><strong>Vorplanung mit Annahmen.</strong> " +
            "Heizlast als stationäre Abschätzung, sofern keine externe Auslegungsheizlast vorliegt. " +
            (s.Input.Plan?.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor)==true
                ?"Zuleitungszonen reservieren freie Leitungsachsen. Offene Flächen gehen nicht in die Leistung ein."
                :"Die Anbindungen sind schematisch und nutzen eine angenommene Tiefe.")+"</p>");
        html.Append($"<h2>Schnellübersicht · {BuildingCalculation.StatusLabel(s)}</h2><p>{s.Rooms.Sum(r=>r.AreaM2):N1} m² · {s.Rooms.Sum(r=>r.DesignLoadW):N0} W Heizlast · " +
            $"{s.Rooms.Sum(r=>r.Runs.Length)} Kreise · {s.Rooms.Sum(r=>r.Runs.Sum(c=>c.LengthM)):N1} m Rohr · " +
            $"{s.Rooms.Count(r=>r.CombinedReserveW<0)} Räume mit Unterdeckung</p>");
        html.Append("<div class='frame'><table><thead><tr><th>Raum</th><th>Soll °C</th><th>Heizlast W</th><th>Raumbedarf W</th><th>Kapazität W</th><th>Reserve W</th><th>Deckung</th><th>Kreise</th></tr></thead><tbody>");
        foreach (var r in s.Rooms)
        {
            double coverage=r.CoverageFraction??0;
            string bar=r.CoverageFraction==null?"–":$"<meter min='0' max='1' value='{N(Math.Min(1,coverage))}' aria-label='Deckung'></meter> {coverage:P0}";
            html.Append($"<tr><th><a href='#{Escape(r.Input.Id)}'>{Escape(r.Input.Name)}</a></th><td>{r.Input.SetpointC:N1}</td><td>{r.DesignLoadW:N0}</td><td>{r.RoomDemandW:N0}</td><td>{r.CombinedCapacityW:N0}</td>" +
                $"<td class='{(r.CombinedReserveW<0?"bad":"")}'>{r.CombinedReserveW:+0;-0;0}</td><td>{bar}</td><td>{r.Runs.Length}</td></tr>");
        }
        html.Append("</tbody></table></div><h2>Grundriss</h2>").Append(PlanSvg(s,drawing));
        html.Append("<p><small>Rot und Orange markieren Heizleitungen und Zuleitungen. Blaue Linien sind Rückleitungen. Biegeradien der Anbindungen, vertikale Lage und Verteileranschlüsse prüfen.</small></p>");
        if(s.DistributionStudy is {} study)
        {
            var solved=study.Balance.Result;
            html.Append($"<h2>Zweirohrnetz</h2><p>{Escape(study.Network.Origin)} · {(-solved.Links.Single(l=>l.Id=="pump").DropPa/1000):N2} kPa Differenzdruck. " +
                "<a href='hydraulics.graphml'>GraphML</a> · <a href='hydraulics.json'>Netzdaten</a></p>");
            html.Append($"<p>{Escape(BuildingCalculation.DistributionLabel(study))} · {study.Balance.Candidates} Varianten · "+
                $"max. Abweichung {study.Balance.Baseline?.MaxRelativeError.ToString("P2")??"–"} → {solved.MaxRelativeError:P2}. "+
                "Vorgegebene Wärmeentnahme · keine Messung oder Freigabe.</p>");
            var analysis=new BuildingGraph(s);
            if(analysis.After.Delivery is {} point)
            {
                html.Append($"<h3>Berechnete Abgabe am Betriebspunkt</h3><p>Erzeuger {point.HeatW:N2} W · Rücklauf {point.MixedReturnC:N2} °C</p>");
                foreach(var room in point.Rooms)
                    html.Append($"<p>{Escape(room.Id)} · {room.UsefulW:N2} W von {room.TargetW:N2} W · Fehlleistung {room.DeficitW:N2} W · Überschuss {room.SurplusW:N2} W</p>");
            }
            else html.Append($"<p>Abgabe offen · {Escape(analysis.After.DeliveryIssue!)}</p>");
            var critical=analysis.Budget.Critical;
            html.Append($"<p>Maßgebender Strang bei Soll · {Escape(critical.BranchId)} · {critical.RequiredPa/1000:N2} kPa "+
                $"mit größtem belegtem Kv, ohne zusätzliche Regelreserve. Pumpe bei Gesamt-Soll {analysis.Budget.PumpGainPa/1000:N2} kPa. "+
                "<a href='hydraulics.svg'>Schema</a> · <a href='paths.json'>Pfade und Rechenwege</a></p>");
            html.Append("<div class='frame graph'>").Append(new BuildingDiagram(analysis).Svg(analysis.After)).Append("</div>");
            foreach(var warning in study.Heat.Diagnostics)
                html.Append($"<p>{Escape(BuildingCalculation.HeatWarning(warning,study))}</p>");
            html.Append("<table><tr><th>Strang</th><th>Soll l/h</th><th>Vorher l/h</th><th>Nachher l/h</th><th>Ventil</th><th>Δp Ventil</th></tr>");
            foreach(var branch in TwoPipe.Branches(s))
            {
                var load=solved.Links.Single(x=>x.Id==branch.Id+"-load");
                var valve=solved.Links.Single(x=>x.Id==branch.Id+"-valve");
                var before=study.Balance.Baseline?.Links.Single(x=>x.Id==load.Id);
                html.Append($"<tr><td>{Escape(branch.Id)}</td><td>{load.TargetM3S*3600000:N1}</td><td>{(before?.FlowM3S*3600000)?.ToString("N1")??"–"}</td>"+
                    $"<td>{load.FlowM3S*3600000:N1}</td><td>{Escape(valve.Setting!)}</td><td>{valve.DropPa/1000:N2} kPa</td></tr>");
            }
            html.Append("</table>");
        }
        else if(s.DistributionIssue is {} issue)html.Append($"<p>Hydraulik offen · {Escape(issue)}</p>");
        html.Append("<h2>Raumdetails</h2>");
        foreach(var r in s.Rooms)
        {
            var l=r.Loss;
            html.Append($"<section id='{Escape(r.Input.Id)}'><h3>{Escape(r.Input.Name)} · {r.AreaM2:N1} m²</h3>" +
                (r.EstimateAvailable ? $"<p>Wand {l.WallW:N0} W · Fenster / Türen {l.OpeningsW:N0} W · Dach {l.RoofW:N0} W · " +
                $"Boden {l.GroundW:N0} W · Erdwand {l.SoilWallW:N0} W · Freier Boden {l.ExposedFloorW:N0} W · Unbeheizt inkl. Öffnungen {l.UnheatedW:N0} W · Nachbarräume {l.AdjacentW:N0} W · Luftwechsel {l.AirW:N0} W · Wärmebrücken {(r.MissingBridge?"offen":$"{l.BridgeW:N0} W")} · Aufheizung {(r.MissingPickup?"offen":$"{l.PickupW:N0} W")}</p><p>{Escape(LoadBasis(r.Input))}</p>" : "<p>Interne Schätzung entfällt</p>") +
                $"<p>{Escape(r.Input.Finish)} · Widerstand {r.Input.FinishM2KW:N3} m²K/W · {r.UnroutedM2:N1} m² vorgesehene Fläche ohne verlegbaren Kreis</p>");
            if(r.EnvelopeWarning is {} warning)
                html.Append($"<p class='bad'>Hülle unvollständig · {Escape(warning)}</p>");
            if(r.Input.ExternalLoad is {} load)
                html.Append($"<p>Externe Auslegungsheizlast {load.Watts:N0} W · {Escape(load.Reference)}</p>");
            if(s.DesignAttempted)
                html.Append($"<p>Bodenverlust angerechnet {r.FloorLossCreditW:N0} W · Korrektur von oben {r.IncomingAdjustmentW:N0} W · Raumbedarf {r.RoomDemandW:N0} W · Auslegungsziel {r.EmitterTargetW:N0} W · Zuschlag {r.Input.Heating?.ReserveFraction??0:P1} · Bodenziel {r.FloorTargetW:N0} W · Bodenleistung {r.AvailableW:N0} W · Heizkörperbeitrag {r.RadiatorContributionW:N0} W · Fehlleistung {r.DeficitW:N0} W</p>");
            if(r.HeatingResult is {} combined)
                html.Append($"<p>Bodenanteil {combined.FloorTargetW:N0} W · Boden angerechnet {combined.FloorCreditedW:N0} W · " +
                    $"Heizkörperbedarf {combined.RadiatorTargetW:N0} W · Heizkörper verfügbar {combined.RadiatorAvailableW?.ToString("N0")??"–"} W · " +
                    $"Fehlleistung {combined.UnmetW:N0} W · {Escape(combined.Issue??"")}</p>");
            foreach(var duty in r.HeatingResult?.Duties??[])
                html.Append($"<p>{duty.Count} × {Escape(duty.Model)} · Kapazität {duty.CapacityW?.ToString("N0")??"–"} W · Bedarf {duty.RequestedW?.ToString("N0")??"–"} W · Auslegung {duty.LoadW?.ToString("N0")??"–"} W · Überschuss {duty.ExcessW?.ToString("N1")??"–"} W · Rücklauf {duty.ReturnC?.ToString("N1")??"–"} °C · {Escape(duty.Issue??"")}</p>");
            if(r.Input.Exchange is {} exchange)
                html.Append($"<p>UFH-006 · {Escape(exchange.Source)} · Konvektion {exchange.ConvectionWM2K:G} W/(m² K) · ε {exchange.Emissivity:G} · Strahlung {exchange.RadiantK-273.15:N1} °C</p>");
            foreach(var gain in r.FromAbove)
                html.Append($"<p>UFH-003 · {Escape(gain.FromStorey)} / {Escape(gain.Circuit)} · {gain.AreaM2:N2} m² · {gain.DownwardW:N1} W statt {gain.ReplacedW:N1} W</p>");
            if(r.RoutingIssue!=null)
                html.Append(r.Input.SurfaceCharacteristics==null || r.Input.Exchange==null
                    ? "<p class='bad'>Systemkennlinie und Oberflächenwerte fehlen oder sind unvollständig.</p>"
                    : "<p class='bad'>Kennlinien, Verlegeabstände, Belagswiderstände, Temperaturen und Kreisgrenzen für unverlegte Teilflächen prüfen.</p>");
            html.Append("<div class='frame'><table><tr><th>Kreis</th><th>Abstand mm</th><th>Länge m</th><th>l/h</th><th>Rohrverlust kPa</th><th>Abgabe W</th><th>Nach unten W</th><th>Bodenmittel °C (Schätzung)</th><th>Leistungsmodell</th></tr>");
            foreach(var c in r.Runs)
            {
                string method = c.SurfaceCalculation is {} thermal
                    ? $"{Escape(thermal.Case.Input.Characteristic.Assembly)} · {Escape(thermal.Case.Input.Characteristic.Source)} · Rücklauf {thermal.Point.Water.ReturnK-273.15:N2} °C · ΔT log {thermal.Point.Water.ExcessK:N2} K · {(thermal.Case.Mode==SurfaceCircuitMode.TargetUsefulPower?"Raumbedarf":"Fester Rücklauf")} · UFH-005 / UFH-006"
                    : "Vereinfachte Abschätzung";
                html.Append($"<tr><th>{c.Id}</th><td>{c.Coil.SpacingM*1000:N0}</td><td>{c.LengthM:N1}</td><td>{c.DesignFlowM3S*3600000:N1}</td><td>{c.PipeDropPa/1000:N2}</td>" +
                    $"<td>{c.UsefulW:N0}</td><td>{c.DownW:N0}</td><td>{c.SurfaceC:N1}</td><td>{method}</td></tr>");
            }
            html.Append("</table></div></section>");
        }
        if(s.StoreyId is {} storey)
            html.Append($"<p>Auslegungsumfang · {Escape(s.Input.Layout?.Levels.Single(l=>l.Id==storey).Name??"Erdgeschoss")} · Geschossverteiler</p>");
        if(s.DownwardBoundary is {} boundary)
            html.Append($"<p>Unter der Heizfläche · {boundary.TemperatureC:N1} °C · R {boundary.ResistanceM2KW:N3} m²K/W · {Escape(boundary.Source)}</p>");
        var b=s.Input;
        if(b.Site is {} site)
        {
            string provenance=site.Assumed?"Vorläufiger Klimawert":"Manuell erfasster Klimawert";
            if(site.Local is {} local)
                provenance=$"Lokaler Schätzwert · {local.Version} · Jahresmittel {local.AnnualMeanC:N1} °C · Bezugshöhe {local.ReferenceAltitudeM:N0} m";
            if(site.Bwp is {} climate)
            {
                provenance=$"BWP-Abfrage {climate.RetrievedAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC";
                if(climate.AnnualMeanC is double mean)provenance+=$" · Jahresmittel {mean:N1} °C";
                if(climate.ReferenceAltitudeM is double altitude)provenance+=$" · Bezugshöhe {altitude:N0} m";
            }
            html.Append($"<p>{Escape(site.Municipality)} {Escape(site.PostalCode)} · {Escape(site.Country)} · {Escape(site.Reference)} · {Escape(provenance)}</p>");
        }
        html.Append($"<h2>Ansätze</h2><p>Außen {b.OutsideC:N1} °C · Erdreich {b.GroundC:N0} °C · Wasser {b.FlowC:N0}/{b.ReturnC:N0} °C · Fenster / Türen U {b.OpeningUw:N2} W/(m²K)</p>");
        foreach(var a in new[]{b.Wall,b.Roof,b.Ground})
            html.Append($"<p>{Escape(a.Name)} · R {a.Resistance:N3} m²K/W · U {1/a.Resistance:N3} W/(m²K) · {Escape(string.Join(", ",a.Layers.Select(l=>$"{l.Name} {l.ThicknessM*100:N1} cm")))}.</p>");
        return html.ToString();
    }
}
