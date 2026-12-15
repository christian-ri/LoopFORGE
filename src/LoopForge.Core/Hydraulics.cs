namespace LoopForge.Core;

public readonly record struct PipeState(double DropPa, double VelocityMS, double Reynolds, double? DarcyFactor);

public static class Hydraulics
{
    public static double DesignFlow(Fluid fluid, Demand demand) =>
        demand.LoadW / (fluid.DensityKgM3 * fluid.HeatCapacityJKgK * demand.DeltaK);

    // Darcy factor. The smooth interpolation is an explicit modelling choice in the uncertain transition band.
    public static double Friction(double re, double relativeRoughness)
    {
        if (!Validation.Positive(re) || !(relativeRoughness >= 0 && relativeRoughness <= 0.05))
            throw new EngineeringException(Status.INVALID_INPUT, "friction.range", "Check Reynolds number and relative roughness.");
        if (re <= 2000) return 64 / re;
        double inverseRoot = 6;
        for (int i = 0; i < 30; i++)
        {
            double next = -2 * Math.Log10(relativeRoughness / 3.7 + 2.51 * inverseRoot / re);
            if (Math.Abs(next - inverseRoot) <= 1e-12)
            {
                double turbulent = 1 / (next * next);
                if (re >= 4000) return turbulent;
                double u = (re - 2000) / 2000;
                return 64 / re + u * u * (3 - 2 * u) * (turbulent - 64 / re);
            }
            inverseRoot = next;
        }
        throw new EngineeringException(Status.NON_CONVERGED, "friction.iterations", "Colebrook iteration did not converge.");
    }

    public static PipeState PipeLoss(Fluid fluid, Pipe p, double q)
    {
        double velocity = 4 * q / (Math.PI * p.DiameterM * p.DiameterM);
        if (velocity == 0) return new(0, 0, 0, null);
        double re = fluid.DensityKgM3 * Math.Abs(velocity) * p.DiameterM / fluid.ViscosityPaS;
        double darcy = Friction(re, p.RoughnessM / p.DiameterM);
        double drop = (darcy * p.LengthM / p.DiameterM + p.LocalK) *
            0.5 * fluid.DensityKgM3 * velocity * Math.Abs(velocity);
        return new(drop, velocity, re, darcy);
    }

    public static double Drop(Fluid fluid, Link edge, double q) => edge switch
    {
        Pipe p => PipeLoss(fluid, p, q).DropPa,
        Pump p => p.CurvePaS2M6 * q * Math.Abs(q) - p.ShutoffPa * p.Speed * p.Speed,
        Emitter r => r.ResistancePaS2M6 * q * Math.Abs(q),
        Source h => h.ResistancePaS2M6 * q * Math.Abs(q),
        Valve v => 1e5 * (fluid.DensityKgM3 / 1000) *
            Math.Pow(3600 / v.Settings.Single(s => s.Name == v.Selected).KvM3H, 2) * q * Math.Abs(q),
        _ => throw new ArgumentOutOfRangeException(nameof(edge))
    };
}
