using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task EditDistribution()
        {
            if(result?.DesignAttempted!=true)await Calculate(true);
            if(result is not {DesignAttempted:true} design)return;
            var branches=TwoPipe.Branches(design);
            var p=model.Distribution;
            var fields=Stack(10,Note("Ein Temperaturniveau für alle Verbraucher. Kennlinien und Gültigkeit am Betriebspunkt prüfen. Das Anlagenprofil gilt für das Projekt, die Längen nur für "+ActiveLevel.Name+"."));
            var evidence=Entry(fields,"Datenquelle und Revisionsstand",p?.Evidence);
            Func<double> Number(string label,double? old)
            {
                var field=Entry(fields,label,old?.ToString("R"));
                return ()=>ParseNumber(field.Text,label);
            }
            fields.Children.Add(T("Pumpe und Erzeuger",16,Ink,true));
            var head=Number("Pumpendruck bei Nullförderung · Pa",p?.ShutoffPa);
            var curve=Number("Quadratischer Druckabfall der Pumpe · Pa·s²/m⁶",p?.PumpCurvePaS2M6);
            var resistance=Number("Erzeugerwiderstand · Pa·s²/m⁶",p?.SourceResistancePaS2M6);
            var capacity=Number("Verfügbare Erzeugerleistung · W",p?.CapacityW);
            fields.Children.Add(T("Verteilung",16,Ink,true));
            var bore=Number("Innendurchmesser Zuleitungen und HK · mm",p?.FeedBoreM*1000);
            var rough=Number("Rohrrauheit · mm",p?.FeedRoughnessM*1000);
            var local=Number("Einzelverluste ζ je Zuleitung ohne Verteiler",p?.FeedLocalK);
            bool header=branches.Any(b=>b.Header!=null);
            bool floor=branches.Any(b=>b.Circuit!=null);
            bool radiators=branches.Any(b=>b.Radiator!=null);
            var manifold=header?Number("Zusätzliches ζ je Verteilerbalken",p?.HeaderLocalK):null;
            var port=floor?Number("FBH-Anschlusswiderstand je Kreis · Pa·s²/m⁶",p?.FloorPortResistancePaS2M6):null;
            fields.Children.Add(T("Ventilabgleich",16,Ink,true));
            var tolerance=Number("Zulässige Abweichung vom Sollvolumenstrom · %",p?.Tolerance*100);
            fields.Children.Add(Note("Je Stufe Name=Kv in m³/h, getrennt durch Semikolon. Die erste Stufe ist der Ausgangszustand."));
            Func<Setting[]> Settings(string label,Setting[]? old)
            {
                var field=Entry(fields,label,string.Join("; ",(old??[]).Select(s=>s.Name+"="+s.KvM3H.ToString("R"))));
                return ()=>(field.Text??"").Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                    .Select(entry=>{
                        var pair=entry.Split('=',StringSplitOptions.TrimEntries);
                        if(pair.Length!=2)throw new InvalidDataException(label+" · Name=Kv je Stufe angeben.");
                        return new Setting(pair[0],ParseNumber(pair[1],label));
                    }).ToArray();
            }
            var hk=radiators?Settings("Heizkörper",p?.RadiatorSettings):null;
            var fbh=floor?Settings("Fußbodenheizung",p?.FloorSettings):null;
            fields.Children.Add(T("Vor- und Rücklauf · "+ActiveLevel.Name,16,Ink,true));
            if(floor)fields.Children.Add(Note("Die Anbindungen der Fußbodenkreise sind bereits in der Verlegung enthalten. Nur die gemeinsamen Leitungen bis zum Verteiler ergänzen."));
            var leads=new List<Func<StoreyLead>>();
            foreach(string id in BuildingDistribution.ManualKeys(branches))
            {
                string label=id switch {"FBH"=>"FBH-Verteiler","HK"=>"Heizkörperverteiler",_=>id};
                var prior=model.DistributionLeads?.FirstOrDefault(l=>l.StoreyId==levelId && l.Id==id);
                var left=Stack(0);
                var right=Stack(0);
                var flow=Entry(left,"Vorlauf · m",prior?.SupplyM.ToString("R"));
                var ret=Entry(right,"Rücklauf · m",prior?.ReturnM.ToString("R"));
                fields.Children.Add(Stack(4,T(label,14,Ink,true),GridOf("*,10,*",left,new Border(),right)));
                leads.Add(()=>new(levelId,id,ParseNumber(flow.Text,label),ParseNumber(ret.Text,label)));
            }
            if(await Form("Anlage und Anbindungen",fields,()=>{
                var profile=new DistributionProfile(evidence.Text?.Trim()??"",head(),curve(),resistance(),capacity(),
                    tolerance()/100,bore()/1000,rough()/1000,local(),manifold?.Invoke()??p?.HeaderLocalK??0,
                    port?.Invoke()??p?.FloorPortResistancePaS2M6??0,hk?.Invoke()??p?.RadiatorSettings??[],fbh?.Invoke()??p?.FloorSettings??[]);
                var updated=model with {Distribution=profile,DistributionLeads=[
                    ..(model.DistributionLeads??[]).Where(x=>x.StoreyId!=levelId),..leads.Select(read=>read())]};
                BuildingDistribution.Compile(design with {Input=updated});
                Change(updated);
                return Task.FromResult(true);
            },"Übernehmen und abgleichen"))await Calculate(true);
        }

        Control DistributionActions()
        {
            var buttons=new WrapPanel();
            void Action(string title,Func<Task> run,bool primary=false)
            {
                var action=StudioAction(title,()=>_=Try(run),primary);
                action.Margin=new Thickness(0,0,8,4);
                buttons.Children.Add(action);
            }
            Action("Anlage und Längen",EditDistribution,model.Distribution==null);
            Action("Netz abgleichen",()=>Calculate(true),model.Distribution!=null);
            if(project.Layout?.Levels.Length>1)Action("Gemeinsame Anlage prüfen",CheckParallelPlant);
            if(model.Distribution!=null)Action("Steigleitungen und Teillast",CheckPlantDuty);
            return buttons;
        }

        Control BalanceSchedule()
        {
            if(result?.DistributionStudy is not {} study)
                return Box(Stack(9,TitleFor("Zweirohrnetz"),Note(result?.DistributionIssue??
                    "Zuerst Heizflächen auslegen. Anschließend die Anlage und Anbindungen für dieses Geschoss erfassen."),DistributionActions()));
            var solution=study.Balance.Result;
            var pump=solution.Links.Single(l=>l.Id=="pump");
            var list=Stack(10,DistributionActions(),Note(study.Network.Origin),
                Note(BuildingCalculation.DistributionLabel(study),
                    study.Balance.Status==Status.FEASIBLE && study.Heat.Status==Status.FEASIBLE?Blue:"#945017"),
                GridOf("*,10,*",Metric("Pumpenbetriebspunkt",$"{pump.FlowM3S*3600000:N1} l/h",$"{-pump.DropPa/1000:N2} kPa"),new Border(),
                    Metric("Max. Zielabweichung",solution.MaxRelativeError.ToString("P2"),$"Vorher {study.Balance.Baseline?.MaxRelativeError.ToString("P2")??"–"} · {study.Balance.Candidates} Varianten")));
            foreach(var issue in study.Heat.Diagnostics)
                list.Children.Add(Note(BuildingCalculation.HeatWarning(issue,study),"#945017"));
            if(result.Rooms.Any(r=>r.UnroutedM2>0 || r.DeficitW>0))
                list.Children.Add(Note("Auslegung unvollständig · Abgleich umfasst nur die berechneten Verbraucher.","#945017"));
            var rows=Stack(4);
            const string widths="1.55*,*,*,*,*,*";
            rows.Children.Add(GridOf(widths,new[]{"Strang","Soll l/h","Vorher","Nachher","Stufe","Δp Ventil"}.Select(x=>(Control)T(x,12,Muted,true)).ToArray()));
            foreach(var branch in TwoPipe.Branches(result))
            {
                var load=solution.Links.Single(x=>x.Id==branch.Id+"-load");
                var before=study.Balance.Baseline?.Links.Single(x=>x.Id==load.Id);
                var valve=solution.Links.Single(x=>x.Id==branch.Id+"-valve");
                var old=study.Balance.Baseline?.Links.Single(x=>x.Id==valve.Id);
                string color=Math.Abs(load.RelativeError??0)>study.Network.TargetTolerance?"#A53E20":Blue;
                var cell=ButtonFor("",()=>{view=RoomView;Select(branch.RoomId);});
                cell.HorizontalAlignment=cell.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                cell.Padding=new(0,8);
                cell.BorderThickness=new(0,0,0,1);
                cell.Content=GridOf(widths,T(branch.Id,13,Ink,true),T($"{load.TargetM3S*3600000:N1}",13),
                    T((before?.FlowM3S*3600000)?.ToString("N1")??"–",13),T($"{load.FlowM3S*3600000:N1}",13,color,true),
                    T($"{old?.Setting??"–"} → {valve.Setting}",12),T($"{valve.DropPa/1000:N2} kPa",12));
                ToolTip.SetTip(cell,$"{branch.Id} · {load.RelativeError:P2} vom Soll · Raum öffnen");
                rows.Children.Add(cell);
            }
            list.Children.Add(Box(rows,pad:12));
            list.Children.Add(Note($"Toleranz {study.Network.TargetTolerance:P2} · Einstellvorschläge für vorgegebene Entnahmen. Keine Messung oder Freigabe."));
            return list;
        }
    }
}
