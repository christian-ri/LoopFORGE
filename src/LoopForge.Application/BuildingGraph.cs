using LoopForge.Core;

namespace LoopForge.Application;

public sealed record GraphEvidence(string Id,string Title,string Value,string Rules,string Formula,string[] Inputs);
public sealed record GraphState(Solution Solution,HeatBalance Heat,Dictionary<string,GraphEvidence> Details)
{
    public TemperatureDuty? Delivery {get;init;}
    public string? DeliveryIssue {get;init;}
}

// VIS-07. The same solved network and IDs back every presentation, including the report.
public sealed class BuildingGraph
{
    public BuildingFloorResult Design {get;}
    public DistributionResult Study {get;}
    public Network Network=>Study.Network;
    public DistributionPaths Budget {get;}
    public GraphState After {get;}
    public GraphState? Before {get;}
    public BuildingGraph(BuildingFloorResult design)
    {
        Design=design;
        Study=design.DistributionStudy??throw new InvalidDataException("Zweirohrnetz fehlt.");
        Budget=DistributionPaths.Analyze(design);
        After=Describe(Study.Balance.Result,Study.Heat);
        if(Study.Balance.Baseline is {} initial)
            Before=Describe(initial,BuildingDistribution.CheckReceivers(design,Thermal.Evaluate(Network,initial)));
    }

    GraphState Describe(Solution solution,HeatBalance heat)
    {
        var n=Network;
        TemperatureDuty? delivery=null;
        string? issue=null;
        try
        {
            var resolved=TemperatureOperatingPoint.Resolve(Design,solution);
            delivery=resolved.Duty;
            heat=resolved.Heat;
        }
        catch(Exception e) when(e is InvalidDataException or EngineeringException or ArgumentOutOfRangeException)
        {issue=e.Message;}
        var evidence=new Dictionary<string,GraphEvidence>(StringComparer.Ordinal);
        var flows=solution.Links.ToDictionary(x=>x.Id);
        var temperatures=heat.Links.ToDictionary(x=>x.Id);
        var pressures=solution.Nodes.ToDictionary(x=>x.Id,x=>x.PressurePa);
        var budget=Budget.Segments.ToDictionary(x=>x.Id);
        var rho=n.Fluid.DensityKgM3;
        var cp=n.Fluid.HeatCapacityJKgK;
        foreach(var node in solution.Nodes)
        {
            var incident=n.Links.Where(x=>x.From==node.Id||x.To==node.Id).ToArray();
            var incoming=incident.Where(x=>x.To==node.Id).ToArray();
            var prior=incoming[0];
            var inputs=new List<string>{
                $"Druckbezug {n.ReferenceNode} · 0 Pa",
                $"{prior.From} · {pressures[prior.From]:G7} Pa − Δp {flows[prior.Id].DropPa:G7} Pa",
                $"ρ {rho:G7} kg/m³ · gleiche Bezugshöhe","Massenrest "+node.MassResidualKgS.ToString("G5")+" kg/s"};
            foreach(var e in incident)
            {
                string arrow=e.To==node.Id?"→":"←";
                string temperature=e.To==node.Id && temperatures.TryGetValue(e.Id,out var t)?$" · {t.OutletK-273.15:N2} °C":"";
                inputs.Add($"{arrow} {e.Id} · {flows[e.Id].FlowM3S*3600000:N2} l/h{temperature}");
            }
            string mixed=temperatures.TryGetValue(incident.First(e=>e.From==node.Id).Id,out var output)
                ?$" · {output.InletK-273.15:N2} °C":"";
            evidence.Add(node.Id,new(node.Id,"Knoten",$"{node.PressurePa/1000:N3} kPa{mixed}",
                "HYD-001 · HYD-008 · THM-004","p₂ = p₁ − Δp   ·   Σ ṁ ein = Σ ṁ aus\nT = Σ(ṁᵢ Tᵢ) / Σ ṁᵢ",[..inputs]));
        }
        foreach(var e in n.Links)
        {
            var f=flows[e.Id];
            var segment=budget[e.Id];
            var inputs=new List<string>{
                $"{e.From} → {e.To}",$"Q {f.FlowM3S:G7} m³/s · ρ {rho:G7} kg/m³",
                $"Soll {segment.FlowM3S*3600000:N2} l/h · Δp bei Soll {segment.DropPa/1000:N3} kPa"};
            string title,rules,formula;
            switch(e)
            {
                case Pipe p:
                    title=e.Id.EndsWith("-coil",StringComparison.Ordinal)?"Heizschleife":"Rohr";
                    rules="HYD-002 · HYD-003 · HYD-004 · HYD-005";
                    formula="Δp = (f L/D + Σζ) ρ v |v| / 2\nv = 4Q / (π D²)   ·   Re = ρ |v| D / μ";
                    inputs.AddRange([$"L {p.LengthM:G6} m · D {p.DiameterM*1000:G6} mm",
                        $"Rauheit {p.RoughnessM*1000:G6} mm · Σζ {p.LocalK:G6}",
                        $"μ {n.Fluid.ViscosityPaS:G6} Pa·s · v {f.VelocityMS:G5} m/s",
                        $"Re {f.Reynolds:N0} · f {f.DarcyFactor:G6}"]);
                    break;
                case Valve v:
                    title="Ventil";rules="HYD-006 · HYD-010";
                    formula="Δp = 10⁵ (ρ/1000) (3600/Kv)² Q |Q|";
                    inputs.Add($"Stufe {f.Setting} · Kv {v.Settings.Single(x=>x.Name==f.Setting).KvM3H:G6} m³/h");
                    inputs.Add($"Druckbedarf bei Soll mit größtem Kv · Stufe {segment.Setting}");
                    break;
                case Pump p:
                    title="Pumpe";rules="PLANT-001 · HYD-008";
                    formula="Δp = a Q |Q| − p₀ n²";
                    inputs.AddRange([$"p₀ {p.ShutoffPa:G7} Pa · n {p.Speed:G6}",$"a {p.CurvePaS2M6:G6} Pa·s²/m⁶","Negatives Δp bedeutet Druckgewinn."]);
                    break;
                case Source s:
                    title="Erzeuger";rules="PLANT-004 · HYD-005 · THM-001";
                    formula="Δp = R Q |Q|   ·   Φ = ρ Q cp (Tₐ − Tₑ)";
                    inputs.AddRange([$"R {s.ResistancePaS2M6:G6} Pa·s²/m⁶",$"Kapazität {s.CapacityW:N0} W · Vorlauf {s.SupplyK-273.15:N1} °C"]);
                    break;
                case Emitter load:
                    bool floor=n.Links.Any(x=>x.Id==load.Id[..^5]+"-coil");
                    title=floor?"Fußbodenkreis":"Heizkörper";
                    rules="HYD-005 · THM-002 · THM-003 · "+(floor?"UFH-009":"RAD-003");
                    formula="Δp = R Q |Q|   ·   Qₛ = Φ / (ρ cp ΔTₛ)\nTₐ = Tₑ − Φ / (ρ Q cp)";
                    inputs.AddRange([$"R {load.ResistancePaS2M6:G6} Pa·s²/m⁶",$"Sollentnahme {load.Design!.LoadW:N2} W · Sollspreizung {load.Design.DeltaK:N2} K",
                        $"Abweichung {f.RelativeError:P2}"]);
                    string roomId=Budget.Paths.Single(path=>path.BranchId+"-load"==load.Id).RoomId;
                    var room=delivery?.Rooms.Single(x=>x.Id==roomId);
                    if(room!=null)
                        inputs.Add($"Raum {room.Id} · {room.UsefulW:N2} W von {room.TargetW:N2} W · Deckung {room.Coverage?.ToString("P2")??"–"}");
                    break;
                default:throw new InvalidDataException("Unbekanntes Zweirohrbauteil.");
            }
            if(temperatures.TryGetValue(e.Id,out var temp))
            {
                inputs.Add($"Ein / Aus {(temp.InletK-273.15):N2} / {(temp.OutletK-273.15):N2} °C");
                inputs.Add($"An Wasser {temp.HeatAddedW:+0.00;-0.00;0} W · cp {cp:G6} J/(kg·K)");
            }
            inputs.Add(issue==null?"Wärmeabgabe am berechneten Durchfluss":"Vorgegebene Entnahme · "+issue);
            evidence.Add(e.Id,new(e.Id,title,$"{f.FlowM3S*3600000:N2} l/h · {f.DropPa/1000:N3} kPa",rules,formula,[..inputs]));
        }
        return new(solution,heat,evidence){Delivery=delivery,DeliveryIssue=issue};
    }
}
