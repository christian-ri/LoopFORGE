using System.Net;
using System.Text;
using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

public static partial class BuildingExport
{
    internal static string LoadBasis(FloorRoom room)
    {
        var inputs=room.LoadInputs;
        string air=inputs?.Air is {} a
            ? $"Außenluft {a.UnrecoveredM3H:G} + {a.BalancedM3H:G} m³/h bei {a.RecoveryPercent:G} % Rückgewinnung = {a.EffectiveM3H:G} m³/h effektiv"
            : $"Luftwechsel {room.AirChangesPerHour:G} 1/h";
        if(room.Above is {} above) air+=$" · Über Decke {above.TemperatureC:G} °C ({above.Reference})";
        if(room.Below is {} below) air+=$" · Unter Boden {below.TemperatureC:G} °C ({below.Reference})";
        var basis=air+" · "+RoomDefaults.Origin(room);
        if(RoomDefaults.Missing(room) is {Length:>0} missing)basis+=" · "+missing;
        if(inputs?.BridgeWK is double bridge)basis+=$" · Wärmebrücken {bridge:G} W/K";
        if(inputs?.PickupW is double pickup)basis+=$" · Aufheizung {pickup:G} W";
        return inputs==null?basis:basis+" · Ansatz "+inputs.Reference;
    }
    public static void WriteHeatLoad(BuildingHeatLoadResult study,string destination)
    {
        if(Directory.Exists(destination)||File.Exists(destination))
            throw new IOException("Bitte einen neuen Ausgabeordner wählen.");
        string staging=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        Directory.CreateDirectory(staging);
        try
        {
            ModelNotices.Local.Check(study.Input);
            var report=new
            {
                SchemaVersion=1,
                Method="steady-state-screening",
                study.RoomTargetsW,
                study.RoomsWithOpenAllowances,
                study.Balance,
                ModelEnvelope=study.Input.EnvelopeSource==null?null:ModelEnvelopeAnalysis.Analyze(study.Input),
                Storeys=study.Storeys.Select(level=>new {level.Id,level.Name,level.BaseM,level.Study.Rooms})
            };
            File.WriteAllBytes(Path.Combine(staging,"heating-load.json"),JsonSerializer.SerializeToUtf8Bytes(report,Engine.Json));
            File.WriteAllBytes(Path.Combine(staging,"building.lpfg"),JsonSerializer.SerializeToUtf8Bytes(study.Input,Engine.Json));
            File.WriteAllText(Path.Combine(staging,"report.html"),HeatLoadHtml(study),Encoding.UTF8);
            ProcedureB.Write(staging,study);
            LocalFiles.PublishDirectory(staging,destination);
        }
        finally { if(Directory.Exists(staging))Directory.Delete(staging,true); }
    }

    static string HeatLoadHtml(BuildingHeatLoadResult study)
    {
        string E(string value)=>WebUtility.HtmlEncode(value);
        var html=new StringBuilder("<!doctype html><html lang='de'><meta charset='utf-8'><title>LoopFORGE Heizlast</title>" +
            "<style>body{font:15px system-ui;margin:2rem;color:#15394a}table{border-collapse:collapse;width:100%}th,td{padding:7px;border-bottom:1px solid #ccd9df;text-align:right}th:first-child,td:first-child{text-align:left}section{break-inside:avoid}</style>");
        html.Append("<nav><a href='verfahren-b.html'>Verfahren B · Entwurf</a> · <a href='evidence.json'>Eingabebelege</a></nav>");
        html.Append($"<h1>{E(study.Input.Name)}</h1><p>Heizlastabschätzung · Summe der Raumziele {study.RoomTargetsW:N0} W · Keine Ausführungsfreigabe</p>");
        if(study.Input.Site is {} site)html.Append($"<p>{E(site.Municipality)} {E(site.PostalCode)} · {study.Input.OutsideC:N1} °C · {E(site.Reference)}" +
            (site.Local is {} local?$" · {E(local.Version)}":"")+(site.Assumed?" · vorläufig":"")+"</p>");
        if(study.RoomsWithOpenAllowances>0)
            html.Append($"<p>Räume mit offenen Angaben zu Wärmebrücken oder Aufheizung · {study.RoomsWithOpenAllowances}. Die interne Schätzung enthält nur eingetragene Werte.</p>");
        html.Append(study.Balance is {} balance
            ? $"<p>Interne Gebäudebilanz ohne externe Raumvorgaben · Transmission {balance.TransmissionW:N0} W · Luft {balance.AirW:N0} W · stationär {balance.SteadyW:N0} W · Aufheizung {balance.PickupW:N0} W · gesamt {balance.TotalW:N0} W</p>"
            : "<p>Gebäudebilanz offen · Raumhüllen prüfen</p>");
        foreach(var level in study.Storeys.Reverse())
        {
            html.Append($"<section><h2>{E(level.Name)} · {level.BaseM:N2} m</h2><table><thead><tr>");
            foreach(string header in new[]{"Raum","Luftseitige Wände","Öffnungen","Dach","Erdreich","Freier Boden","Nachbarräume","Unbeheizt inkl. Öffnungen","Luftwechsel","Wärmebrücken","Aufheizung","Schätzung","Auslegungswert","Quelle"})
                html.Append($"<th>{header}</th>");
            html.Append("</tr></thead><tbody>");
            foreach(var room in level.Study.Rooms)
            {
                var l=room.Loss;
                html.Append($"<tr><th>{E(room.Input.Name)}</th>");
                if (!room.EstimateAvailable)
                {
                    html.Append($"<td colspan='11'>Interne Schätzung entfällt</td><td>{room.DesignLoadW:N0} W</td>");
                }
                else foreach(double? watts in new double?[]{l.WallW,l.OpeningsW,l.RoofW,l.GroundW+l.SoilWallW,
                    l.ExposedFloorW,l.AdjacentW,l.UnheatedW,l.AirW,room.MissingBridge?null:l.BridgeW,
                    room.MissingPickup?null:l.PickupW,l.LoadW,room.DesignLoadW})
                    html.Append(watts.HasValue?$"<td>{watts:N0} W</td>":"<td>Offen</td>");
                html.Append($"<td>{E(room.Input.ExternalLoad?.Reference??"Interne Abschätzung")} {E(LoadBasis(room.Input))} {E(room.EnvelopeWarning??"")}</td></tr>");
            }
            html.Append("</tbody></table>");
            foreach(var wall in level.Study.Input.Plan?.Walls ?? [])
                if(wall.Unheated is {} space)
                    html.Append($"<p>{E(wall.RoomId)} · {E(wall.Id)} · Unbeheizter Nachbarraum {space.TemperatureC:G} °C · {E(space.Reference)}</p>");
            html.Append("</section>");
        }
        return html.Append("</html>").ToString();
    }
}
