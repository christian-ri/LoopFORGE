namespace LoopForge.Core;

public enum FieldUse { Both, Main, Perimeter }

public record SurfaceCharacteristic(string Source, string Assembly, double PitchM, double PipeInsideM,
    double PipeOutsideM, double CoverM2KW, double ReferenceExcessK, double ReferenceFluxWM2,
    double Exponent, double MinExcessK, double MaxExcessK)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public FieldUse Use {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? PerimeterMaxExcessK {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? SupplyLimitC {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? MinBendRadiusM {get;init;}

    // UFH-002/010. Perimeter performance requires a designated geometric strip.
    public bool Applies(bool perimeter)=>Use==FieldUse.Both||Use==(perimeter?FieldUse.Perimeter:FieldUse.Main);
    public SurfaceCharacteristic ForField(bool perimeter)=>perimeter&&PerimeterMaxExcessK is double high
        ?this with {MaxExcessK=high,PerimeterMaxExcessK=null}:this;
}

public enum SurfaceCircuitMode { ReturnTemperature, SupplyVolumeFlow, TargetUsefulPower, AvailablePressure }

public record SurfaceCircuitInput(SurfaceCharacteristic Characteristic, double AreaM2, double SupplyK,
    double RoomK, double BelowK, double DownwardM2KW, string DownwardSource, Pipe Pipe, Fluid Fluid)
{
    public FluidGrid? Properties { get; init; }
    public double SeriesResistancePaS2M6 { get; init; }
}

public record SurfaceWaterPoint(double ReturnK, double ExcessK, double UsefulW, double DownwardW, double WaterW,
    double MassFlowKgS, double EnergyResidualW)
{
    public double TotalW => UsefulW + DownwardW;
}

public record SurfaceCircuitPoint(SurfaceWaterPoint Water, double SupplyFlowM3S, double MeanFlowM3S,
    PipeState Pipe, double SeriesDropPa, double BoundaryResidual)
{
    public double TotalDropPa => Pipe.DropPa + SeriesDropPa;
}

public record SurfaceCircuitCase(SurfaceCircuitInput Input, SurfaceCircuitMode Mode, double Value);
public record SurfaceCircuitReport(SurfaceCircuitCase Case, SurfaceCircuitPoint Point);

public static class SurfaceCircuit
{
    internal static void ValidateCharacteristic(SurfaceCharacteristic c)
    {
        if (c == null || c.MinBendRadiusM is double radius && radius is not (>0 and <=1) || !Enum.IsDefined(c.Use) || c.SupplyLimitC is double cap && cap is not (>0 and <=120) ||
            c.PerimeterMaxExcessK is double high && !(high>=c.MaxExcessK && high<=120) ||
            string.IsNullOrWhiteSpace(c.Source) || string.IsNullOrWhiteSpace(c.Assembly) ||
            !(c.PitchM is >= .01 and <= 1 && c.PipeInsideM is >= .002 and <= .1 &&
              c.PipeOutsideM > c.PipeInsideM && c.PipeOutsideM <= c.PitchM && c.CoverM2KW is >= 0 and <= 5 &&
              c.MinExcessK is >= .01 && c.MaxExcessK <= 120 && c.MinExcessK < c.MaxExcessK &&
              c.ReferenceExcessK >= c.MinExcessK && c.ReferenceExcessK <= c.MaxExcessK &&
              c.ReferenceFluxWM2 is > 0 and <= 2000 && c.Exponent is >= .1 and <= 5))
            throw new EngineeringException(Status.INVALID_INPUT, "surface.characteristic",
                "Check the assembly, source, dimensions and declared characteristic range.");
    }

    internal static double LogMean(double warm, double cool)
    {
        if (cool == 0) return 0;
        double difference = warm - cool;
        if (difference <= warm * 1e-4)
        {
            double mean = cool + difference / 2;
            return mean - difference * difference / (12 * mean);
        }
        return difference / Math.Log(warm / cool);
    }

    internal static (double ExcessK, double UsefulW, double DownwardW) Output(
        SurfaceCharacteristic curve, double area, double supply, double outlet, double room,
        double below, double downwardResistance)
    {
        double excess = LogMean(supply - room, outlet - room);
        return (excess, area * curve.ReferenceFluxWM2 * Math.Pow(excess / curve.ReferenceExcessK, curve.Exponent),
            area * LogMean(supply - below, outlet - below) / downwardResistance);
    }

    internal static bool Covers(SurfaceCharacteristic curve, double supply, double outlet, double room, double below)
    {
        if (!(supply > outlet && outlet >= Math.Max(room, below))) return false;
        double excess = LogMean(supply - room, outlet - room);
        return excess >= curve.MinExcessK && excess <= curve.MaxExcessK;
    }

    public static SurfaceCircuitPoint Solve(SurfaceCircuitInput input, SurfaceCircuitMode mode, double value)
    {
        var c = input.Characteristic;
        ValidateCharacteristic(c);
        if(c.SupplyLimitC is double limit&&input.SupplyK>limit+273.15)
            throw new EngineeringException(Status.INFEASIBLE,"surface.supply-limit","Vorlauftemperatur über Systemgrenze.");
        var pipe = input.Pipe;
        var constant = input.Fluid;
        double cold = Math.Max(input.RoomK, input.BelowK);
        if (!Enum.IsDefined(mode) || !Validation.Positive(value) ||
            !(input.AreaM2 is > 0 and <= 10000 && input.RoomK is >= 233.15 and <= 333.15 &&
              input.BelowK is >= 213.15 and <= 353.15 && input.SupplyK > cold && input.SupplyK <= 393.15 &&
              input.DownwardM2KW is >= .01 and <= 100 && input.SeriesResistancePaS2M6 is >= 0 and <= 1e18) ||
            string.IsNullOrWhiteSpace(input.DownwardSource) ||
            pipe == null || !(pipe.LengthM is > 0 and <= 10000 && pipe.LocalK is >= 0 and <= 10000 &&
                pipe.RoughnessM >= 0 && pipe.RoughnessM <= .05 * pipe.DiameterM &&
                Math.Abs(pipe.DiameterM - c.PipeInsideM) <= 1e-9) ||
            constant == null || !Validation.Positive(constant.DensityKgM3) ||
            !Validation.Positive(constant.HeatCapacityJKgK) || !Validation.Positive(constant.ViscosityPaS))
            throw new EngineeringException(Status.INVALID_INPUT, "surface.boundary",
                "Check the forward flow boundary, fluid, pipe compatibility and downward assembly.");
        if (mode == SurfaceCircuitMode.AvailablePressure && input.Properties != null)
            throw new EngineeringException(Status.INVALID_INPUT, "surface.head-fluid",
                "The pressure boundary currently requires constant fluid properties.");

        double supply = input.SupplyK;
        Fluid At(double t) => input.Properties?.At(t) ?? constant;
        double supplyDensity = At(supply).DensityKgM3;
        var knots = input.Properties?.Samples.Select(s => s.TemperatureK)
            .Where(t => t > cold && t < supply).Distinct().Order().ToArray() ?? [];

        SurfaceCircuitPoint Evaluate(double outlet)
        {
            var (excess, useful, down) = Output(c, input.AreaM2, supply, outlet, input.RoomK,
                input.BelowK, input.DownwardM2KW);
            double enthalpy = 0;
            double previous = outlet;
            double cp = At(previous).HeatCapacityJKgK;
            // Each interval is linear in temperature at the selected fluid concentration.
            foreach (double next in knots.Where(t => t > outlet).Append(supply))
            {
                double nextCp = At(next).HeatCapacityJKgK;
                enthalpy += (next - previous) * (cp + nextCp) / 2;
                previous = next;
                cp = nextCp;
            }
            if (!Validation.Positive(enthalpy))
                throw new EngineeringException(Status.INFEASIBLE, "surface.spread", "Positive water cooling is required.");
            double mass = mode == SurfaceCircuitMode.SupplyVolumeFlow ? value * supplyDensity : (useful + down) / enthalpy;
            var fluid = At(outlet + (supply - outlet) / 2);
            double flow = mass / fluid.DensityKgM3;
            var loss = Hydraulics.PipeLoss(fluid, pipe, flow);
            double series = input.SeriesResistancePaS2M6 * flow * flow;
            double residual = mode switch
            {
                SurfaceCircuitMode.SupplyVolumeFlow => useful + down - mass * enthalpy,
                SurfaceCircuitMode.TargetUsefulPower => useful - value,
                SurfaceCircuitMode.AvailablePressure => loss.DropPa + series - value,
                _ => 0
            };
            return new(new(outlet, excess, useful, down, mass * enthalpy, mass, mass * enthalpy - useful - down),
                mass / supplyDensity, flow, loss, series, residual);
        }

        SurfaceCircuitPoint Checked(SurfaceCircuitPoint point)
        {
            if (!double.IsFinite(point.TotalDropPa) || !double.IsFinite(point.Water.TotalW) ||
                !double.IsFinite(point.Water.EnergyResidualW) || !Validation.Positive(point.MeanFlowM3S))
                throw new EngineeringException(Status.NON_CONVERGED, "surface.numeric", "The operating point exceeds the numerical range.");
            return point;
        }
        if (mode == SurfaceCircuitMode.ReturnTemperature)
        {
            if (!Covers(c, supply, value, input.RoomK, input.BelowK))
                throw new EngineeringException(Status.INFEASIBLE, "surface.range",
                    "The temperature pair is outside the characteristic or the forward heating domain.");
            return Checked(Evaluate(value));
        }

        double Excess(double outlet) => LogMean(supply - input.RoomK, outlet - input.RoomK);
        // Keep the search inside the measured characteristic. Exclude the zero-spread singularity.
        double lo = cold, hi = Math.BitDecrement(supply);
        if (input.Properties != null)
            lo = Math.Max(lo, input.Properties.Samples.GroupBy(s => s.Fraction).Max(g => g.Min(s => s.TemperatureK)));
        if (lo > hi || Excess(hi) < c.MinExcessK || Excess(lo) > c.MaxExcessK)
            throw new EngineeringException(Status.INFEASIBLE, "surface.range",
                "No supported temperature spread for this supply and receiving boundary.");
        double Endpoint(double lower, double upper, double limit, bool above)
        {
            for (int i = 0; i < 60 && Math.BitIncrement(lower) < upper; i++)
            {
                double mid = lower + (upper - lower) / 2;
                if (Excess(mid) < limit) lower = mid;
                else upper = mid;
            }
            if (above || Excess(upper) <= limit) return upper;
            return lower;
        }
        if (Excess(lo) < c.MinExcessK) lo = Endpoint(lo, hi, c.MinExcessK, true);
        if (Excess(hi) > c.MaxExcessK) hi = Endpoint(lo, hi, c.MaxExcessK, false);
        var lowerPoint = Evaluate(lo);
        var upperPoint = Evaluate(hi);
        double tolerance = mode == SurfaceCircuitMode.SupplyVolumeFlow
            ? 1e-7 + 1e-8 * Math.Max(lowerPoint.Water.TotalW, upperPoint.Water.TotalW)
            : 1e-7 + 1e-8 * value;
        if (Math.Abs(lowerPoint.BoundaryResidual) <= tolerance) return Checked(lowerPoint);
        if (Math.Abs(upperPoint.BoundaryResidual) <= tolerance) return Checked(upperPoint);
        if (lowerPoint.BoundaryResidual > 0 || upperPoint.BoundaryResidual < 0)
            throw new EngineeringException(Status.INFEASIBLE, "surface.target",
                "The requested operating boundary has no intersection within the valid characteristic.");
        for (int i = 0; i < 60 && Math.BitIncrement(lo) < hi; i++)
        {
            double mid = lo + (hi - lo) / 2;
            var point = Evaluate(mid);
            if (Math.Abs(point.BoundaryResidual) <= tolerance) return Checked(point);
            if (point.BoundaryResidual < 0) lo = mid;
            else hi = mid;
        }
        throw new EngineeringException(Status.NON_CONVERGED, "surface.residual", "The operating boundary did not close.");
    }
}
