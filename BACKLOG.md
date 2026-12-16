# LoopFORGE · prioritized implementation backlog

The numbered order controls the next actionable increment. The detailed items below hold acceptance evidence and remaining dependencies. [Working state](DEVELOPMENT_STATE.md) records the current handoff.

| Step | Milestone | Current focus or gate |
| --- | --- | --- |
| 1 · P0 | Coupled heating surfaces | Close the thermal and hydraulic circuit calculation, then qualify product data, extend routing, expose editable scenarios and verify a shared network. |
| 2 · P0 | Architecture | Keep building load, route variants and validation in the shared core. Continue extracting UI state only where it reduces duplication. |
| 3 · P0 | UX | Complete inline diagnostics, shortcuts and consistent editing across the building workflow. |
| 4 · P0 | Project integrity | Add atomic autosave and recoverable drafts against UX-02. Preserve revision and stale-file guards. |
| 5 · P0 | Building model | LOAD-04 and LOAD-05 cover supported layered boundaries. Complete GEO-04 roof, dormer, unheated-space and complex surface contracts. |
| 6 · P0 | Heating load | LOAD-01 must pass the independent German method references before making a DIN claim. |
| 7 · P1 | Building authoring | Preserve calibrated documents, add storey duplication and validate IFC ingestion. |
| 8 · P1 | Floor heating | UFH-06 covers disjoint polygon zones and screened variants. Expand to obstacles, joints, arbitrary boundaries and verified system curves. |
| 9 · P1 | Heating surfaces | RAD-02 and THM-02 integrate reviewed floor, radiator, wall and ceiling emitters. |
| 10 · P1 | Product database | PRD-02 and PRD-03 must retain authorized performance and stable provenance. |
| 11 · P1 | Hydraulics | BAL-03, GEN-01 and HYD-06 cover real distribution, risers, manifolds, controls and settings. |
| 12 · P1 | Optimization | OPT-02 needs transparent feasible alternatives and uncertainty. |
| 13 · P2 | Revit | BIM-02 is a licensed Revit 2027 host gate. Native generation follows the validated read-only path. |
| 14 · P2 | Visualization | VIS-02 and VIS-05 connect plan, 3D and network overlays with actionable diagnostics. |
| 15 · P2 | Documentation | REP-03 and CON-03 govern dimensioned PDF and coordinated exchange and schedules. |
| 16 · P2 | Renovation | Keep verified measurements and as-built revisions under COM-03. |
| 17 · P3 | Distribution | REL-01 covers persistent signed installers, updates and compatibility. |
| 18 · P3 | Verification | VAL-02, HYD-05 and BIM-02 require independent references, scale evidence and native host runs. |
| 19 · P3 | Consolidation | Profile common projects, remove proven obsolete paths and add guided reference examples. |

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
- [ ] **UX-02 · Project integrity checkpoint.** Complete recoverable drafts and external revision tests before broadening the UI migration. The existing atomic project save remains active.

## P0

- [x] **LOAD-04 · Recover flat multi-storey heating-load screening.** Account for floor and ceiling overlap, paired transfers and exposed underside. Report a missing U-value at the affected room and preserve per-level results. Analytical check for an 8 m² overlap and 102.4 W exposed-floor loss.
- [x] **LOAD-05 · Separate soil and air on sloped wall boundaries.** Use gross wall split, check glazing against terrain, keep each loss visible and retain the screening label. Analytical wall split and buried-window rejection.

- [x] **GEO-05 · Sketch room polygons with shared walls and hosted openings.** Validate contour and adjacency, preserve wall attributes and expose snapping and material thickness. [Drawing workflow](docs/building-geometry.md).

- [x] **CLM-03 · Provide a German offline climate catalogue.** Package the licensed DWD-derived snapshot with explicit version and provisional status. Keep exact matches and manual entry. [Source and attribution](docs/climate.md).

- [x] **CLM-01 · Add climate lookup and offline project replay for configured installations.** Match the exact postal code, save source and retrieval metadata, and keep a manual entry path. [Configuration and evidence boundaries](docs/climate.md).

- [ ] **CLM-02 · Make automatic German climate lookup available to every installation.** Validate the derived snapshot against independent German cases and confirm access terms for any officially published table values. CLM-03 already works without credentials.
- [ ] **LOAD-01 · Validate the German room and building design heat load.** Start from the applicable DIN EN 12831-1 and national supplement editions. Verify transmission, ground, bridges, adjacent spaces, ventilation, any additional heating-up power and building aggregation with independent licensed examples. Keep external room loads usable and report their provenance.
- [ ] **UX-02 · Recover unsaved work.** Restore each document from an atomic, versioned local recovery snapshot. Test a new project, a saved project changed externally, a crash during write and intentional discard.

- [x] **BAL-02 · Recover from an infeasible initial setting.** [Finding A](docs/audit.md#a-an-infeasible-starting-point-hides-a-valid-setting). Keep the failed initial state as a diagnostic and continue independent trials. Both starting settings in the [parallel-pump case](tests/cases/parallel-pumps.json) must find high within 10%. Record attempted, rejected and unresolved counts. Test a fully infeasible set and a partially unresolved set.
- [x] **THM-03 · Separate energy transport from delivered heat.** [Finding B](docs/audit.md#b-an-imposed-load-can-be-mistaken-for-delivered-heat). Report requested, available and unmet watts per room. Missing room or curve data must leave coverage unverified. A passive emitter with supply at room temperature cannot receive a positive coverage verdict. Preserve the analytical bypass test.
- [x] **REP-02 · Show the overall verdict wherever settings appear.** [Finding D](docs/audit.md#d-failed-studies-still-generate-work-proposals). Carry unresolved inputs, candidate failures and blocking diagnostics into HTML, print, schedules and JSON. For 2,100 W demand and a 1,000 W source, show a 1,100 W shortfall and a blocked work proposal. Preserve the distinction between calculations and field sign-off.
- [ ] **BIM-02 · Verify the read-only Revit 2027 command.** Run the [Windows host procedure](adapters/LoopForge.Revit2027/README.md) with licensed assemblies. Record the exact build, connector counts, known distances, round-trip IDs, open ports, cancellation and absence of model changes. Keep the fixture and host evidence free of customer data.
- [ ] **BIM-03 · Compile reviewed ports into a solvable network.** After BIM-02, map physical assemblies, internal paths and multi-port junctions to stable hydraulic IDs. Require explicit losses, source, pump, fluid and pressure datum. Missing facts must produce a per-element list. An enriched fixture equivalent to the two-pipe reference must reproduce its connectivity and flow tolerances.
- [ ] **VAL-02 · Obtain independent engineering verification.** Have a separate reviewer reproduce the two-pipe, bypass, pressure-datum and failed-pump cases with an independent reference. Record input revisions, tolerance rationale, discrepancies and reviewer decision. The existing Python comparison checks the numerical method only.
- [ ] **IP-02 · Resolve licensing and disclosure.** Owner and qualified reviewers decide the source licence, logo, fixture, documentation, contribution and dataset terms. Record actual disclosure dates, prior-art review and any escalation separately. Reconcile the [licence proposal](LICENSE), [register](docs/ip-register.md) and notices before a licensed release. Public repository visibility does not resolve these decisions.

## P1

- [x] **UFH-08 · Design and report circuits per storey.** Consume the calculated room targets, require a sourced downward boundary off the lowest soil-supported floor, and preserve the complete project with a scoped circuit export.

- [x] **UFH-06 · Draw disjoint orthogonal polygon zones and compare circuit candidates.** Share room drawing controls, allow touching boundaries, reject positive overlaps, retain the perimeter cap and compare three objectives with the same constraints.
- [ ] **UFH-07 · Derive physically feasible zones and circuits for whole buildings.** Automatically propose perimeter and transit zones from verified boundaries and manifold access. Support arbitrary polygons, obstacle sweeps, real bends, different storeys and joint EN 1264 validation.

- [x] **GEO-06 / VIS-05 · Chain levels and provide stable plan and building views.** Keep linked room heights and intentional overrides. Expose both 3D wall geometry and elevation.
- [ ] **GEO-05 follow-up · Extend the circuit planner to general polygons and physical obstacles.** Test swept clearances around partial walls, diagonal contours and overlapping thermal boundaries. Check centreline dimensions against measured clear dimensions.

- [x] **CAD-01 · Persist PDF, DXF, DWG and image plan references by storey.** Record source and calibration and preserve geometry across reopen. [Current entity coverage and limits](docs/building-geometry.md).
- [x] **GEO-03 · Record storeys, roof intent and gross wall contact.** Preserve editable plans by level and compute air and soil gross areas with linear terrain. Keep unsupported heat calculations blocked.
- [ ] **GEO-04 · Build thermal boundary surfaces from volumes.** Resolve slabs, room adjacencies, air and soil clipping, pitched roofs, dormers and openings in the shared geometry model. Validate split area and volume against independent Revit and analytic fixtures before calculating heat load for these models.

- [x] **CORE-03 · Accept one design revision.** [Finding C](docs/audit.md#c-alternative-designs-do-not-become-the-documented-design). Freeze all inputs, method versions, selected products and assumptions. Apply a selected option explicitly, rerun and rebuild dependent outputs. Selecting the 19 mm trial must update both common pipes in the new revision while preserving the original 20 mm case.
- [x] **COM-04 · Bind measurements to the full design.** After CORE-03, compare the complete calculation revision, including product data, algorithm and controls. A changed catalogue or accepted diameter must invalidate stale comparisons. Keep measured, calculated and verified states distinct.
- [ ] **PRD-02 · Establish a verified product contract.** Include category, provenance digest, revision, effective dates, licence, units, validity envelope, verification evidence and BIM mapping. Distinguish manufacturer-verified, supplied, user, estimated, missing and synthetic facts. Reject ambiguous units, revoked records, unauthorized use and unsupported extrapolation.
- [ ] **RAD-02 · Close the radiator selection loop.** Use authorized performance and pressure-loss curves, connections, actual wall clearance, valves and preferences. Update resistance and recalculate after substitution. Exercise a low-temperature towel radiator and a rejected undersized emitter with a quantified deficit.
- [ ] **FLU-01 · Validate fluid properties.** Evaluate density, viscosity and heat capacity against authorized water and glycol data over declared temperature and concentration ranges. Test bounds and interpolation. Expose range violations and preserve a documented constant-property option.
- [ ] **THM-02 · Couple hydraulics and emission.** Iterate heat output, flow, fluid properties, pipe losses, adjacent-space exchange and mixing to explicit mass and heat tolerances. Compare downstream radiator inlet and output for a one-pipe bypass under full and partial load. Flag non-convergence.
- [ ] **BAL-03 · Calculate critical paths and valve settings.** Derive design differential pressure, control authority, residual pressure, actual manufacturer presets and manifold settings. Re-solve the whole system under design and partial load. Provide location, target, measured deviation and settings for each component.
- [ ] **GEN-01 · Add real operating boundaries.** Support generic pressure boundaries and selected plant equipment, pump speed curves, efficiency, available head, internal losses and minimum/maximum flow, temperature, pressure and fluid limits. Reject invalid operating points and verify a multi-pump duty case.
- [ ] **HYD-07 · Quantify hydraulic diagnostics.** Identify short circuits, excessive velocity or gradient, low source flow, insufficient differential pressure and controller range violations against supplied limits. Report component, actual value, limit, deficit, units and a candidate remedy. Test both sides of each limit.
- [ ] **HYD-05 · Establish the solver size and reliability envelope.** Benchmark the current dense method against a sparse alternative over cycle rank, flow reversal, near-zero branches and resistance scales. Agree target sizes, runtime and memory before changing the current 256-node, 384-link and 64-cycle limits. Publish failures as regression cases.
- [ ] **GEO-02 · Build independently checked floor geometry.** Add non-convex and curved rooms, holes, columns, fixed equipment, openings, exclusion and transit zones, movement joints and existing services. Bound tessellation error. Verify swept pipe clearances, bends, intersections and continuity on feasible and impossible fixtures.
- [ ] **UFH-02 · Connect multiple floor circuits.** After GEO-02, add manifold ports and leads, partitioning, double meander, bifilar spiral, contour, hybrid and variable-spacing candidates. Enforce installation depth, fixing constraints, port count and full pressure budgets. Recalculate each circuit as part of the network. Keep incomplete candidates under review.
- [ ] **STD-02 · Implement a reviewed rule profile.** Version jurisdiction, effective date, adoption, rule type, permitted reference, implementation and tests. Distinguish binding rules, product limits and advice. Exercise conflicting dates and absent licences. No profile may pass by default.

## P2

- [ ] **BIM-04 · Capture building and equipment context.** Extract rooms and MEP spaces, walls, windows, doors, floors, structural obstacles, relevant furniture, equipment, accessories and linked instances. Test transformed coordinates, duplicate IDs across links and unit conversions. Preserve original manufacturer families.
- [ ] **BIM-05 · Review and synchronize model changes.** Provide bidirectional highlighting, preview, approval, parameter updates, schedules and sheets. Detect stale revisions, preserve manual edits, support transaction rollback and incremental recalculation. Verify continuous floor-pipe geometry in the host without artificial fittings.
- [ ] **HYD-06 · Model mixed systems.** Represent separate fluid domains, multi-port transfer, generators, heat pumps, boilers, district interfaces, buffers, separators, mixing circuits, directional and pressure-independent valves, sensors and controls. Verify mass isolation, heat exchange, controller limits and Tichelmann, manifold and multi-temperature cases.
- [ ] **UFH-03 · Verify floor output and spatial comfort.** Include assembly and covering resistance, adjacent losses, local demand fields and surface temperatures. Compare curve estimates, mesh-refined 2D conduction and spatial simulation to reference results. Reject unmet loads and excessive temperatures under applicable project constraints.
- [ ] **ROUTE-01 · Route distribution pipes.** Generate coordinated routes with insulation, access, collision checks and connection restrictions. Preserve fixed segments during partial rerouting. Demonstrate feasible and blocked paths and explain the limiting geometry.
- [ ] **RAD-03 · Extend emitter types.** Include conventional and low-temperature radiators, assisted convectors and dual-fuel products. Check authorized hydronic, electric, alternating and simultaneous modes. Test forbidden combinations and never assume additive power.
- [ ] **PRD-03 · Add persistent product import.** Stage authorized VDI 3805, XML, CSV, workbook, API and family inputs. Validate multidimensional curves, interpolation, units and schema migrations. Quarantine invalid rows, preserve provenance and test reproducible import and revocation.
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
