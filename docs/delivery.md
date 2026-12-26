# LoopFORGE 0.3.0-preview.1 · delivery review

Review date 2026-12-15. This supersedes the implementation status in the [original brief audit](audit.md). The engineering target remains larger than the executable preview. The [backlog](../BACKLOG.md) retains the full acceptance criteria. The [test runner](../tests/LoopForge.Tests/Program.cs) calls the [domain checks](../tests/LoopForge.Tests/Reference) and dedicated feature cases. Additional coverage comes from the [independent readers](../tests/interoperability.py). A passing software check is separate from site, product and standards verification.

## Desktop workflow

1. Unpack the whole archive. Launch LoopFORGE.app on Apple Silicon or LoopFORGE.Desktop.exe on Windows x64. The runtime is bundled. macOS uses a local ad hoc signature. There is no Apple notarization or Windows publisher signature.
2. The [project home and editor](editor.md) support blank drafts, a one-loop template and an optional two-pipe study. Select a row or symbol to edit its starting data. Change the metric above the diagram. Use **Varianten** to accept a pipe option and **Rückgängig** to recover the prior calculation. Editing initial conditions resets the diameter choice.
3. **Öffnen** accepts a network, a saved .lpfg project, a physical connector snapshot followed by its mapping, IFC STEP or DXF. Try [building-ports.json](../examples/building-ports.json) followed by [enrichment.json](../examples/enrichment.json). For full emitter analysis load [products.json](../examples/products.json) in **Varianten**.
4. **Heizfläche** accepts [single panels](../examples/floor.json), [manifold zones](../examples/manifold.json) and [thin-sheet studies](../examples/slab.json). The latter is a separate calculation. **Nachweise** accepts scope, work and measurement records. The test chart and design data remain distinct from observed readings.
5. **Speichern** writes an open draft or calculated project. **Speichern als** also supports a copy. **Bericht** creates a fresh directory with a printable HTML report, XLSX, CSV, GraphML, project and result JSON, SVG and applicable panel exchange files. Keep the directory together. Field evidence belongs to results. Reference drawings are saved separately. Use fresh file names for exports.
6. For **IFC & DXF**, load [room.dxf](../examples/room.dxf), then **Trasse aus Vorgaben** and [route.json](../examples/route.json). The proposed centreline runs around the column. Pick the last curve and an existing pipe and choose **Länge übernehmen** to recalculate after review. Zoom with the wheel and drag to pan. Inspect warnings before exporting. A drawing by itself supplies no pipe characteristics or thermal boundary.

## P0 · integrity and review

| ID | Evidence and remaining work |
| --- | --- |
| BAL-02 | Implemented. Either initial setting reaches high on the parallel-pump case. The suite also exercises an exhausted set and a singular candidate alongside a solved candidate. |
| THM-03 | Implemented for the reference curve model. Demand, available output, deficit and unverified curves are separate. A cold supply yields zero capacity. A fixed load without an applicable curve remains an assumption. |
| REP-02 | Implemented. A 1,000 W source against 2,100 W produces a 1,100 W shortfall and a blocked schedule. HTML, SVG, CSV, XLSX and JSON carry verdicts. No calculation grants installation permission. |
| BIM-02 | External gate. Compile and run both commands against licensed Revit 2027 on Windows. The desktop build does not verify a host command. [Lab procedure](../adapters/LoopForge.Revit2027/README.md). |
| BIM-03 | Reviewed mapping works on a synthetic snapshot including junctions, reciprocity, path ownership, characteristic and datum checks. The host-derived fixture remains pending BIM-02. |
| VAL-02 | Numerical reference comparison and failure regressions pass. Independent professional reproduction, discrepancies and sign-off are outstanding. |
| IP-02 | Package inventories, source links and notices generated. Licence, contributions, data rights, prior-art and artwork clearance remain owner and specialist decisions. |

## P1 · reproducible design

| ID | Evidence and remaining work |
| --- | --- |
| CORE-03 | Implemented for the reference workflow. Explicit 19 mm acceptance recomputes both shared pipes, flow, heat, reports and work from a retained 20 mm input. Project replay verifies the digest. |
| COM-04 | Implemented. Measurement schema 2 checks the calculation digest and balance mode. Product, setting, version or selected bore changes invalidate older comparisons. |
| PRD-02 | Product records carry provenance, date, unit, mode, evidence and connection constraints. A reviewer's assertion does not authenticate a supplier. Real evidence and redistribution decisions are open. |
| RAD-02 | Bounded flow-dependent output, preference, connection and space screening and optional updated resistance feed a new solve. Real low-temperature and mounting data need qualification. |
| FLU-01 | Supplied water or mixture grid with bounded two-axis interpolation. Synthetic midpoint and range cases pass. Licensed data and local property fields remain open. |
| THM-02 | Iterative capacity, product resistance, pipe losses, mixing and mean fluid properties. Bypass and analytic loss cases pass. Separate validation of nonlinear one-pipe operation remains open. |
| BAL-03 | One-pump, single-emitter paths report available pressure, valve share and greatest passive loss. Ambiguous meshes are omitted. Manufacturer presets and design authority validation remain open. |
| GEN-01 | Speed-scaled pump, optional efficiency, constant rise at zero curve coefficient, capacity and declared limits. Equipment maps, controllers and multi-boundary operating envelopes remain open. |
| HYD-07 | Named flow, drop, gradient, temperature, input power and speed limits quantify violations and remedies. Automatic short-circuit and controller diagnostics remain open. |
| HYD-05 | Dense and sparse methods agree for 1, 4, 16, 32 and 64 cycles with signed and small flows. Each test reports wall time and managed allocation. Broader network classes and an agreed performance budget remain open. |
| GEO-02 | Planar nonconvex boundaries, open barriers, polygon exclusions, arc tessellation and continuous segment clearance. Full curved swept volumes, joint semantics and independent geometry corpus remain open. |
| UFH-02 | Separate panel circuits, port resistance, preset valve curves and measured lead lengths compile into a shared network. Automatic partitioning, spiral and hybrid patterns, fixing constraints and physical lead coordination remain open. |
| STD-02 | Versioned dated user profiles check component limits. No jurisdiction or binding regulatory profile is bundled. Independent review, rule hierarchy and conflict resolution remain open. |

## P2 · building and site workflows

| ID | Evidence and remaining work |
| --- | --- |
| BIM-04 | Selected host objects and selected link instances have a source-level exporter with identity and transformed bounding corners. IFC carries product names, types and supported placements. Verify against linked host models and extend semantic boundaries. |
| BIM-05 | A reviewed component can emit a selection file. The experimental Revit command checks document and element version. Live synchronization, transactional writes, sheets and rollback remain open. |
| HYD-06 | Independent primary and secondary networks exchange equal heat through one controlled counterflow boundary. Approach and conductance failures are checked. Storage, heat pump maps, multiport valves and dynamic controllers remain open. |
| LOAD-01 | Surface, adjacent zone, linear bridge and ventilation terms retain the original input. Independent scalar test totals 610 W. No normative load methodology has been approved. |
| UFH-03 | Two-resolution plane conduction, film, cover, lower losses and peak temperature checks. The example misses its 650 W target. Lab comparison, spatial loads, full depth and variable pipe temperature remain open. |
| ROUTE-01 | Clearance-aware planar graph search with ordered anchors, bend penalties, insulation and blocking diagnostics. Vertical coordination, actual fitting envelopes and automatic partial rerouting remain open. |
| RAD-03 | Category and hydronic mode guards reject electric-only data. Electric, simultaneous, assisted and alternating performance models require product evidence. |
| PRD-03 | Versioned CSV and XML staging checks a separate digest, quarantines records and emits persistent JSON. VDI, workbook, API and family import, migrations and multidimensional curves remain open. |
| VIS-02 | ID-linked schematic and schedule, selectable pressure, flow, temperature and heat metrics, path and coverage views. Sankey, spatial and general large-graph layout remain open. |
| CON-02 | Supplied trade, method, access and prerequisite groupings derive parallel tasks and inspection holds. Resource conflicts, conditional work and installer review remain open. |
| CON-03 | Printable engineering report and schedules only. A released installation manual needs approved procedures, reviewed sections, access and sign-off. |
| COM-03 | Optional observed products, temperatures, evidence hashes, notes and inspector names stay separate from the design. Identity verification, as-built reconciliation and signed history remain open. |
| REP-03 | JSON, GraphML, XLSX, CSV, SVG, IFC and DXF plus printable HTML. Native PNG capture is part of the smoke test. PDF publication checks, DWG licensing and host sheets remain open. |

## Reproduce the additional studies

From the repository root run `dotnet build -c Release`. Use a fresh output directory for each example. CLI paths below use the build tree. Negative studies intentionally preserve results and return 2.

```sh
cli=src/LoopForge.Cli/bin/Release/net10.0/loopforge.dll
mkdir -p artifacts
dotnet "$cli" compile examples/building-ports.json examples/enrichment.json artifacts/network.json
dotnet "$cli" artifacts/network.json artifacts/selected --balance --design examples/products.json --accept-mm 19
dotnet "$cli" artifacts/selected/project.lpfg artifacts/replay
dotnet "$cli" cad examples/room.dxf artifacts/reference.ifc
dotnet "$cli" route examples/room.dxf examples/route.json artifacts/proposal.dxf
dotnet "$cli" length artifacts/selected/project.lpfg artifacts/proposal.dxf 3 S-11 artifacts/revised
dotnet "$cli" manifold examples/manifold.json artifacts/loops.json
dotnet "$cli" artifacts/loops.json artifacts/header --balance
dotnet "$cli" transfer examples/transfer.json artifacts/exchanger.json
dotnet "$cli" scope examples/two-pipe.json examples/scope.json artifacts/work.json
dotnet "$cli" slab examples/slab.json artifacts/thermal.json
dotnet "$cli" products examples/radiators.csv examples/evidence.json 2026-01-01 artifacts/batch.json
```

## Delivery and cost control

Native builds run on standard GitHub-hosted macOS and Windows runners after portable verification on relevant pushes to public main. A pull request runs only the portable job. Manual runs require the desktop option for packaging. There is no timer, larger runner, automatic release or code-signing credential. An older run of the same group is cancelled. Limits are eight minutes for verification and ten per native job. Artifacts expire after three days. Review [GitHub billing](https://docs.github.com/en/actions/concepts/billing-and-usage) if visibility or runner choice changes.

The native packaging script requires the .NET 10 SDK and Python. Run `python3 scripts/package.py osx-arm64` with native Python on Apple Silicon or `python scripts/package.py win-x64` on Windows. A cross-build with `--cross` skips native Windows execution. The smoke check launches the actual packaged executable, creates a report, reads both CAD files, reopens a project and applies 19 mm. It renders all five sections. The Revit adapter has its own lab procedure.
