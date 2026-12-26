using System.Security.Cryptography;
using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

public sealed record TemperatureRequest(TemperaturePair[] Candidates,HeatPumpMap? Plant=null)
{
    public bool ParallelStoreys {get;init;}
}
public sealed record TemperatureTrial(TemperaturePair Pair,bool Baseline,TemperatureDuty[] Storeys,
    ElectricDemand? Electricity,string? Problem)
{
    public bool Eligible=>Problem==null;
}
public sealed record TemperatureComparison(string ProjectRevision,string? MapRevision,string? MapReference,
    TemperatureTrial[] Trials,TemperaturePair? LowestSupply,TemperaturePair? LeastElectricity,
    TemperaturePair[] Pareto,string[] Limitations)
{
    public bool ParallelStoreys {get;init;}
    public string Method=>ParallelStoreys?"RAD-07/2-parallel":"RAD-07/1";
    public Status Approval=>Status.NOT_VERIFIED;
}

public static class TemperatureSearch
{
    // SYS-003..006. Keep the current pair in every comparison and never optimize one storey in isolation.
    public static TemperaturePair[] Range(TemperaturePair baseline,double minimumC,double stepK)
    {
        if(!double.IsFinite(minimumC) || !double.IsFinite(stepK) || stepK<=0 || minimumC>baseline.SupplyC ||
            minimumC-(baseline.SupplyC-baseline.ReturnC)<5 || !double.IsFinite(baseline.SupplyC) ||
            !double.IsFinite(baseline.ReturnC) || baseline.SupplyC<=baseline.ReturnC || baseline.SupplyC>60)
            throw new InvalidDataException("Untergrenze und positive Schrittweite prüfen. Rücklauf mindestens 5 °C.");
        var pairs=new List<TemperaturePair>();
        for(int i=0;baseline.SupplyC-i*stepK>=minimumC;i++)
        {
            if(i==32)throw new InvalidDataException("Maximal 32 Paare · Schrittweite erhöhen.");
            pairs.Add(new(baseline.SupplyC-i*stepK,baseline.ReturnC-i*stepK));
        }
        return [..pairs];
    }

    static string Digest<T>(T input)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input,Engine.Json)));
    static void Check(FloorBuilding p)
    {
        ModelSync.CheckGeometry(p);
        ModelNotices.Local.Check(p);
    }

    public static TemperatureComparison Compare(FloorBuilding project,TemperatureRequest request,
        CancellationToken token=default,IProgress<(int Done,int Total)>? progress=null)
    {
        Check(project);
        if(request.Candidates is not {Length:>0 and <=32} || request.Candidates.Any(x=>x==null ||
            !double.IsFinite(x.SupplyC) || !double.IsFinite(x.ReturnC)))
            throw new InvalidDataException("1 bis 32 Temperaturpaare angeben.");
        if(request.Plant!=null)TemperatureOperatingPoint.Validate(request.Plant,project.Fluid);
        var original=new TemperaturePair(project.FlowC,project.ReturnC);
        var pairs=request.Candidates.Prepend(original).Distinct().ToArray();
        var rows=new List<TemperatureTrial>();
        var notes=new List<string>{"Vorplanung · diskrete Betriebspunkte, keine Jahresarbeitszahl oder Freigabe."};
        if(request.Plant==null)notes.Add("Kein qualifiziertes Kennfeld · elektrische Leistung und Wärmepumpengrenzen offen.");
        if(project.Site?.Assumed==true)notes.Add("Auslegungstemperatur ist eine Annahme.");
        if(request.ParallelStoreys)
        {
            if(project.Layout is not {Levels.Length:>1})throw new InvalidDataException("Parallele Anlage erfordert mehrere Geschosse.");
            notes.Add("Eine Pumpe und ein Erzeuger · eigene Leitungen ab Anlage je Verteiler oder Direktanschluss. Keine gemeinsamen Steigleitungen.");
        }
        else if(project.Layout?.Levels.Length>1)notes.Add("Geschossnetze getrennt geprüft · gemeinsame Anlagenhydraulik offen.");
        foreach(var pair in pairs)
        {
            token.ThrowIfCancellationRequested();
            var duties=new List<TemperatureDuty>();
            ElectricDemand? demand=null;
            string? problem=null;
            string prefix="";
            try
            {
                if(pair.SupplyC>60 || pair.ReturnC<5 || pair.ReturnC>=pair.SupplyC)
                    throw new InvalidDataException("Erforderlich · 5 °C ≤ Rücklauf < Vorlauf ≤ 60 °C.");
                var test=project with {FlowC=pair.SupplyC,ReturnC=pair.ReturnC};
                var loads=BuildingCalculation.Calculate(test);
                if(loads.RoomsWithOpenAllowances>0)notes.Add("Offene Wärmebrücken oder Aufheizung in der Heizlast.");
                if(request.ParallelStoreys)
                {
                    prefix="Gesamtanlage · ";
                    var point=TemperatureOperatingPoint.Evaluate(BuildingDistribution.Parallel(loads,token));
                    duties.Add(point);
                    if(!point.Exhaustive)notes.Add("Lokale Ventilsuche · keine vollständige Prüfung aller Kombinationen.");
                }
                else foreach(var s in loads.Storeys)
                {
                    token.ThrowIfCancellationRequested();
                    prefix=s.Name+" · ";
                    var point=TemperatureOperatingPoint.Evaluate(BuildingCalculation.Design(loads,s.Id));
                    duties.Add(point);
                    if(!point.Exhaustive)notes.Add("Lokale Ventilsuche · keine vollständige Prüfung aller Kombinationen.");
                }
                prefix="";
                if(request.Plant!=null)
                {
                    if(duties.Count!=1)throw new InvalidDataException("Kennfeld benötigt ein gemeinsames Netz für alle Verbraucher.");
                    demand=TemperatureOperatingPoint.Power(request.Plant,project.Fluid,project.OutsideC,duties.Single());
                }
            }
            catch(Exception e) when(e is InvalidDataException or EngineeringException or ArgumentOutOfRangeException)
            {
                problem=prefix+e.Message;
            }
            rows.Add(new(pair,pair==original,[..duties],demand,problem));
            progress?.Report((rows.Count,pairs.Length));
        }
        token.ThrowIfCancellationRequested();
        Check(project);
        var ok=rows.Where(x=>x.Eligible).OrderBy(x=>x.Pair.SupplyC).ThenBy(x=>x.Electricity?.TotalW)
            .ThenBy(x=>x.Storeys.Sum(d=>d.PumpHydraulicW)).ThenBy(x=>x.Pair.ReturnC).ToArray();
        var efficient=ok.Where(x=>x.Electricity!=null).OrderBy(x=>x.Electricity!.TotalW).FirstOrDefault();
        double Power(TemperatureTrial x)=>x.Electricity?.TotalW??x.Storeys.Sum(d=>d.PumpHydraulicW);
        var front=ok.Where(x=>!ok.Any(y=>y.Pair.SupplyC<=x.Pair.SupplyC && Power(y)<=Power(x) &&
            (y.Pair.SupplyC<x.Pair.SupplyC || Power(y)<Power(x)))).Select(x=>x.Pair).ToArray();
        return new(Digest(project),request.Plant==null?null:Digest(request.Plant),request.Plant?.Reference,
            [..rows],ok.FirstOrDefault()?.Pair,efficient?.Pair,front,[..notes.Distinct()])
            {ParallelStoreys=request.ParallelStoreys};
    }

    public static FloorBuilding Select(FloorBuilding project,TemperatureComparison report,TemperaturePair pair)
    {
        Check(project);
        if(Digest(project)!=report.ProjectRevision || !report.Trials.Any(r=>r.Eligible && r.Pair==pair))
            throw new InvalidDataException("Projekt geändert oder Betriebspunkt ungeeignet. Neu vergleichen.");
        return project with {FlowC=pair.SupplyC,ReturnC=pair.ReturnC};
    }
}
