# Software requirements specification

## Scope and priorities

The current target is a German planner using Revit 2027 or the standalone app to review the building envelope, calculate room loads, size emitters and verify the resulting network. The original two-pipe workflow remains a hydraulic regression fixture. The [backlog](../BACKLOG.md) governs implementation order and open acceptance criteria.

Each implemented ID below also appears in the console test output. Paths without a prefix are inside `src/LoopForge.Core`. See [equations and references](engineering/mathematics.md) and [verification gates](verification.md).

| ID | Priority | Observable requirement | Module and evidence |
| --- | --- | --- | --- |
| BIM-G2 | P1 | Persist metric equipment settings across hosts. Generate distinct connector faces, count occupied and capped outlets separately and propagate the selected tube through routing, thermal eligibility and network losses. | [Type dimensions and port tests](../tests/LoopForge.Tests/EquipmentCases.cs), [assumptions](generic-equipment.md) and [host readback](../tests/Revit2027/NativeSmoke.cs). Native host gate outstanding |
| BIM-G1 | P1 | Generate six generic 3D assemblies from measured or explicitly illustrative geometry. Keep levels, connector directions, bore sizes and branch identities separate from manufacturer performance. | [EquipmentCases](../tests/LoopForge.Tests/EquipmentCases.cs) and mixed lab fixture. Native host gate outstanding |
| BIM-15 | P1 | Reject invalid shells. Retain the actual volume and upper and wall areas of supported faceted spaces. | [Faceted geometry](ifc-shells.md) · 28.8 m³ independent room |
| GEO-003/004/005/006, UFH-010 | P1 | Respect excluded and transit areas and project fixing limits. Preserve analytic lengths, bend radii, terminal directions and outlet capacity. | [Floor checks](p1-routing.md) · trapezoid, protected square, segment tangency, 75 mm turn, twelve corners and a blocked door |
| UFH-007 | P1 | Check local peaks independently of the mean result and decline evaluation when mesh changes exceed supplied tolerances. | [Temperature field](surface-field.md) · symmetric slab and isothermal equilibrium |
| HYD-007/009, HYD-07 | P1 | Report authority at target flow and actual violations separately. Preserve whole branches when grouping risers. | [PlantCases](../tests/LoopForge.Tests/PlantCases.cs) · 50 percent authority, crossed returns and reversed bypass |
| PLANT-002/003, FLU-001 | P1 | Respect exact supplied speed points and liquid ranges. Re-solve mixed secondary circuits. | [Local controls](local-controls.md) · 60 percent flow, integrated heat capacity and a 35 °C mixing case |
| EVD-01 | P0 | Track assumed, sourced and reviewed project inputs. Keep missing values and changed evidence visible and separate from calculated results. | InputEvidence · record replay, changed room ID, explicit zero, stale review, independent design digest |
| EVD-02 | P0 | Export German residential balancing transfer data with a permanent draft gate until independently validated. Separate targets, calculated flows, field declarations and review. | [Worksheet](evidence-and-procedure-b.md) · numerical head, VdZ mapping, stale inputs, thermal failure and native length consistency |
| BIM-14 | P1 | Import IFC spaces, storeys and associated elements into a separate editable building, retain source identity and require envelope review. | [IFC building import](ifc-buildings.md) · rotated metric geometry, clear faces, signed partition transfer, invalid data and LPFG replay |
| BIM-12 | P0 | Bind Revit geometry to room and host identities, invalidate dependent studies and preview refreshes into a separate copy. | ModelSync, ModelNotices · changed height, footprint, room identity, revision and independent volume |
| BIM-13 | P0 | Recheck every target and its prior value against the approved preview before any write. | ModelSync · changed identity, version, value, duplicate or missing target. Native host test pending |
| BIM-10 | P0 | Retain construction evidence and require review of whole U values, layers and uniquely located apertures. Reject changed evidence. | BuildingImport, BuildingReview · [one-level limits](revit-two-pipe.md) |
| UFH-009, THM-002 | P0 | Credit only placed area after routing. Keep idle loads off and distinguish capacity from demand-based branch duty. | Zero target, rejected panel and RAD-06 linear curves with separate return, flow and pressure checks |
| RAD-05 | P0 | Select identical parallel radiators per room and account for capacity and individual hydraulic resistance. | RoomHeatingDesign · two-unit analytical test |
| RAD-07 | P0 | Compare design temperatures across all levels at solved flow. Keep technical minima separate from qualified electrical demand. | [Temperature search](temperature-search.md) · 200 W, exact grid restrictions, discrete pump/valve points, missing map, invalid bounds and stale selection |
| RAD-08 | P0 | At fixed supply and room temperature select the lowest sufficient exact local grid output up to the project return. Expose remaining excess and infeasible points. | RoomHeatingDesign · synthetic logarithmic grid and mixed-emitter duty |
| RAD-06 | P0 | Retain distinct radiator positions per room, base heat loss, sizing allowance, useful floor credit and residual under changed water temperatures. Rank only in-range curves. | Mixed emitter fixture, LPFG replay, individual duties and branch identities |
| HYD-10 | P0 | Derive the building network only from specified two-pipe data, storey-specific lengths and placed branches. Keep original settings and distinguish imposed heat from feasible transport. | BuildingDistribution · analytical laminar reference, duplicate leads, cold return, local and exhaustive baseline |
| HYD-09 | P0 | Assemble direct and distributed two-pipe branches from actual lead lengths and explicit valve profiles, check conservation and separate numerical results from write approval. | TwoPipe · analytical symmetric header, mixed network, source overload, native gate pending |
| LOAD-08 | P0 | Separate internal building balance from external room targets and internal transfers. | BuildingHeatLoad · two rooms, override and incomplete envelope |
| LOAD-10 | P0 | Offer explicit synthetic room presets and distinguish open bridge and pickup terms from justified zero. | RoomDefaults, BuildingHeatReport · fixture comparison, omitted input, LPFG and HTML round trip |
| LOAD-09 | P0 | Replace outdoor or ground losses with sourced unheated boundaries. | BuildingGeometry and BuildingFloor · 70 W wall and partial slab |
| LOAD-07 | P0 | Replace effective ACH with explicit non-overlapping airflows and add sourced outdoor bridge and pickup terms once. | BuildingFloor · synthetic 30 K case, recovery endpoints and invalid values |
| BIM-09 | P0 | Transform one level of room and host evidence into shared, exterior and unresolved segments. Report net areas and exterior conductance. Reject stale insert revisions. | ModelEnvelopeAnalysis · two adjoining rooms, opening deduction, source replay and independent conductance check |
| REP-04 | P0 | Report consistent mixed-emitter coverage and shortfall. | RoomFloor · 600 W floor and 400 W radiator, partial coverage |
| UX-02 | P0 | Recover committed building and network changes as copies. | Desktop smoke · interrupted temporary file, external revision and discard |
| REV-01 | P0 | Invalidate stale designs and exports. | Desktop smoke · edit and failed redesign |
| VIS-07 | P0 | Derive the schematic, plan selection, critical path, pressure, thermal and comparison views from one two-pipe study. Expose engineering rules, inputs and selected results by stable ID. | DistributionPaths, BuildingGraph · unequal parallel loads with independent shared losses and mixing, SVG identity, native hit checks |
| VIS-06 | P0 | Mark problematic boundaries by room. | EnvelopeReview and desktop smoke · building-diagnostics |
| LOAD-06 | P0 | Detect incomplete and multiply assigned boundaries before publishing internal room estimates. | EnvelopeReview · missing face, interior room, external target and split panel |
| CORE-04 | P0 | Share checked loads and explicit storey selection across building entry points. | BuildingCalculation · two-level CLI and service comparison, native host under BIM-02 |
| CORE-01 | P0 | Preserve stable node and link IDs and parallel paths. Reject missing datum, disconnected or open circuits and unknown endpoints. | Model, Topology, Validation · invalid graph cases |
| CORE-02 | P0 | Reject unknown, duplicate or missing required JSON properties. Preserve signs and units on round trip. | Cli/Program · interchange tests |
| HYD-01 | P0 | Return signed Darcy and local losses over three flow regimes, including rest. | Hydraulics · Poiseuille, Colebrook and monotonicity |
| HYD-02 | P0 | Intersect pump curves with resistance, including selectable Kv. | NetworkSolver · analytic loop and reference valve |
| HYD-03 | P0 | Preserve mass and pressure closure under reordered links, reversed passive orientations and elevation changes. | Topology, NetworkSolver · randomized invariants |
| HYD-04 | P0 | Distinguish singularity and iteration exhaustion from a solved state. | LinearSystem · negative tests |
| BAL-01 | P0 | Search a finite set and solve the selected complete network again. Report target miss by component. | Balancing · independent two-pipe fixture |
| BIM-01 | P1 | Identify reciprocal piping connections, open and external ports. | Physical · synthetic snapshot. Revit host gate outstanding |
| BIM-07 | P0 | Bind a German building study to selected Revit 2027 rooms and reject a different document or changed room geometry. | BuildingReview · portable validation. Revit host gate outstanding |
| RAD-04 | P1 | Allocate one room heat demand between floor and radiator output. Respect the declared radiator curve range and preserve missing hydraulic data. | RoomHeatingDesign · independent arithmetic fixture |
| THM-01 | P1 | Compute mixed inlet temperatures in actual flow direction. Check source power and heat closure. | Thermal · analytical bypass |
| PRD-01, RAD-01 | P1 | Require origin and rights fields, respect declared excess-temperature range and available space. | Design · synthetic radiator screening |
| PRD-05 | P0 | Keep supplier tables outside source, project and distribution. Evaluate only matching local grid points. | Synthetic logarithmic reference, missing and wrong grids, intermediate point, serialized evidence and injection rejection |
| PRD-04 | P0 | Preserve local panel evidence and incomplete selections across LPFG handoff. Withhold radiator output until a complete curve is available. | PRD-04 · synthetic catalog draft round trip |
| OPT-01 | P1 | Compare candidate diameters, hydraulic power and scoped cost. Explain rejections. | Design · bounded enumeration |
| UFH-01 | P1 | Reject illegal spacing, bend radius or panel loss. Emit tangent arcs with continuous endpoints. | Floor · rectangular fixture |
| CLM-01 | P0 | A configured German PLZ lookup preserves source, location, retrieval time and design temperature offline. Reject different postal areas, malformed responses and service failure. | Application/GermanClimate · isolated transport and replay tests |
| CLM-03 | P0 | Provide exact offline postcode lookup with attributable derived values and no temperature for an unknown postcode. | Application/LocalClimate · independent published city checks and project replay |
| GEO-03 | P1 | Preserve per-level plan data, prevent overlapping elevation ranges and split gross walls into air and soil areas. Refuse heat calculations for unresolved complex envelopes. | Core/BuildingLayout · analytic split and replay |
| GEO-05 | P0 | Preserve simple room polygons, split and classify shared walls, reject overlap, preserve openings on a valid single host and keep wall thickness out of floor panels. | Core/RoomContour, RoomWalls and BuildingGeometry · independently checked polygon, split host and clear-area tests |
| GEO-06 | P1 | Derive storey bases by chaining heights from the ground datum and propagate linked room heights without replacing explicit values. | Core/BuildingLayout · multi-level analytic tests |
| VIS-05 | P1 | Preserve per-level plan framing across edits and share plan, rotating 3D wall geometry and elevation modes. | Desktop/FloorStudyPlan, BuildingView · packaged inspection and smoke |
| CAD-01 | P1 | Keep a calibrated reference independent of the source file. Respect drawing units and page selection. | Exchange/Dwg, Desktop/PdfPlan · native DWG round trip and packaged PDF smoke |
| LOAD-04 | P0 | Keep floor and ceiling surface areas balanced between storeys, report omitted thermal inputs and export screening results with source. | BuildingHeatLoad · analytic staggered footprints and report replay |
| LOAD-05 | P0 | Calculate soil and air wall terms separately from the wall profile and reject openings that intersect grade. | BuildingGeometry · analytic wall and buried glazing case |
| UFH-08 | P1 | Design a supported level from its checked heating load and explicit downward boundary where required. Preserve the complete building project in scoped export. | BuildingFloor.DesignStorey · two-level thermal and hydraulic reference checks |
| UFH-17 | P0 | Solve individual returns and design flows from useful targets, with sourced emission and surface exchange. | Synthetic two-panel 40/30/20 °C case, black enclosure, pure convection and impossible targets |
| UFH-18 | P0 | Replace covered slab transfer once on both sides. | Six square metres of a twelve square metre slab, signed closure |
| UFH-019 | P1 | Offer local, revision-checked floor curves or manual input. Separate active and perimeter limits, reserve lead paths and exclude blind areas. Require explicit acceptance of any screening boundary. | SurfaceCatalogCases · synthetic reference flux, energy, two-pitch routing, geometry, source integrity, local rebinding and changed assumptions |
| UFH-09 | P0 | Close the forward water energy balance with a sourced floor characteristic, a sourced downward boundary and pipe resistance. Solve four circuit boundaries and reject extrapolation and infeasible targets. | SurfaceCircuit · analytical logarithmic means, piecewise-linear enthalpy and laminar pressure |
| UFH-10 | P0 | Persist optional system characteristics per room. Require a matching pipe, cover, pitch, temperature range and an explicit downward boundary during placement. Export the circuit inputs and the calculated point. | BuildingFloor.DesignStorey · Bungalow round trip, analytical output, branch flow comparison and rejected cover mismatch |
| UX-07 | P0 | Provide a five-step building guide with automatic revision-safe refresh and direct expert access to the same project and calculation. | [Guided planning](guided-planning.md) · 200 W, partial design, mixed heating, storey changes and Desktop smoke |
| UX-03 / UX-04 | P0 | Provide a single project window with usable recent entries, workspace navigation, contextual editing and preferences. Keep active building and selected storey across views. | Desktop/Studio and Program native smoke |
| UFH-06 | P1 | Preserve polygon zones and reject positive overlaps for newly authored zones, then compare circuits on the same constrained model. | BuildingGeometry, BuildingCircuitVariants · area, pitch, length and pressure checks |
| LOAD-02, UFH-04 | P1 | Reproduce an independent heat-loss sum. Compare building room loads, bounded coil paths, nominal branch flows and IFC/DXF round trips. | BuildingFloor, BuildingExport · synthetic reference and bungalow fixtures |
| LOAD-03 | P1 | Preserve wall and opening IDs. Use typed wall assemblies and deduct glazed and door areas. Paired rooms have equal and opposite heat transfer. Documented external loads drive selection without modifying the screening estimate. | BuildingGeometry · analytical fixture |
| UFH-05 | P1 | Exclude reserved routing areas from heated panels, apply perimeter spacing and divide panels under length and pressure constraints. Require distinct, reserved supply and return lanes for routed circuits. Report disconnected areas. | BuildingFloor and LeadRouting · connected and isolated route fixtures |
| BIM-06 | P1 | Preserve orthogonal room boundaries including holes for a one-level building study. | RoomGeometry and Revit adapter · portable geometry check, host gate open |
| VIS-01, REP-01 | P1 | Preserve every connection in SVG. Reproduce numerical results across report languages. | Cli/Graphics, Report · CLI integration |
| EDIT-01, EDIT-02 | P0 | Open a blank draft, preserve open paths and IDs across saves, create, split, reconnect, remove and undo edits. | Application/Drafts, Desktop/Program · portable tests and packaged smoke path |
| VIS-03, VIS-04 | P0 | Show all components, synchronize selection and settings, distinguish signed supply, return and shared paths. Layout changes keep the same engineering revision. | Application/Schematic, Desktop/NetworkCanvas · two-pipe, reversed, stagnant and bypass tests |
| CON-01, COM-01 | P1 | Group independent work by stage, reject cycles, retain unverified field status. | Planning · explicit dependency fixture |
| COM-02 | P1 | Match measured flow to a calculation mode and network digest. Flag deviations separately. | Commissioning · changed revision test |
| STD-01, VAL-01, IP-01 | Release gates | Review all active rules, independent validation and distribution rights. | Registers and reviewer records required before release |

## Gaps, conflicts and controls

| Concern | Current resolution | Evidence still needed |
| --- | --- | --- |
| Physical topology does not identify hydraulic laws | Keep external port graph separate from enriched calculation inputs. | Tagged fixtures for multi-port equipment, linked files, edits and conflicting IDs |
| Directed graph versus physically reversible flow | Use an arbitrary incidence orientation. Restrict final pump points. | Direction-specific valve and check-valve data |
| Design load versus delivered heat | Label imposed withdrawals and capacity screening separately. | Coupled room, emitter and control benchmark under part load |
| Global objectives versus tractable search | Bound cycles and candidate count. Report dominance only among screened alternatives. | Target network sizes, hardware, precision, performance budget and failure policy |
| Installability versus incomplete building geometry | Restrict panel previews and block sign-off. | Obstacle semantics, installation tolerances, material curves, access, fastening and lead-in constraints |
| International scope versus limited rights | No automatic rule selection or protected tables. | Jurisdictions, legal dates, funding case types, licences and professional signatories |
| Product independence versus trusted performance | Version synthetic data separately. Restrict interpolation and reject missing provenance. | Import rights, independent curve tests, unit dictionary and revocation path |
| Reproducibility versus model privacy | Local execution, explicit export, input hash, no cloud service. | Retention, revision lineage, access roles, signing and redaction policy |
| Open release versus possible inventions | Local research pending IP review. | Contribution terms, owner licence approval, separate marks and disclosure decision |

Out of scope for this version are electrical design, funding eligibility, legally binding compliance, real-site settings, automatic BIM modification, product selection for purchase and pressure-test procedures.
