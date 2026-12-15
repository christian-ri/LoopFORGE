# Project brief audit · 2026-12-15

**Historical record.** For the follow-up to these findings and the updated item-by-item comparison, see [delivery review](delivery.md).

**Baseline** · LoopFORGE 0.1.0-preview.1. This review compares the original 25-section development brief with the portable application, optional host source, documentation and tests in this repository. [Prioritized work](../BACKLOG.md) is tracked separately from the [eleven-stage roadmap](../ROADMAP.md).

The smallest end-to-end prototype in section 25 works for the supplied synthetic two-pipe system. The application still requires an explicitly authored hydraulic network. A port export cannot yet be used as that network. The thermal solver transports specified loads, the product screen evaluates alternatives separately, and the floor example is an independent panel. The program does not yet produce one validated building design from BIM data.

## Reproduced findings

These checks supplement the 25 passing console checks. They use synthetic inputs only. They are manual observations of the preview, not acceptance tests for the proposed fixes. Use fresh output directories for repeated runs.

### A. An infeasible starting point hides a valid setting

**BAL-02 · Confirmed defect.** [Balancing.Run](../src/LoopForge.Core/Balancing.cs) solves the initial configuration before entering its candidate loop. The trial-level error handling cannot recover from an invalid initial pump operating point.

```sh
dotnet run -c Release --project src/LoopForge.Cli -- tests/cases/parallel-pumps.json artifacts/audit-low --balance
```

The [fixture](../tests/cases/parallel-pumps.json) has two parallel pumps, one load and two valve settings. With `selected` set to `low`, the command returns exit 1, `INFEASIBLE` and `pump.range` for P2. In a copy, change only `selected` to `high` and use a different output directory. The same candidate set then returns exit 0 with high selected, flow 0.000389628 m³/s and 2.5930% relative error against a 10% tolerance. The low operating point is correctly rejected. The defect is the aborted search.

### B. An imposed load can be mistaken for delivered heat

**THM-03 · Model and reporting gap.** In a copy of [two-pipe.json](../examples/two-pipe.json), change H-01 supplyK from 323.15 to 293.15. Run with `--balance` only. Both hydraulic and thermal status are FEASIBLE. The calculated return is about 283.15 K and 2,100 W is imposed. No room temperature or emission curve was supplied to this calculation. Repeat with `--design examples/products.json`. Both rooms are at 293.15 K and the study returns NO_SOLUTION_FOUND. These answers address different questions. [Thermal.Evaluate](../src/LoopForge.Core/Thermal.cs) checks transport while [Design.Size](../src/LoopForge.Core/Design.cs) screens capacity. A report needs a separate explicit load-coverage verdict.

### C. Alternative designs do not become the documented design

**CORE-03 / COM-04 · Traceability gap.** Run the [full example](../README.md#run-locally). The nondominated trial in `design.paretoDiametersM` uses 0.019 m for the two common pipes. The input and balancing report retain 0.020 m. The current report labels the trials as separate. There is no operation to accept one, regenerate its complete design and bind that revision to the field records. [Commissioning.Compare](../src/LoopForge.Core/Commissioning.cs) checks network bytes and mode only. Changing a companion catalogue or method version alone cannot invalidate those readings.

### D. Failed studies still generate work proposals

**REP-02 · Workflow gap.** In a fresh copy of the original network reduce H-01 capacityW to 1000. Use `--balance --design examples/products.json --work examples/work.json`. The process returns exit 2 with INFEASIBLE and the source capacity diagnostic. All six work items are still emitted, correctly marked NOT_VERIFIED. The [report](../src/LoopForge.Cli/Report.cs) can show a FEASIBLE hydraulic section alongside those items. Surface the overall verdict and the blocking reason at the point where settings or work instructions would be used.

### E. Physical connectivity stops before network generation

**BIM-02 / BIM-03 · Integration gap.** Run `dotnet run --project src/LoopForge.Cli -- ports examples/ports.json`. The output contains one reciprocal connection, an open port warning, an external-reference warning and a request for technical enrichment. The CLI has no physical-to-hydraulic compilation step. [Host source](../adapters/LoopForge.Revit2027/ExportCommand.cs) is outside the solution. A portable build cannot establish host compatibility.

## Coverage by brief section

**Demonstrated** means reproducible within a specified synthetic case. **Partial** means an implemented subset. **Design only** indicates that notes or contracts exist. **Open** means the required evidence or feature is absent. The table covers the brief by engineering capability. No numerical completion percentage is inferred.

| § | Subject | Result and evidence | Remaining work |
| --- | --- | --- | --- |
| 1 | Lifecycle and identity | Partial. LoopFORGE identity, file-based analyses, reports and observations | CORE-03, COM-03, OPS-01 |
| 2 | Independent development and IP | Partial. [Provenance register](ip-register.md), notices and reference SBOM. No final source licence or legal clearance | IP-02, REL-01 |
| 3 | Research objectives | Partial. [Experiments](research.md) and finite option comparisons. No novelty or comparative evidence | OPT-02, VAL-02, GEO-02 |
| 4 | Functional breadth | Partial. Two-pipe and bypass fixtures. No complete plant, mixed-system or routing workflow | HYD-06, GEN-01, RAD-02, ROUTE-01 |
| 5 | Architecture | Partial. [Portable boundary](architecture.md), Visual Studio solution, CLI and CI. Host and service contracts remain provisional | BIM-02, CORE-03, REL-01 |
| 6 | Related graphs | Partial. [Oriented cycles](../src/LoopForge.Core/Topology.cs), ports and explicit task edges. No assembly expansion or coupled domains | BIM-03, HYD-06, CON-02 |
| 7 | Hydraulic solver | Partial. Damped cycle solve, pressure recovery, signed losses and forward pump checks. Dense solver restricted to one connected circuit with at most 64 independent cycles | BAL-02, HYD-05, HYD-06, FLU-01 |
| 8 | Thermal engineering | Partial. Externally supplied loads, mixing and energy closure. No envelope model, pipe loss or coupled emission | THM-03, THM-02, LOAD-01 |
| 9 | Floor heating | Partial. [Rectangular meander](../src/LoopForge.Core/Floor.cs), tangent arcs and pressure screen. No spatial demand, leads, obstacles or multiple circuits | GEO-02, UFH-02, UFH-03 |
| 10 | Radiators and pipe routing | Partial. Single arithmetic-mean characteristic and clear envelope. No coordinated automatic network routing | RAD-02, ROUTE-01 |
| 11 | Hydraulic balancing | Partial. Finite Kv settings and full recalculation. No authority, critical path, regulator or partial-load verification | BAL-02, BAL-03, GEN-01 |
| 12 | Sources and boundaries | Partial. Lumped source, temperature, capacity, quadratic pumps and datum. No equipment enrichment or operating maps | BIM-03, GEN-01 |
| 13 | Products | Partial. [Synthetic JSON contract](products.md) with provenance. No persistent, rights-reviewed catalogue or external importers | PRD-02, PRD-03 |
| 14 | Regional rules | Design only. [Register](standards.md) contains investigation targets. No active normative calculations | STD-02, STD-03 |
| 15 | Optimization | Partial. Finite common diameters, settings and a scoped Pareto comparison. No coupled whole-building search or uncertainty study | CORE-03, OPT-02 |
| 16 | Visualization | Partial. [Flow schematic and fallback](../src/LoopForge.Cli/Graphics.cs), selectable rows, SVG. No synchronized specialty views or host selection | VIS-02, BIM-05, REP-03 |
| 17 | Construction documentation | Partial. [Supplied tasks](../src/LoopForge.Core/Planning.cs) grouped into stages, printable HTML. Missing generated dependencies, installation drawings and reviewed manuals | REP-02, CON-02, CON-03, REP-03 |
| 18 | Commissioning | Partial. Flow and setting comparison. Missing field evidence chain, inspection records, as-built updates and recalculation | COM-04, COM-03, OPS-01 |
| 19 | Engineering and funding reports | Partial. Synthetic engineering summary and JSON. No validated funding documentation | REP-02, STD-03, REP-03 |
| 20 | Revit | Host source unverified. Only selected piping ports in the active model. No model authoring or synchronization | BIM-02, BIM-03, BIM-04, BIM-05 |
| 21 | Diagnostics | Partial. [Status definitions](case-format.md), residuals, input and range checks. Missing cross-study verdicts and quantified remediation | BAL-02, THM-03, REP-02, HYD-07 |
| 22 | Scientific verification | Partial. [Analytical checks and independent scalar implementation](verification.md). No field or external engineering sign-off | VAL-02, HYD-05, UFH-03 |
| 23 | Governance | Partial. English documentation set, ADR, tests, CI and two report label sets. Licensing, localization and release evidence open | IP-02, LOC-01, REL-01 |
| 24 | Roadmap | Demonstrated as a plan. [Stages 0–10](../ROADMAP.md) have scope and gates. Stage acceptance remains open | [Ordered backlog](../BACKLOG.md) |
| 25 | Immediate assignment | Demonstrated for the first two-pipe fixture. See the task mapping below. Production adoption remains subject to review | BAL-02, VAL-02, BIM-02, IP-02 |

## Immediate assignment trace

| Tasks | Evidence |
| --- | --- |
| 1–2 · Repository and environment | [Initial state, dependencies and tooling](architecture.md#baseline-and-boundaries) |
| 3–4 · Critique and missing requirements | [Requirements and risks](requirements.md), findings A–E and [backlog](../BACKLOG.md) |
| 5–7 · Architecture, graph model and equations | [ADR](adr/001-prototype.md), [records](../src/LoopForge.Core/Model.cs), [mathematical foundations](engineering/mathematics.md) |
| 8–9 · Floor research and installer documentation | [Research plan](research.md), [construction concept](construction.md) |
| 10–12 · IP, backlog and repository documents | [Register](ip-register.md), [ordered work](../BACKLOG.md), [documentation index](../README.md#scope-and-evidence) |
| 13–14 · First acceptance criteria and prototype | [Verification gates](verification.md#first-milestone-acceptance-gates), [two-pipe fixture](../examples/two-pipe.json), [reference calculation](../tests/reference.py) |

Standalone electrical design remains outside the initial scope. Integrated auxiliary heating needs documented product-specific operating restrictions. Research options such as a particular geometry library, graph metric or database are candidates to evaluate, not mandatory dependencies.
