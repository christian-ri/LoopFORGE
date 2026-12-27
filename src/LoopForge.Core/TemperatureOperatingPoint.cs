namespace LoopForge.Core;

public sealed record TemperaturePair(double SupplyC,double ReturnC);
public sealed record HeatPumpBand(double OutsideC,double SupplyC,double MinReturnC,double MaxReturnC,
    double MinHeatW,double MaxHeatW,double MinFlowM3S,double MaxFlowM3S,double MinHeadPa,double MaxHeadPa,
    double Cop,double CirculatorEfficiency);
public sealed record HeatPumpMap(string Reference,string Reviewer,string Control,Fluid Fluid,bool UseAuthorized,
    bool IncludesDefrostAndAuxiliaries,bool ExcludesCirculator,HeatPumpBand[] Bands);
public sealed record ElectricDemand(double GeneratorW,double CirculatorW,int Band)
{
    public double TotalW=>GeneratorW+CirculatorW;
}
public sealed record RoomDelivery(string Id,double TargetW,double UsefulW)
{
    public double DeficitW=>Math.Max(0,TargetW-UsefulW);
    public bool UnderTarget=>DeficitW>TemperatureOperatingPoint.ClosureW;
    public double SurplusW=>Math.Max(0,UsefulW-TargetW);
    public double? Coverage=>TargetW>0?UsefulW/TargetW:null;
}

public sealed record OperatingDelivery(TemperatureDuty Duty,HeatBalance Heat);
public sealed record TemperatureDuty(string Level,double SupplyC,double MixedReturnC,double HeatW,double FlowM3S,
    double PumpGainPa,double ResidualW,double FlowError,bool Exhaustive,RoomDelivery[] Rooms)
{
    public double PumpHydraulicW=>PumpGainPa*FlowM3S;
    public double ExcessW=>Rooms.Sum(r=>Math.Max(0,r.UsefulW-r.TargetW));
}

// RAD-07. User-qualified design-point cells for one air-to-water plant. Never interpolate.
public static class TemperatureOperatingPoint
{
    internal const double ClosureW=1e-5; // THM-001, same absolute energy closure as Thermal.Evaluate.
    public static void Validate(HeatPumpMap map,Fluid fluid)
    {
        if(string.IsNullOrWhiteSpace(map.Reference) || string.IsNullOrWhiteSpace(map.Reviewer) ||
            string.IsNullOrWhiteSpace(map.Control) || !map.UseAuthorized || !map.IncludesDefrostAndAuxiliaries ||
            !map.ExcludesCirculator || map.Fluid!=fluid || map.Bands is not {Length:>0})
            throw new InvalidDataException("Kennfeld · Freigabe, Quelle, Prüfer, Fluid, Regelung und elektrische Bilanzgrenzen prüfen.");
        foreach(var b in map.Bands)
            if(b==null || !new[]{b.OutsideC,b.SupplyC,b.MinReturnC,b.MaxReturnC,b.MinHeatW,b.MaxHeatW,b.MinFlowM3S,
                b.MaxFlowM3S,b.MinHeadPa,b.MaxHeadPa,b.Cop,b.CirculatorEfficiency}.All(double.IsFinite) ||
                b.MinReturnC<=-273.15 || b.OutsideC<=-273.15 || b.MaxReturnC>=b.SupplyC || b.MinReturnC>b.MaxReturnC ||
                b.MinHeatW<0 || b.MaxHeatW<=0 || b.MinHeatW>b.MaxHeatW || b.MinFlowM3S<0 ||
                b.MaxFlowM3S<=0 || b.MinFlowM3S>b.MaxFlowM3S || b.MinHeadPa<0 || b.MaxHeadPa<=0 ||
                b.MinHeadPa>b.MaxHeadPa || b.Cop<=0 || b.CirculatorEfficiency is <=0 or >1)
                throw new InvalidDataException("Kennfeld · ungültige Grenzen, Leistungszahl oder Pumpenwirkungsgrad.");
    }

    // PLANT-001/002/004. Source COP includes all auxiliaries except the separately metered circulator.
    public static ElectricDemand Power(HeatPumpMap map,Fluid fluid,double outsideC,TemperatureDuty duty)
    {
        Validate(map,fluid);
        var cells=map.Bands.Where(b=>b.OutsideC==outsideC && b.SupplyC==duty.SupplyC &&
            b.MinReturnC<=duty.MixedReturnC && duty.MixedReturnC<=b.MaxReturnC &&
            b.MinHeatW<=duty.HeatW && duty.HeatW<=b.MaxHeatW &&
            b.MinFlowM3S<=duty.FlowM3S && duty.FlowM3S<=b.MaxFlowM3S &&
            b.MinHeadPa<=duty.PumpGainPa && duty.PumpGainPa<=b.MaxHeadPa).ToArray();
        if(cells.Length!=1)
            throw new InvalidDataException(cells.Length==0?
                $"Kein Kennfeldtreffer · außen {outsideC:G} °C, VL/RL {duty.SupplyC:G}/{duty.MixedReturnC:N2} °C, {duty.HeatW:N1} W, {duty.FlowM3S*3600000:N1} l/h, {duty.PumpGainPa:N0} Pa.":
                "Kennfeldbereiche überschneiden sich am Betriebspunkt.");
        var cell=cells[0];
        var demand=new ElectricDemand(duty.HeatW/cell.Cop,duty.PumpHydraulicW/cell.CirculatorEfficiency,
            Array.IndexOf(map.Bands,cell));
        if(!Validation.Positive(demand.GeneratorW) || !Validation.Positive(demand.CirculatorW) ||
            !double.IsFinite(demand.TotalW))throw new InvalidDataException("Elektrischer Betriebspunkt ungültig.");
        return demand;
    }

    // THM-001..004, RAD-001..003, UFH-006/009. The two-pipe network has fixed fluid properties,
    // a common inlet and temperature-independent losses. Re-evaluate each receiver at its solved flow.
    public static TemperatureDuty Evaluate(BuildingFloorResult design)=>CheckedDelivery(design).Duty;

    // BIM-13, EVD-02. Use the same operating point for the comparison, the parameter
    // preview and the worksheet. A feasible imposed-duty solution alone cannot pass.
    public static OperatingDelivery CheckedDelivery(BuildingFloorResult design)
    {
        var p=design.Input;
        foreach(var room in design.Rooms)
        {
            if(room.EnvelopeWarning!=null && room.Input.ExternalLoad==null)
                throw new InvalidDataException(room.Input.Name+" · Hülle unvollständig.");
            if(room.UnroutedM2>0 || room.Runs.Any(r=>!r.CorridorRouted))
                throw new InvalidDataException(room.Input.Name+" · Verlegung oder Anbindung unvollständig.");
            if(room.HeatingResult?.Duties.FirstOrDefault(x=>x.CapacityW==null) is {} missing)
                throw new InvalidDataException(room.Input.Name+" · "+missing.Issue);
            if(room.DeficitW>ClosureW)
                throw new InvalidDataException($"{room.Input.Name} · {room.DeficitW:N2} W Auslegungsleistung fehlen.");
        }
        var solved=design.DistributionStudy??throw new InvalidDataException(design.DistributionIssue??"Netz fehlt.");
        var result=solved.Balance.Result;
        if(solved.Balance.Status!=Status.FEASIBLE || solved.Heat.Status!=Status.FEASIBLE)
            throw new InvalidDataException($"Abgleich {result.MaxRelativeError:P2} Abweichung · Ziel {p.Distribution!.Tolerance:P2} · Wärmebilanz {solved.Heat.Status}.");
        var point=Resolve(design,result);
        foreach(var r in point.Duty.Rooms)
            if(r.UnderTarget)
                throw new InvalidDataException($"{r.Id} · Am Betriebspunkt fehlen {r.DeficitW:G5} W.");
        return point;
    }

    // VIS-07. Show predicted delivery even when coverage fails. Never extrapolate a product.
    public static OperatingDelivery Resolve(BuildingFloorResult design,Solution result)
    {
        var p=design.Input;
        var solved=design.DistributionStudy??throw new InvalidDataException("Netz fehlt.");
        var flows=result.Links.ToDictionary(x=>x.Id);
        var delivered=new Dictionary<string,double>();
        var transfers=new Dictionary<string,double>();
        var useful=design.Rooms.ToDictionary(r=>r.Input.Id,_=>0d);
        foreach(var b in TwoPipe.Branches(design))
        {
            var room=design.Rooms.Single(r=>r.Input.Id==b.RoomId).Input;
            string id=b.Id+"-load";
            var q=flows[id].FlowM3S;
            if(b.Circuit is {} floor)
            {
                var input=floor.SurfaceCalculation!.Case.Input;
                var point=SurfaceCircuit.Solve(input,SurfaceCircuitMode.SupplyVolumeFlow,q);
                if(point.TotalDropPa>p.MaxDropKPa*1000 || room.Exchange!.MeanSurfaceK(point.Water.UsefulW/input.AreaM2,
                    input.RoomK,Math.Min(input.SupplyK,room.SurfaceLimitC+273.15))==null)
                    throw new InvalidDataException(b.Id+" · Druckverlust oder Oberflächentemperatur überschritten.");
                var origin=design.Rooms.Single(r=>r.Input.Id==b.RoomId);
                if(origin.Loss.LowerContacts.Any(c=>c.Area(floor.Panel)>0))
                {
                    if(origin.NetworkLevel==null && Math.Abs(point.Water.DownwardW-floor.DownW)>ClosureW)
                        throw new InvalidDataException(b.Id+" · Geänderter Wärmestrom nach unten. Gemeinsame Anlage prüfen.");
                    transfers.Add(b.Id,point.Water.DownwardW/floor.Panel.Area);
                }
                useful[b.RoomId]+=point.Water.UsefulW;
                delivered.Add(id,point.Water.WaterW);
            }
            else
            {
                var rad=b.Radiator!;
                double rate=q*p.Fluid.DensityKgM3*p.Fluid.HeatCapacityJKgK;
                double watts;
                if(rad.Grid!=null)
                {
                    if(b.ReturnC is not double ret || Math.Abs((p.FlowC-ret)*rate-b.Watts)>ClosureW)
                        throw new InvalidDataException(b.Id+" · Betriebspunkt liegt zwischen Herstellerwerten.");
                    watts=b.Watts;
                }
                else watts=Coupling.PowerAtFlow(p.FlowC-room.SetpointC,rate,rad.RatedWatts,rad.RatedExcessK,
                    rad.Exponent,rad.MinimumExcessK!.Value,rad.MaximumExcessK!.Value)??
                        throw new InvalidDataException(b.Id+" · Heizkörper außerhalb der Kennlinie.");
                useful[b.RoomId]+=watts;
                delivered.Add(id,watts);
            }
        }
        var heat=BuildingDistribution.CheckReceivers(design,Thermal.Evaluate(solved.Network,result,delivered));
        if(heat.Status!=Status.FEASIBLE || heat.EnergyResidualW==null)
            throw new InvalidDataException("Erzeugerleistung, Rücklauf oder Energiebilanz unzulässig.");
        var rooms=design.Rooms.Select(r=>AtFlow(r,transfers,useful[r.Input.Id])).ToArray();
        var pump=flows["pump"];
        var plant=heat.Links.Single(x=>x.Id=="plant");
        if(!Validation.Positive(-pump.DropPa*pump.FlowM3S) || !Validation.Positive(plant.HeatAddedW))
            throw new InvalidDataException("Erzeuger oder Pumpe außerhalb des Betriebsbereichs.");
        string level=design.Rooms.Any(r=>r.NetworkLevel!=null)?"Gesamt":design.StoreyId??BuildingLayout.GroundId;
        return new(new(level,p.FlowC,plant.InletK-273.15,plant.HeatAddedW,pump.FlowM3S,
            -pump.DropPa,heat.EnergyResidualW.Value,result.MaxRelativeError,solved.Exhaustive,rooms),heat);
    }

    // UFH-003/009. Replace, never add to, the design transfer for each shared panel.
    public static RoomDelivery AtFlow(RoomFloor room,IReadOnlyDictionary<string,double> downwardWM2,double usefulW)
    {
        if(room.NetworkLevel!=null && room.Input.ExternalLoad==null)
        {
            FloorTransfer Transfer(FloorTransfer contact)
            {
                var id=BuildingDistribution.GraphKey(BuildingDistribution.Qualified(contact.FromStorey,contact.Circuit));
                if(!downwardWM2.TryGetValue(id,out var flux) || !double.IsFinite(flux))
                    throw new InvalidDataException(id+" · Wärmestrom zum unteren Raum fehlt.");
                return contact with {DownwardW=flux*contact.AreaM2};
            }
            room=room with {FromAbove=room.FromAbove.Select(Transfer).ToArray()};
        }
        if(!double.IsFinite(usefulW))throw new InvalidDataException("Ungültige Wärmeleistung.");
        return new(room.Input.Id,room.EmitterTargetW,usefulW);
    }
}
