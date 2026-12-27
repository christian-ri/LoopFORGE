# LoopFORGE package review

Numbers refer to the original eleven packages and follow-up pull requests in christian-ri/LoopFORGE. The table records the initial implementation. See [P1 verification](#p1-verification) for the subsequent extensions and the [backlog](../BACKLOG.md#p1) for the remaining acceptance work.

| Package | Verified implementation | Remaining acceptance boundary |
| --- | --- | --- |
| 1 · Baseline (#3, #4) | Reconciled idle radiator flow and installed floor credit with independent checks. [Private catalogs](local-catalog.md) reside outside the repository. | The current tree excludes the supplier manifest and grids. Historical Git objects are unchanged. |
| 2 · Floor heating (#5, #16) | Demand-based loop return and flow, sourced characteristics, nonlinear mean surface exchange, heated slab overlap and transfer. Combined forecasts replace each affected downward transfer at solved flow. | Local surface peaks, real product domains and installation approval require qualified data. An isolated storey cannot determine changed output from another storey. |
| 3 · Radiators and defaults (#6) | Exact documented return points, separate duty and capacity, editable example defaults, missing allowances distinguished from zero. | No interpolation permission. Either keep the discrete selection or supply approved curves and domains. No implied manufacturer's control law. |
| 4 · Distribution (#7, #15) | Two-pipe compilation, discrete presets, Desktop editing, separate storeys or an explicit [parallel plant](parallel-plant.md). | The star topology requires independent feeds. Shared risers, multiple pumps, measured control authority and part-load commissioning are outside this model. |
| 5 · Graphs (#8, #16) | Schematic, plan, critical branch, pressure trace, heat and comparison. Component rule IDs, inputs, equations, signed budgets and predicted coverage at solved flows. | Radiators without measured positions are grouped by room. Imposed duty stays labelled if prediction cannot be resolved. |
| 6 · Revit sync (#9, #17) | Revision binding, model invalidation, preview preflight, checked delivery and exact readback before group assimilation. | [Native matrix](revit-two-pipe.md) on a disposable licensed Revit 2027 model, including version changes, cancellation, rollback, undo, reopening and file conflicts. One captured level and same-user notices. |
| 7 · Evidence (#10, #18) | Input-level review, [Verfahren B worksheets](evidence-and-procedure-b.md), one combined pump report, no proposal on failed delivery. | Always DRAFT. No validated German profile, official certification or field confirmation. |
| 8 · Heat pump (#11, #19) | [Temperature search](temperature-search.md) at checked design points, separate or combined circuits, optional local plant envelope, electric input including circulator. | Equipment-specific maps require authorized operating data and field validation. No seasonal performance estimate. |
| 9 · Guided workflow (#12, #20) | [Five steps](guided-planning.md), shared calculations, automatic updates, direct expert navigation, active file checks, save-copy protection and a solved-flow delivery check before suggesting the documents step. | Revit host parity requires an actual host run. |
| 10 · IFC (#13, #21) | [Standalone building import](ifc-buildings.md), source review and geometry identity, rigid mapped and closed faceted prisms, SI declaration checks and ordered layers. | Independent authoring-tool samples, sloped and non-prismatic shapes, arbitrary meshes, complex roof and slab boundaries and thermal applicability need separate verification. |
| 11 · Structure (#14) | Separate UI, adapter, smoke and reference test groups. All 111 checks ran in the same order before and after the split. 47 of 48 Mac captures matched byte for byte. The recent-files view contained different paths and timestamps. | No functional change intended. Later follow-ups intentionally add new checks and displays. |

## P1 verification

Code revision **e44aa73** covers #25–38. Release build with .NET 10.0.405 completed with zero warnings and zero errors. All 140 portable checks passed. The two-pipe comparison reproduced 108.000179 and 72.000508 L/h at 13204.602084 Pa. The packaged Apple Silicon application passed its native smoke suite. The Windows archive was cross-built on macOS. Native Revit acceptance is separate from all desktop runs.

| Entry point | Scope and evidence |
| --- | --- |
| [Floor editor](p1-routing.md) | Draw protected obstacles, propose zones, enter mounting constraints, choose a laying pattern and check actual panel and access geometry. The search reports unavailable area and missing pitch data. |
| [Surface temperature](surface-field.md) | Compare peak and flux changes across grids. A synthetic bathroom trial exceeded its 0.05 K grid tolerance. The unresolved peak remains unavailable for approval. |
| [Shared plant](plant-duty.md) | Group complete feeds into risers, inspect design authority, compare reduced duty, detect bypass and restrict settings to [local device evidence](local-controls.md). |
| [IFC building](ifc-shells.md) | Two independently authored 17 m² rooms, 2.8 m clear height and 3.2 m storey offset passed. The tilted room uses a separate analytic shell test. |
| [Generic library](generic-equipment.md) | The HTML and JSON previews and placement generator share the same six definitions. The portable mixed fixture verifies both emitter types. The adapter and lab passed C# syntax parsing only. |

Run `loopforge building examples/bungalow.floor.json artifacts/bungalow` into a fresh directory. On this seven-room synthetic benchmark the 14 placed circuits leave 7.0931 m² without panels. The sum of room deficits is 1407.25 W. The plan has 133 polylines in each format. IfcOpenShell reported zero EXPRESS errors and ezdxf reported zero audit errors or fixes. Matching exports validate the represented geometry only. The study retains its incomplete envelopes and missing allowances. The supplied 150 mm characteristic cannot be used for a 120 mm perimeter. The 2 kW source and the actual deficits must be reviewed independently.

## Earlier verification

The application revision `560037b` passed 120 portable checks, the CLI/Python comparison, the packaged Mac smoke locally and the [Windows desktop job](https://github.com/christian-ri/LoopFORGE/actions/runs/52028942842/job/160870919798). The subsequent test-only correction supplies the explicit Z axis in the synthetic quarter-turn fixture. [Independent validation](verification.md) checks both the corrected fixture and an IfcOpenShell-authored building. The seven-room bungalow remains an intentionally constrained preliminary study. The example has incomplete routing, unresolved allowances and insufficient generator capacity. Never treat its output as an installation proposal.

## Acceptance and release

- Run the Release build, full Release tests, CLI balance and independent Python reference. Run the packaged app smoke on both native platforms. It checks IFC review and undo, all five steps, stale revisions, comparisons, diagram selection and the synthetic parallel-plant draft. Only matching source revisions can be compared.
- For the two-level example open `parallel.lpfg`, select **Abgleich & Varianten** and **Gemeinsame Anlage prüfen**, then confirm the independent feeds. Check 400 W, 36 l/h, 35 °C and 2075 Pa. Choose **Verfahren B · Entwurf exportieren**. The fixture and its settings are entirely synthetic.
- The [rulebook](engineering/LoopFORGE-Physics-Rulebook.md) identifies source boundaries. Before implementing a normative release obtain authorized applicable DIN EN 12831-1 and DIN/TS 12831-1 methods and German design climate data, validated national cases for ventilation, ground, adjacent zones, bridges and heat-up, applicable DIN EN 1264-2/-3 methods and floor system limits, DIN EN 442-2 product ratings, documented valve and heat pump characteristics and professional validation of the applicable VdZ workflow. No amount of project evidence bypasses that validation.
- A native Windows desktop run does not exercise Autodesk APIs. A parsed adapter is not a host build. Preserve the release gates until independent evidence is available.
