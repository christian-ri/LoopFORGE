using LoopForge.Application;
using LoopForge.Core;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, $"{name}.json");
    private static T Read<T>(string name) where T : class => EntryPoint.Parse<T>(File.ReadAllBytes(Fixture(name)));
    private static void Check(bool value, string failure = "Assertion failed")
    {
        if (!value) throw new Exception(failure);
    }
    private static void Near(double a, double b, double epsilon)
        => Check(Math.Abs(a - b) <= epsilon, $"Expected {b:G16} ± {epsilon:G4}, got {a:G16}");
    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (EngineeringException e) when (e.Issue.Code == code) { return; }
        throw new Exception($"Expected rejection {code}");
    }

    private static int Main()
    {
        int count = 0, failures = 0;
        void Test(string name, Action test)
        {
            count++;
            try { test(); Console.WriteLine($"PASS {name}"); }
            catch (Exception e) { failures++; Console.Error.WriteLine($"FAIL {name}: {e}"); }
        }

        EvidenceCases(Test);
        ParallelCases(Test);
        TemperatureCases(Test);
        GuideCases(Test);
        IfcCases(Test);
        PanelCases(Test);
        PlantCases(Test);
        EquipmentCases(Test);
        SurfaceCatalogCases(Test);
        FieldCases(Test);
        PatternCases(Test);
        var two = Read<Network>("two-pipe");
        var one = Read<Network>("one-pipe");
        var water = new Fluid(1000, .001, 4000);
        var pipe = new Pipe("tube", "a", "b", 10, .02, 0, 0);
        var loop = new Network(1, "Analytic", "Synthetic", water, "a", [new("a", 0), new("b", 0)],
            [new Pump("pump", "a", "b", 10000, 2e11), new Emitter("load", "b", "a", 8e11)]);
        var plan = Read<WorkPlan>("work");
        var panel = Read<FloorInput>("floor");
        var catalog = Read<DesignInput>("products");
        Project Full() => new(two, true, catalog, panel, plan);

        EnvelopeChecks(Test);
        SurfacePhysicsChecks(Test, water, pipe);
        StoreyChecks(Test);
        PlanGeometryChecks(Test);
        ClimateAndCoverageChecks(Test, water);
        BuildingNetworkChecks(Test, water);
        ProductEvidenceChecks(Test);
        MixedHeatingChecks(Test, water);
        ModelRevisionChecks(Test);
        BuildingReportChecks(Test);
        NetworkEditorChecks(Test, two, one, plan, panel, catalog);
        HydraulicSolverChecks(Test, two, one, water, pipe, loop);
        ProjectWorkflowChecks(Test, two, loop, plan, panel, catalog);
        OperatingPointChecks(Test, two, water, panel, catalog, Full);
        ExchangeChecks(Test, two, loop, Full);
        Console.WriteLine($"{count - failures}/{count} checks passed.");
        return failures == 0 ? 0 : 1;
    }

    // Existing UFH-10 synthetic characteristic. Ideal black enclosure for UFH-006.
    static FloorRoom PanelRoom(FloorRoom room,bool fixedReturn=true,double pitch=.15)=>room with {
        Exchange=new("Synthetic black enclosure",0,1,room.SetpointC+273.15,fixedReturn),
        SurfaceCharacteristics=[new("Synthetic UFH-10","Fixture",pitch,.012,.016,room.FinishM2KW,10,40,1,1,40)]};
    static CircuitDownwardBoundary PathBelow(double temperature=8,double resistance=1)=>
        new(temperature,resistance,"Synthetic water path"){WaterReferencedWithInsulatedLeads=true};
    static FloorBuilding PanelStudy(FloorBuilding building,bool fixedReturn=true,double pitch=.15)
    {
        var layout=BuildingLayout.Default();
        return building with { Rooms=building.Rooms.Select(r=>PanelRoom(r,fixedReturn,pitch)).ToArray(),
            Layout=layout with {Levels=[layout.Levels[0] with {CircuitBoundary=PathBelow()}]}};
    }

    private sealed class ClimateHandler(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
