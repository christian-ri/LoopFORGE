# System architecture

**Status** · Proposed for review. The first implementation is a disposable, verifiable engineering prototype. See [decisions](adr/001-prototype.md) for owner choices. LoopFORGE means **Flow Optimization, Routing and Graph Engineering**.

## Baseline and boundaries

At intake, commit `8886248` contained only Git line-ending policy. There were no dependencies, build targets, domain models, releases or prior architecture to preserve. The inspection host was macOS arm64 with SDKs 6 and 7. A separate .NET 10 SDK can run the cross-platform solution. Windows, Visual Studio and a licensed Revit test host are separate verification environments.

The current compile-time dependencies keep the host outside the portable solution.

```text
Desktop (Avalonia) ──┐
CLI ─────────────────┼→ Application → Exchange (IFC, DXF) → Core
Portable tests ──────┘          └──────────────────────────→ Core
Revit adapter (Windows lab only) ───────────────────────────→ Core
```

The application layer freezes calculation data and coordinates revisions, reporting and file exchange. Exchange isolates xBIM and IxMilia.Dxf. [Interchange rules](exchange.md) describe supported geometry. Host selections use files and document identity. No background process owns a live host document.

Core owns no Autodesk types, files, UI state, clock or database. A case specifies a fluid, reference node, nodes, typed two-port edges and optional design data. Inputs are snapshots, treated as immutable. A solve reads one snapshot. Balancing varies a copy of the valve choices, retaining the original run. Results carry stable IDs, residuals, settings and diagnostics. The application envelopes them with input, digest and software version. Renderers read that same result. Serialization contracts and units are documented in [the case format](case-format.md). Interpret status independently of engineering approval.

## Building geometry and plan import

The floor editor keeps the legacy ground-floor plan and any supplemental storey drafts under one project snapshot. A view projects only the selected storey into the drawing tools. Committing an edit merges the draft back into the same stable storey ID. Site, water and base constructions remain project inputs. Opening a project, switching levels or restoring a revision builds the matching underlay without referencing the original file.

New room sketches preserve exact polygon vertices. Shared boundary intervals identify physical walls and their adjacent rooms. Walls carry material-layer thickness and host openings at longitudinal offsets and sill elevations. Open separation lines and physical partial walls have independent semantics. The floor planner derives rectangular panels only for supported contours. It excludes the wall footprint before applying panel and lead constraints.

Import coordinates, thermal boundary surfaces and hydraulic geometry have different lifetimes. ACadSharp and IxMilia.Dxf decode neutral CAD curves in Exchange. The desktop PDF adapter renders one page through PDFium. A bounded plan reference stores only the raster or normalized CAD curves, source identity and calibration. None of these sources creates rooms or adjacency by implication. The application stores derived offline climate provenance separately from optional BWP data and manual assumptions.

The geometry core can split gross walls across a sloping terrain line. The multi-storey preview preserves geometry but the calculation entry point blocks incomplete thermal envelopes. A future surface model must supply actual adjacency and openings before handing loads to the existing emission and hydraulic modules. See [building geometry](building-geometry.md).

[IFC building import](ifc-buildings.md) is a separate, explicit conversion. Exchange captures a source inventory before closing xBIM. Application maps it to editable storeys and contours. Core checks the envelope review against the working revision before calculating loads. The initial source links remain independent of Revit synchronization and subsequent edits.

## Source organization

The Desktop workspace retains window state in Workspace and FloorStudy. Partial classes group project commands, transactions, editing, rendering, climate, envelope, emitter and reporting views. Packaged UI acceptance scenarios live in [Smoke](../src/LoopForge.Desktop/Smoke). The Revit adapter separates the host command, project exchange and results. Its supported callback boundary is unchanged.

The [portable runner](../tests/LoopForge.Tests/Program.cs) owns the shared fixtures and the execution order. [Reference](../tests/LoopForge.Tests/Reference) contains domain groups. Each group receives the same registration callback and the fixture objects it uses. Keep feature tests next to their independent cases and preserve test names for comparisons.

## Related graphs

| Representation | Scope in the preview | Mapping and invariant |
| --- | --- | --- |
| Physical assembly (partial) | Selected ports, owner elements and reciprocal external connections | Document, element and port keys with coordinates in metres. Link instance paths, transforms and family-internal paths are pending. |
| Hydraulic (prototype) | Junctions and oriented two-port paths, including parallel edges | IDs are stable keys, never array indexes. Each edge can retain a BIM reference. Orientation defines a sign. A connected component needs a pressure datum. |
| Thermal (partial) | Transport, mixing and imposed heat withdrawals | Use hydraulic IDs and actual flow directions. Coupled heat emission and room envelopes are pending. |
| Construction (partial) | User-supplied work packages and precedence constraints | Many tasks per component, many components per task. Deriving dependencies from physical constraints is pending. |
| Commissioning (partial) | Task references, measured flows and settings | Network digest and balancing mode distinguish inputs. Full design revision and inspection history are pending. A calculation cannot sign off field work. |

Generalization path: expand a multi-port assembly into explicit internal junctions and constitutive paths, keeping an assembly-to-subgraph map. Partition separate fluids into pressure domains and couple through thermal exchange, never through an artificial mass edge. Keep parallel paths and cycles. Version the compiled artifact and retain provenance for each reduction. Do not infer internal losses from a connector count. The first solver covers one sealed domain with constant fluid properties.

## Execution and future host

1. Capture input in a supported host callback. Convert internal units, project linked coordinates, snapshot connectors and preserve ambiguous or missing relationships as diagnostics. Release all host objects before background work.
2. Validate topology, dimensions, data origin and applicable product envelopes. Compile deterministic graph indexes. Run the operating-point solver. Compare against design targets only when specified. Retain the best complete candidate and solve it again.
3. Derive schematics and schedules from stable IDs. Include limitations and unresolved issues. Invalidate dependent artifacts on any snapshot, product, profile or algorithm revision.
4. For a future write-back, preview a diff with model revision and element fingerprints. Recheck manual edits in the host, require explicit acceptance, use a supported transaction with rollback, and store mappings for incremental updates. Never edit original manufacturer families in place. Keep extraction read-only. The [one-level Revit lab](revit-two-pipe.md) has separate manual transactions for generated equipment and approved result writes, with fingerprints held in Revit extensible storage.

The first host candidate is Revit 2027 on Windows. Autodesk documents the [.NET 10 runtime and add-in baseline](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-WhatsNew/files/GUID-8D7A4715-EAF8-4BD1-BE78-061F900D0BCE.htm). The [2026 API guide](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API/files/Revit_API_Developers_Guide/Introduction/Getting_Started/Welcome_to_the_Revit_Platform_API/Revit_API_Revit_API_Developers_Guide_Introduction_Getting_Started_Welcome_to_the_Revit_Platform_API_Development_Requirements_html.html) describes .NET 8. Check [Autodesk's transition bulletin](https://help.autodesk.com/view/RVT/2025/ENU/?caas=caas%2Fsfdcarticles%2Fsfdcarticles%2FRevit--Requirements-for-products-affected-by-the-Microsoft--NET-10-transition.html) against each installed update. Do not infer binary compatibility. Verify an exact SDK, host build, signed manifest, load, read-only extraction and unload in a Windows lab before declaring any version supported.
