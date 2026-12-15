using System.Text.Json.Serialization;

namespace LoopForge.Core;

public enum Status
{
    FEASIBLE, OPTIMAL, INFEASIBLE, NO_SOLUTION_FOUND, INSUFFICIENT_DATA,
    INVALID_INPUT, NON_CONVERGED, REVIEW_REQUIRED, NOT_VERIFIED
}

public sealed record Diagnostic(Status Status, string Code, string Message, string? Component = null);

public sealed class EngineeringException(Status status, string code, string message, string? component = null)
    : Exception(message)
{
    public Diagnostic Issue { get; } = new(status, code, message, component);
}

public sealed record Fluid(double DensityKgM3, double ViscosityPaS, double HeatCapacityJKgK);
public sealed record Node(string Id, double ElevationM);
public sealed record BimReference(string Document, string Element, string? LinkInstance = null,string? Version = null);
public sealed record Network(int SchemaVersion, string Name, string Origin, Fluid Fluid,
    string ReferenceNode, Node[] Nodes, Link[] Links, double? TargetTolerance = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Pipe), "pipe")]
[JsonDerivedType(typeof(Pump), "pump")]
[JsonDerivedType(typeof(Valve), "valve")]
[JsonDerivedType(typeof(Source), "source")]
[JsonDerivedType(typeof(Emitter), "emitter")]
public abstract record Link(string Id, string From, string To)
{
    public BimReference? Bim { get; init; }
}

public sealed record ExchangeLoss(double UaWK, double AdjacentK);
public sealed record Centreline(string Drawing, string Layer, string SourceId, int Index, Position[] Points);
public sealed record Pipe(string Id, string From, string To, double LengthM, double DiameterM,
    double RoughnessM, double LocalK, ExchangeLoss? HeatLoss = null) : Link(Id, From, To)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Centreline? Geometry { get; init; }
}

public sealed record Pump(string Id, string From, string To, double ShutoffPa,
    double CurvePaS2M6, double Speed = 1, double? Efficiency = null) : Link(Id, From, To);

public sealed record Setting(string Name, double KvM3H);
public sealed record Valve(string Id, string From, string To, string Selected, Setting[] Settings)
    : Link(Id, From, To);

public sealed record Source(string Id, string From, string To, double ResistancePaS2M6,
    double? SupplyK = null, double? CapacityW = null) : Link(Id, From, To);

public sealed record Demand(double LoadW, double DeltaK);
public sealed record Emitter(string Id, string From, string To, double ResistancePaS2M6,
    Demand? Design = null) : Link(Id, From, To);

public sealed record NodeState(string Id, double PressurePa, double MassResidualKgS);
public sealed record Flow(string Id, double FlowM3S, double DropPa, double? VelocityMS = null,
    double? Reynolds = null, double? DarcyFactor = null, string? Setting = null,
    double? TargetM3S = null, double? RelativeError = null);
public sealed record Solution(int Iterations, int CycleCount, double MaxLoopResidualPa,
    double MaxMassResidualKgS, NodeState[] Nodes, Flow[] Links)
{
    public double MaxRelativeError => Links.Max(l => Math.Abs(l.RelativeError ?? 0));
}

public sealed record Study(Status Status, Solution? Baseline, Solution Result,
    int Candidates, Diagnostic[] Diagnostics, int Rejected = 0, int Unresolved = 0);
