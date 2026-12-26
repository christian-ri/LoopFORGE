using System.Globalization;
using System.Net;
using System.Text;
using LoopForge.Core;

namespace LoopForge.Application;

public static partial class ProcedureB
{
    static string Render(ProcedureBDraft d)
    {
        static string E(string? text)=>string.IsNullOrWhiteSpace(text)?"offen":WebUtility.HtmlEncode(text);
        static string N(double? value,int digits=2)=>value?.ToString("N"+digits,CultureInfo.GetCultureInfo("de-DE"))??"offen";
        static string Answer(bool? value)=>value switch {true=>"Ja",false=>"Nein",_=>"offen"};
        var h=new StringBuilder("""
            <!doctype html><html lang="de"><meta charset="utf-8"><title>Entwurf · Hydraulischer Abgleich</title>
            <style>
            body{font:15px/1.5 system-ui;color:#12324a;max-width:1120px;padding:2rem;margin:auto}
            strong{display:block;color:#9c390d;border-left:5px solid #ff8322;padding:.6rem 1rem;background:#fff2e4}
            h2,a{color:#006777}table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}
            td,th{padding:.5rem;text-align:right;border-bottom:1px solid #d5e0ea}th:first-child,td:first-child{text-align:left}
            th{background:#edf5f6}tr{break-inside:avoid}h2{break-after:avoid}
            @media print{body{padding:0;font-size:10pt}a{color:inherit}@page{margin:18mm;@top-center{content:"LoopFORGE · ENTWURF · Keine Bestätigung"}}}
            </style><body><strong>ENTWURF · Verfahren B · Kein Nachweis und keine Ausführungsfreigabe</strong>
            """);
        void Row(params string[] cells)=>h.Append("<tr><td>"+string.Join("</td><td>",cells)+"</td></tr>");
        void Table(params string[] labels)=>h.Append("<table><thead><tr><th>"+string.Join("</th><th>",labels)+"</th></tr></thead><tbody>");
        void End()=>h.Append("</tbody></table>");
        var f=d.Form;
        var variant=f.Form switch {ResidentialForm.IndividualMeasure=>"Einzelmaßnahme",ResidentialForm.NewEfficiencyHouse=>"Effizienzhaus · Neubau",
            ResidentialForm.RenovatedEfficiencyHouse=>"Effizienzhaus · Sanierung",_=>"Formular offen"};
        h.Append($"<h1>{E(d.Project)}</h1><p>{variant} · {E(d.Municipality)} · Außenluft {N(d.OutsideC,1)} °C</p>");
        h.Append($"<p>{d.Assumed} angenommen · {d.Sourced} mit Quelle · {d.Reviewed} geprüft · <a href='evidence.json'>Belege</a> · "+
            $"<a href='verfahren-b.json'>Daten</a> · <a href='{d.FormReference}'>VdZ-Original</a></p>");
        h.Append("<h2>Übertragungsdaten für den Fachbetrieb</h2>");
        Table("Angabe","Projektwert");
        Row("Antragsteller",E(f.Applicant));Row("Anschrift",E(f.Address));Row("Objekt",E(f.SiteAddress));Row("Fachbetrieb",E(f.Contractor));
        Row("Ausdehnungsgefäß geprüft",Answer(f.VesselChecked));Row("Fülldruck vor Ort [bar]",N(f.FillPressureBar));
        Row("Differenzdruckregler vorhanden",Answer(f.DifferentialController));Row("Reglerangaben",E(f.ControllerDetails));Row("Bemerkungen",E(f.Notes));
        End();
        if(d.Circuit is {} c)
        {
            h.Append($"<h2>{E(c.Level)} · gemeinsamer Pumpenkreis</h2>");
            if(c.HydraulicStatus!=Status.FEASIBLE || c.ThermalStatus!=Status.FEASIBLE)
                h.Append("<strong>Nur Diagnose · Betriebspunkt nicht bestätigt. Keine Werte übertragen.</strong>");
            Table("System","Vorlauf [°C]","Rücklauf [°C]","Soll [l/h]","Berechnet [l/h]","Δp Pumpe [kPa]","Förderhöhe [m]");
            Row(string.Join(" + ",new[]{c.TwoPipeRadiators?"Zweirohr":null,c.Underfloor?"FBH":null}.OfType<string>()),
                N(c.SupplyC),N(c.ReturnC),N(c.TargetLh),N(c.SolvedLh),N(c.PumpGainPa/1000),N(c.PumpHeadM,3));
            End();
            h.Append($"<p>PLANT-001 · H = Δp / (ρ · g) mit {N(c.DensityKgM3)} kg/m³ und 9,80665 m/s². "+
                $"Kritischer Pfad bei Sollstrom · {E(c.CriticalBranch)} · mindestens {N(c.MinimumPathPa/1000)} kPa ohne Regelreserve. "+
                (d.LengthSource=="Revit"?"Anbindelängen aus Revit.":"Anbindelängen aus der Projektplanung.")+"</p>");
        }
        else h.Append("<h2>Hydraulik offen</h2><p>Es liegt noch kein berechneter Pumpenkreis vor.</p>");
        h.Append("<h2>Raumweise Auslegung</h2>");
        Table("Geschoss · Raum","m²","°C","Heizlast [W]","Auslegungsziel [W]","Fehlleistung [W]","Externe Vorgabe");
        foreach(var r in d.Rooms)Row(E(r.Level)+" · "+E(r.Id)+" · "+E(r.Name),N(r.AreaM2),N(r.SetpointC,1),N(r.LoadW),N(r.EmitterTargetW),N(r.DeficitW),
            r.ExternalReference==null?"—":E(r.ExternalReference));
        End();
        if(d.Outlets.Length>0)
        {
            h.Append("<h2>Ventilvorschläge je Verbraucher</h2><p>Soll und berechnete Wasserleistung am Betriebspunkt. Fehlende Rückläufe oder Stufen sind offen. "+
                "Anschlussdruckverlust einschließlich Ventil, ohne gemeinsame Leitungen. Einstellungen am Gerät prüfen.</p>");
            Table("Raum · Verbraucher","Soll [W]","Berechnet [W]","Soll [l/h]","Vorher [l/h]","Danach [l/h]","RL [°C]","Zweig [kPa]","Ventil [kPa]","Stufe vorher → Vorschlag");
            foreach(var b in d.Outlets)Row(E(b.RoomId)+" · "+E(b.Id),N(b.DutyW),N(b.PredictedWaterW),N(b.TargetLh),N(b.BeforeLh),N(b.SolvedLh),
                N(b.ReturnC),N(b.BranchDropPa/1000),N(b.ValveDropPa/1000),E(b.BeforeSetting)+" → "+E(b.ProposedSetting));
            End();
        }
        h.Append("<h2>Offene Prüfungen</h2><ul>");
        foreach(var line in d.OpenItems)h.Append("<li>"+E(line)+"</li>");
        return h.Append("</ul><strong>ENTWURF · Keine Bestätigung eines durchgeführten hydraulischen Abgleichs</strong></body></html>").ToString();
    }
}
