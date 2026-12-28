# LoopFORGE · prioritized implementation backlog

## Product goal and delivery order

The [eleven-package review](docs/package-status.md) maps each deliverable to its pull requests, remaining evidence and limits. The [P1 review](docs/package-status.md#p1-verification) records the current implementation and its qualification limits.

- [x] **UFH-019 · Local floor system selection.** [Desktop workflow and model limits](docs/ufh-catalog.md). Scope by storey or room, support manual values, separate field and edge pitches, preserve exclusions and route lead pairs. Catalog files stay local.
- [ ] **UFH-020 · Product qualification.** Independently verify installed assemblies, local temperature peaks, bend geometry at lead connections and operating limits. Expand supported tables only after a mapping and licensing review.
- [x] **UFH-17/18 · Demand-driven floor baseline.** Use the supplied characteristic, water-referenced path, mean exchange and explicit operating mode. Trace slab overlap and transferred heat. Product qualification, local peak checks and actual network delivery remain separate.
- [x] **RAD-06 · Mixed emitter positions.** Size against routed upward output, show residual, preserve room-specific allowances and retain separate radiator characteristics and connections.
- [x] **RAD-08 · Discrete radiator duty.** Keep the project capacity, select a documented return at fixed supply and room setpoint, show excess duty and use the selected flow. Continuous manufacturer modulation requires separate approval and evidence.
- [x] **LOAD-10 · Room presets and open allowances.** Offer versioned bungalow examples on explicit selection. Preserve split airflows. Distinguish missing bridge and heating-up inputs from justified zero. Revit host validation remains open.
- [x] **HYD-10 · Building distribution.** Replace the ideal manifold with the shared two-pipe solver. Configure the plant, settings and per-storey leads in Desktop. Compare requested flows, original state and discrete proposals. Use the explicit [parallel study](docs/parallel-plant.md) for a shared plant with independent feeds. See BAL-03 for remaining control checks.
- [x] **VIS-07 · Building network views.** Derive six coordinated views, inspect equations and quantities and export paths with the building study. Radiator positions remain room associations pending measured geometry. Use BAL-03 for control reserve and part-load validation.
- [x] **BIM-12/13 · Revision and write guards.** One-level snapshot, local change notices, explicit refresh and full parameter preflight. Portable cases only.
- [ ] **BIM-12/13 · Native acceptance.** Run the [change and conflict matrix](docs/revit-two-pipe.md) inside licensed Revit 2027, including rollback, external file edits and undo. Cross-machine notifications remain out of scope.
- [x] **EVD-01/02 · Input review and draft worksheet.** Per-value evidence for building and network projects, separate site declarations and [German residential transfer data](docs/evidence-and-procedure-b.md). Portable verification and Mac UI smoke only.
- [ ] **EVD-02 · Normative release.** Obtain authorized DE methodology and validation cases, qualify product and climate sources, verify the host and combined building circuits and complete professional review before changing the draft gate.
- [x] **RAD-07 · Temperature optimization.** Compare checked design points, actual emitter output, local heat pump bands and circulator input. [Scope and independent cases](docs/temperature-search.md).
- [ ] **GEN-01 · Plant acceptance.** Validate supplier control maps and actual equipment in the licensed host. A common pump with independent storey feeds includes changed downward coupling. The [riser study](docs/plant-duty.md) is separate from the design-temperature comparison. Annual performance remains outside this model.
- [x] **UX-07 · Guided building workflow.** Five steps, shared load and design results, automatic updates, stale file guards, quick room and emitter edits, solved-flow coverage, direct expert navigation and draft exports. [Workflow and acceptance](docs/guided-planning.md).
- [x] **UX-07 · Desktop acceptance.** The packaged Mac and Windows guides exercised automatic updates, file conflicts, graph selection, IFC review and a combined two-level design. [Build and native desktop checks](https://github.com/christian-ri/LoopFORGE/actions/runs/52028942842).
- [ ] **UX-06/07 · Native Revit acceptance.** Run the guide inside Revit 2027. Compare with Desktop using the same snapshot and exercise stale geometry, zone and file guards.
- [x] **BIM-14 · Standalone IFC building import.** Convert supported spaces and elements to a reviewed working copy, with storey and element identities, clear-face pairing, opening placement and an explicit review gate. [Geometry and limits](docs/ifc-buildings.md).
- [x] **BIM-15 · IFC source evidence and solid representations.** Read rigid mapped and closed faceted prisms, ordered material layers and explicit SI transmittance declarations. Preserve the review gate. Check the synthetic source and an independent two-level IfcOpenShell model against EXPRESS.
- [ ] **BIM-15 · IFC interoperability.** Validate commercial authoring exports, multiply bounded spaces and stacked roof and slab intersections beyond the [checked planar shells](docs/ifc-shells.md). Verify thermal applicability and layer orientation before automated construction assignment.
- [x] **Package 11 · UI and test structure.** Separate workspace commands, editing, rendering, adapter results and desktop smoke checks. Keep registration order and independent expectations in the [test groups](tests/LoopForge.Tests/Reference).

Review of 28c3b36 · 2026-12-17. The first German workflow starts with Revit 2027 rooms or a standalone building. A planner reviews missing inputs, traces each room load, sizes floor heating and radiators, checks coverage and hydraulics, then exports one reproducible revision. The standalone app must support the same workflow without Revit. [Working state](DEVELOPMENT_STATE.md) · [Calculation methods](docs/engineering/building-calculation.md)

The sequence below governs delivery. P0 includes prerequisites for engineering acceptance. Start independent reference acquisition, host access and UFH-11 in parallel with step 1. The detailed sections retain the existing issue IDs. A checked item covers only its stated scope.

| Order | Outcome | Acceptance evidence |
| --- | --- | --- |
| 1 · P0 | Trust the room inputs and calculation state | LOAD-06, CORE-04 and REP-04 below. One deliberately incomplete room must fail consistently and recover after correction. |
| 2 · P0 | Work directly from a Revit 2027 model | BIM-08 and BIM-02. Capture and review one level end to end. Preserve standalone editing and revision checks. |
| 3 · P0 | Verify German heating loads | CLM-02, GEO-04, LOAD-01, STD-02 and VAL-02. Compare room components and building aggregation separately. Restrict each claim to the verified geometry and method. |
| 4 · P0 | Size and compare emitters | UFH-11 through UFH-16, RAD-02 and THM-02. Compare floor-only, radiator-only and mixed rooms at actual flow. |
| 5 · P0 | Protect and reproduce project work | UX-02, IP-02 and release evidence. Test recovery, ownership of source data and revision integrity before wider distribution. |
| 6 · P1 | Extend supported geometry, products and distribution | GEO-02, UFH-07, PRD-02, BAL-03, GEN-01 and UX-05. Reuse the same checks for new configurations. |
| 7 · P2–P3 | Coordinate authoring, exchange and release | BIM-04/05, VIS-02, REP-03, COM-03, OPT-02 and REL-01. Retain the detailed research and commissioning tracks below. |

## One-level Revit workflow · P0

[Implementation, input contract and host checklist](docs/revit-two-pipe.md). Checkboxes denote accepted scope.

- [x] **BIM-10 / RAD-05 / HYD-09 · Portable cases.** Verify U-value and opening mapping, parallel radiator demand, mixed direct and manifold branches, source limits and preset search with synthetic data.
- [ ] **BIM-02 / UX-06 · P0 steps 1–4.** Verify desktop hand-off, LPFG conflicts, all emitter modes, material, U and opening evidence with native fixtures.
- [ ] **BIM-05 / UFH-16 · P0 steps 5–8.** Verify generated HK and FBH families, connector classification, geometry, placement preview, direct branches, headers and two-pipe lengths on a disposable copy. Reject double placement.
- [ ] **BAL-03 / BIM-05 · P0 steps 9–10.** Compare generated system flows, losses, supplied settings, actual supply capacity, cancellation, stale writes and transaction rollback. Check parameter replay after reopening.

## Next acceptance cases · P0

Preview 0.13 implements the portable LOAD-06 and CORE-04 scope. The tests cover missing and overlapping walls, incorrect adjacency, an interior room, a split rectangle, external targets and an explicit upper-storey CLI export compared with the shared service. The Revit adapter uses this service. Native host parity remains open under BIM-02. [Scope and limitations](docs/engineering/building-calculation.md#envelope-review-and-storey-selection)


- [x] **LOAD-06 · Check boundary completeness before calculating.** Revit currently accepts one assigned wall per room or an external load in [HeatingCommand](adapters/LoopForge.Revit2027/HeatingCommand.cs). The desktop checks the site in [FloorStudy](src/LoopForge.Desktop/FloorStudy.cs). [Transmission](src/LoopForge.Core/BuildingPlan.cs) sums supplied faces. Introduce a shared check for uncovered and duplicate boundary segments, adjacency, openings, upper and lower boundaries, climate source and assumptions. Identify the affected room and edge with a correction action. Test a four-sided room with one wall, a shared partition, an interior room and a complete envelope. Preserve a documented external target while marking any incomplete internal estimate unavailable.
- [x] **CORE-04 · Share the building calculation across entry points.** Desktop and CLI heatload use [BuildingHeatLoad](src/LoopForge.Core/BuildingHeatLoad.cs). Revit and CLI building still call [BuildingFloor.Calculate](src/LoopForge.Core/BuildingFloor.cs). Route both stages through one application service with explicit storey selection. Compare room IDs, heat components, overrides, circuit lengths, flow, pressure and diagnostics for the same saved project. Test the Bungalow and two stacked rooms. Keep a clear unsupported-scope result for hosts with narrower capture capabilities.
- [x] **REP-04 · Keep coverage and export state consistent.** The 0.14 room summary shares floor target, actual power, credited power, radiator contribution, capacity and deficit. The 1,000 W mixed reference and 150 W deficit are covered by the portable tests. The desktop smoke test checks invalidation and a failed redesign. Native Revit acceptance remains under BIM-02.
- [x] **VIS-06 · Locate envelope errors.** Show the selected room's missing, duplicate and misassigned segments on the plan with a dashed line and symbol. Select affected rooms in the inspector. Other input errors retain field or project messages.
- [x] **REV-01 · Guard current results.** Clear invalid building designs, bind exports to the current input revision and check external file changes. Surface load-only, partial routing, hydraulic and capacity states in desktop, Revit command code and reports.
- [x] **BIM-09 · Map one level and analyze thermal boundaries in the portable engine.** Preserve source IDs, split partial neighbours, keep unknown boundaries open, calculate net areas and exterior wall conductance. Portable evidence includes two adjacent rooms and stale insert rejection.
- [ ] **BIM-08 · Verify acquisition and expand envelope mapping.** Revit command code now discovers visible rooms or spaces, reads wall and face hosts and inventories inserts. Compile and compare with a licensed Revit 2027 fixture under BIM-02. Continue with actual construction layers, window and door dimensions, vertical thermal adjacency and linked architecture.

## Coupled heating surfaces · P0

- [x] **UFH-09 · Solve an individual thermally and hydraulically coupled circuit.** Use a supplied characteristic and a sourced downward boundary. Check fixed temperatures, fixed supply flow, useful output and available pressure with analytical references. Allow a supplied fluid grid in the temperature, flow and output modes.
- [x] **UFH-10 · Use supplied characteristics in storey design.** Persist per-room data, select matching pitch, cover and pipe dimensions, require an explicit downward boundary and retain the result with stable circuit IDs.
- [ ] **UFH-11 · Qualify floor-system and fluid data.** Define reviewed, revisioned inputs for pipe, screed, installation depth, insulation, cover and construction. Compare heat output, surface temperatures, downward losses and pressure drop against independent German and manufacturer examples with confirmed usage rights. EN 1264 validation and FLU-01 are release gates.
- [ ] **UFH-12 · Extend routed geometry after qualification.** Add double meander, bifilar spiral, hybrid, perimeter and variable-spacing layouts. Check swept clearances, bends, joints, obstacles, usable area and two dedicated leads per circuit. Treat changes in physical layout through explicit geometry and validated heat-transfer data.
- [ ] **UFH-13 · Couple the designed circuits to real operating boundaries.** Add mixing and real manifold, valve and pump losses, separate fluid properties by branch, check flow direction and heat balance at network nodes, and resolve temperatures and flows together. Handle variable-property available pressure cases within a verified range.
- [ ] **UFH-14 · Add a central editable circuit table.** Link exact circuit selection to plan, graph and room details. Expose target, flow, pressure and temperature modes, overrides and inherited values. Support sort, filter, batch edits, errors and stale-result handling.
- [ ] **UFH-15 · Compare constrained multiobjective variants.** Lock specified installation parameters. Evaluate coverage, flow, pressure, surface temperatures, routed area and length across feasible alternatives. Explain rejected candidates and preserve chosen assumptions.
- [ ] **UFH-16 · Validate host and exchange integration.** Reuse the calculation with Revit 2027 data and compare project, report, plan, graph, IFC and DXF from one calculation revision. Verify real product and multi-storey reference cases.

## Desktop redesign sequence

- [x] **UX-03 · Establish the desktop shell and project hub.** Apply light layout tokens. Keep building and network documents in the application window. Offer real open, import and empty template workflows. Keep synthetic examples in help. Verify recent building projects and saved panel preferences.
- [x] **UX-04 · Introduce building, heating-load and emitter workspaces.** Show actual geometry and calculated progress, shared plan selection, room result overlays and editable contextual room values. Allow flexible inspector width and focused plan or hydraulic views.
- [ ] **UX-05 · Consolidate detailed authoring and reporting.** Add geometry handles, dimensions, multi-select, accessible keyboard navigation and inline assembly and opening editors. Add actual model thumbnails, product libraries and linked issue navigation as the underlying features become available.
The P0 recovery checkpoint is tracked under UX-02 below.

## P0

- [x] **LOAD-04 · Recover flat multi-storey heating-load screening.** Account for floor and ceiling overlap, paired transfers and exposed underside. Report a missing U-value at the affected room and preserve per-level results. Analytical check for an 8 m² overlap and 102.4 W exposed-floor loss.
- [x] **LOAD-05 · Separate soil and air on sloped wall boundaries.** Use gross wall split, check glazing against terrain, keep each loss visible and retain the screening label. Analytical wall split and buried-window rejection.

- [x] **GEO-05 · Sketch room polygons with shared walls and hosted openings.** Validate contour and adjacency, preserve wall attributes and expose snapping and material thickness. [Drawing workflow](docs/building-geometry.md).

- [x] **CLM-03 · Provide a German offline climate catalogue.** Package the licensed DWD-derived snapshot with explicit version and provisional status. Keep exact matches and manual entry. [Source and attribution](docs/climate.md).

- [x] **CLM-01 · Add climate lookup and offline project replay for configured installations.** Match the exact postal code, save source and retrieval metadata, and keep a manual entry path. [Configuration and evidence boundaries](docs/climate.md).

- [ ] **CLM-02 · Make automatic German climate lookup available to every installation.** Validate the derived snapshot against independent German cases and confirm access terms for any officially published table values. CLM-03 already works without credentials.
- [x] **LOAD-07 · Screen explicit room contributions.** Enter sourced outdoor bridge conductance, heating-up power and optional split airflow in the room editor. Compare independent arithmetic and recovery endpoints. See [method](docs/engineering/building-calculation.md#room-load-inputs).
- [x] **LOAD-08 · Separate the internal building balance from room targets.** Preserve signed external losses, exclude paired transfers and suppress incomplete checked balances.
- [x] **LOAD-09 · Assign known unheated temperatures.** Support walls with openings and residual ceiling and floor areas. Keep temperature derivation and zone coupling open under LOAD-01.
- [ ] **LOAD-01 · Validate the German room and building design heat load.** Start from the applicable DIN EN 12831-1 and national supplement editions. Verify transmission, ground, bridges, adjacent spaces, ventilation, any additional heating-up power and building aggregation with independent licensed examples. Keep external room loads usable and report their provenance.
- [x] **UX-02 · Recover unsaved work.** Save committed edits in an atomic versioned local snapshot. Offer recovery as a new document. Desktop smoke covers new network capture, externally changed building source, simulated interrupted write, restoration and removal. See [recovery behavior](docs/engineering/building-calculation.md#recovery-and-result-validity).

- [x] **BAL-02 · Recover from an infeasible initial setting.** [Finding A](docs/audit.md#a-an-infeasible-starting-point-hides-a-valid-setting). Keep the failed initial state as a diagnostic and continue independent trials. Both starting settings in the [parallel-pump case](tests/cases/parallel-pumps.json) must find high within 10%. Record attempted, rejected and unresolved counts. Test a fully infeasible set and a partially unresolved set.
- [x] **THM-03 · Separate energy transport from delivered heat.** [Finding B](docs/audit.md#b-an-imposed-load-can-be-mistaken-for-delivered-heat). Report requested, available and unmet watts per room. Missing room or curve data must leave coverage unverified. A passive emitter with supply at room temperature cannot receive a positive coverage verdict. Preserve the analytical bypass test.
- [x] **REP-02 · Show the overall verdict wherever settings appear.** [Finding D](docs/audit.md#d-failed-studies-still-generate-work-proposals). Carry unresolved inputs, candidate failures and blocking diagnostics into HTML, print, schedules and JSON. For 2,100 W demand and a 1,000 W source, show a 1,100 W shortfall and a blocked work proposal. Preserve the distinction between calculations and field sign-off.
- [ ] **UX-06 · Verify the native LoopFORGE ribbon.** Check all ten panels in light and dark themes, narrow windows, scaling, keyboard access, disabled explanations, project and family contexts and selection changes. Verify the LPFG shortcuts reject a changed model and keep write-back disabled.
- [ ] **BIM-02 · Verify the read-only Revit 2027 command.** Run the [Windows host procedure](adapters/LoopForge.Revit2027/README.md) with licensed assemblies. Record the exact build, connector counts, known distances, round-trip IDs, open ports, cancellation and absence of model changes. Keep the fixture and host evidence free of customer data.
- [ ] **BIM-03 · Compile reviewed ports into a solvable network.** After BIM-02, map physical assemblies, internal paths and multi-port junctions to stable hydraulic IDs. Require explicit losses, source, pump, fluid and pressure datum. Missing facts must produce a per-element list. An enriched fixture equivalent to the two-pipe reference must reproduce its connectivity and flow tolerances.
- [ ] **VAL-02 · Obtain independent engineering verification.** Have a separate reviewer reproduce the two-pipe, bypass, pressure-datum and failed-pump cases with an independent reference. Record input revisions, tolerance rationale, discrepancies and reviewer decision. The existing Python comparison checks the numerical method only.
- [ ] **IP-02 · Resolve licensing and disclosure.** Owner and qualified reviewers decide the source licence, logo, fixture, documentation, contribution and dataset terms. Record actual disclosure dates, prior-art review and any escalation separately. Reconcile the [licence proposal](LICENSE), [register](docs/ip-register.md) and notices before a licensed release. Public repository visibility does not resolve these decisions.

- [ ] **GEO-04 · Build thermal boundary surfaces from volumes.** Resolve slabs, room adjacencies, air and soil clipping, pitched roofs, dormers and openings in the shared geometry model. Validate split area and volume against independent Revit and analytic fixtures before calculating heat load for these models.

- [ ] **RAD-02 · Close the radiator selection loop.** Use authorized performance and pressure-loss curves, connections, actual wall clearance, valves and preferences. Update resistance and recalculate after substitution. Exercise a low-temperature towel radiator and a rejected undersized emitter with a quantified deficit.

- [ ] **THM-02 · Couple hydraulics and emission.** Iterate heat output, flow, fluid properties, pipe losses, adjacent-space exchange and mixing to explicit mass and heat tolerances. Compare downstream radiator inlet and output for a one-pipe bypass under full and partial load. Flag non-convergence.

- [ ] **STD-02 · Implement a reviewed rule profile.** Version jurisdiction, effective date, adoption, rule type, permitted reference, implementation and tests. Distinguish binding rules, product limits and advice. Exercise conflicting dates and absent licences. No profile may pass by default.

## P1

- [x] **UFH-08 · Design and report circuits per storey.** Consume the calculated room targets, require a sourced downward boundary off the lowest soil-supported floor, and preserve the complete project with a scoped circuit export.

- [x] **UFH-06 · Draw disjoint orthogonal polygon zones and compare circuit candidates.** Share room drawing controls, allow touching boundaries, reject positive overlaps, retain the perimeter cap and compare three objectives with the same constraints.
- [x] **UFH-07 · Room and storey planning.** Propose perimeter and access zones, reserve two paths per circuit and expose unreachable rooms, remaining area and missing characteristics. [Routing and limits](docs/p1-routing.md).
- [ ] **UFH-07 · Whole-building acceptance.** Qualify the combined system on independently dimensioned, fully specified buildings. The seven-room example lacks the required perimeter data, envelope inputs and sufficient plant capacity. Obtain licensed DIN EN 1264 evidence before changing the draft gate.

- [x] **GEO-06 / VIS-05 · Chain levels and provide stable plan and building views.** Keep linked room heights and intentional overrides. Expose both 3D wall geometry and elevation.
- [x] **GEO-05 · Partial walls and sloped boundaries.** Inscribe usable panels, subtract measured wall footprints and check full lead segments against solid wall sections and protective zones. [IFC shells](docs/ifc-shells.md) retain actual wall and upper surface areas.
- [ ] **GEO-05 · Geometric acceptance.** Verify centreline and clear-face measurements against surveyed cases. Resolve general non-orthogonal, inter-storey and overlapping thermal boundaries.

- [x] **CAD-01 · Persist PDF, DXF, DWG and image plan references by storey.** Record source and calibration and preserve geometry across reopen. [Current entity coverage and limits](docs/building-geometry.md).
- [x] **GEO-03 · Record storeys, roof intent and gross wall contact.** Preserve editable plans by level and compute air and soil gross areas with linear terrain. Keep unsupported heat calculations blocked.

- [x] **CORE-03 · Accept one design revision.** [Finding C](docs/audit.md#c-alternative-designs-do-not-become-the-documented-design). Freeze all inputs, method versions, selected products and assumptions. Apply a selected option explicitly, rerun and rebuild dependent outputs. Selecting the 19 mm trial must update both common pipes in the new revision while preserving the original 20 mm case.
- [x] **COM-04 · Bind measurements to the full design.** After CORE-03, compare the complete calculation revision, including product data, algorithm and controls. A changed catalogue or accepted diameter must invalidate stale comparisons. Keep measured, calculated and verified states distinct.
- [x] **PRD-02 · Local device contract.** Bind digest, rights, validity, revision, review, units and model mapping to [local controls](docs/local-controls.md). Reject revoked, ambiguous and out-of-range data. Keep supplier files outside Git.
- [ ] **PRD-02 · Supplier acceptance.** Independently verify authenticity, permitted use, BIM mapping and applicable device ranges with authorized source records.
- [x] **FLU-01 · Liquid properties.** Evaluate supplied tables with range checks, explicit interpolation permissions and a heat-capacity integral. Preserve the constant-fluid option.
- [ ] **FLU-01 · Reference properties.** Validate water and glycol tables against authorized temperature and concentration references. Qualify branch-specific, temperature-dependent flow and pressure coupling.
- [x] **BAL-03 · Pressure budget and discrete control.** Trace critical paths, calculate design authority and residual pressure on declared control sections, retain measured deviation and solve design and partial duties. [Methods](docs/plant-duty.md).
- [ ] **BAL-03 · Field qualification.** Check actual manifold and valve stages, installed locations, measurements and controller behaviour at each accepted duty. Validate agreement with commissioning instruments.
- [x] **GEN-01 · Plant studies.** Combine common risers, discrete mixing stages, secondary pumps, speed curves, efficiency and device envelopes. Check the independent 25 percent hot fraction and 35 °C mixing example.
- [ ] **GEN-01 · Equipment acceptance.** Verify actual equipment maps, available differential and load response in a measured system. The optional riser study does not change the accepted design.
- [x] **HYD-07 · Hydraulic diagnostics.** Report signed bypass, excessive velocity or gradient, low source flow, differential pressure and controller violations against supplied limits with actual quantities, units, differences and proposed actions. [Independent threshold tests](tests/LoopForge.Tests/PlantCases.cs).
- [x] **HYD-05 · Solver comparison.** Compare dense and sparse implementations through rank 64 with reversed, near-zero and high-resistance legs. [Local observations](docs/plant-duty.md). Retain the 256-node, 384-link and 64-cycle limits.
- [ ] **HYD-05 · Capacity decision.** Agree a target workload, runtime and memory budget before raising production limits.
- [x] **GEO-02 · Plan obstacles.** Model non-convex panels, inscribed sloping strips and bounded circle approximations. Record openings, columns, fixed equipment, joints and services as protected footprints. Clip complete lead segments in plan.
- [ ] **GEO-02 · Spatial clearance.** Check full swept 3D bends, physical access at the distributor, arbitrary curved boundaries, penetrations and surveyed services. Treat joints as no-crossing areas until an approved detail exists.
- [x] **UFH-02 · Multiple circuits.** Generate meander, double meander, bifilar and hybrid panels, with different pitches between perimeter and interior. Enforce mounting limits, outlet counts, length and pressure budgets. Recalculate the network and preserve partial results. [Spatial peak check](docs/surface-field.md).
- [ ] **UFH-02 · Advanced routing.** Qualify continuous mixed-pitch and free contour paths, installation bends, physical collector ports and local peak temperatures with actual assembly data.
- [x] **BIM-G1 · Generic equipment.** Provide a [six-part 3D library](docs/generic-equipment.md), offline preview and Revit 2027 generation and placement code. Match branch identities, supply and return faces and coil depths.
- [x] **BIM-G2 · Parametric equipment.** Shared metric editor, six [generic model types](docs/generic-equipment.md), project and offline views, independent radiator positions and manifold settings, tube-aware hydraulic branches, generated type dimensions and native lab readback assertions.
- [ ] **BIM-G1/G2 · Native acceptance.** Run the disposable Revit 2027 mixed fixture with local templates. Verify family generation and reuse, connections, flex lengths, collision review, rollback and reopening under BIM-02.

## P2

- [ ] **BIM-04 · Capture building and equipment context.** Extract rooms and MEP spaces, walls, windows, doors, floors, structural obstacles, relevant furniture, equipment, accessories and linked instances. Test transformed coordinates, duplicate IDs across links and unit conversions. Preserve original manufacturer families.
- [ ] **BIM-05 · Review and synchronize model changes.** Provide bidirectional highlighting, preview, approval, parameter updates, schedules and sheets. Detect stale revisions, preserve manual edits, support transaction rollback and incremental recalculation. Verify continuous floor-pipe geometry in the host without artificial fittings.
- [ ] **HYD-06 · Model mixed systems.** Represent separate fluid domains, multi-port transfer, generators, heat pumps, boilers, district interfaces, buffers, separators, mixing circuits, directional and pressure-independent valves, sensors and controls. Verify mass isolation, heat exchange, controller limits and Tichelmann, manifold and multi-temperature cases.
- [ ] **UFH-03 · Verify floor output and spatial comfort.** Include assembly and covering resistance, adjacent losses, local demand fields and surface temperatures. Compare curve estimates, mesh-refined 2D conduction and spatial simulation to reference results. Reject unmet loads and excessive temperatures under applicable project constraints.
- [ ] **ROUTE-01 · Route distribution pipes.** Generate coordinated routes with insulation, access, collision checks and connection restrictions. Preserve fixed segments during partial rerouting. Demonstrate feasible and blocked paths and explain the limiting geometry.
- [ ] **RAD-03 · Extend emitter types.** Include conventional and low-temperature radiators, assisted convectors and dual-fuel products. Check authorized hydronic, electric, alternating and simultaneous modes. Test forbidden combinations and never assume additive power.
- [ ] **PRD-03 · Add persistent product import.** Stage authorized VDI 3805, XML, CSV, workbook, API and family inputs. Validate multidimensional curves, interpolation, units and schema migrations. Quarantine invalid rows, preserve provenance and test reproducible import and revocation.
- [x] **PRD-04 · Share a [local radiator catalog](docs/local-catalog.md).** Keep supplier evidence separate and allow draft handoff without crediting incomplete curves. Other product groups remain searchable for reference only.
- [ ] **VIS-02 · Synchronize views.** Add pressure and critical-path, temperature, actual flow, energy Sankey, coverage and diagnostic views with common IDs. Replace the connection-list fallback for complex layouts. Verify every rendered path against the solved topology and energy balance.
- [ ] **CON-02 · Derive a work graph.** Generate tasks from selected assemblies, trades, access, prerequisites, method and schedule constraints. Support parallel tasks, conditional work and inspection holds. Compare against installer-reviewed sequences and flag missing information.
- [ ] **CON-03 · Generate installation manuals.** Produce reviewed PDF packages with dimensioned layouts, sections, pipe and connection tables, bills of materials, identifiers, lengths, clearances, approved procedures and checklists. Flag absent manufacturer, test and flushing references without inventing instructions.
- [ ] **COM-03 · Record field evidence.** Link actual products, measured temperatures, settings, test records, deviations and observations to component and revision IDs. Require explicit sign-off. Recalculate as-built changes and retain superseded evidence. Evaluate revocable QR references on a synthetic site fixture.
- [ ] **REP-03 · Extend engineering interchange.** Add verified output paths for SVG, PDF, PNG, CSV/XLSX, GraphML, DXF, IFC and host sheets as applicable. Use only a licensed path for DWG. Verify topology, units, quantities, references and page layout from the same accepted revision.

## P3

- [ ] **OPT-02 · Evaluate whole-system alternatives and uncertainty.** Vary routing, spacing, products, locations, sources, temperature and pump controls. Enforce hard constraints and compare cost, material, energy, comfort, installation, serviceability and robustness. Publish search bounds, seeds, sensitivity, rejected options and comparison to a fixed baseline.
- [ ] **STD-03 · Validate regional and funding workflows.** Review the [standards register](docs/standards.md) by jurisdiction and project date. Start with a reviewed German balancing example including Verfahren B and authorized forms. Separate calculated evidence, field work and professional confirmation. Extend only after local review in other markets.
- [ ] **LOC-01 · Complete localization and unit conversion.** Externalize interface, diagnostic and report text. Test German and English numbers, regional display units, accessibility and round-trip SI conversion while retaining identical numerical results.
- [ ] **OPS-01 · Support operation and future applications.** Compare historical, measured and as-built revisions under changing conditions. Evaluate extension boundaries for radiant cooling, wall and ceiling circuits and thermally activated structures with dedicated validation cases.
- [ ] **REL-01 · Prepare a supported release.** Record owner decisions on compatibility, data retention and review. Verify exact Windows/Revit, macOS and Linux targets, installer and rollback, dependency licences, release-specific SBOM, signed artifacts, private disclosure contact and external validation records. Obtain release approval separately from source pushes.

## Maintenance

Keep stable IDs when reprioritizing. Link a change, test and review evidence before marking a task complete. Numerical tests, host tests, independent engineering validation and release approval are separate outcomes. Record changes to physical assumptions in the [mathematical foundations](docs/engineering/mathematics.md) and add a new [decision record](docs/adr/001-prototype.md) when a contract changes.
