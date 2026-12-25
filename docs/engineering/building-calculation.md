# Building calculation and review

This document describes the Germany building preview in the standalone app, the Revit 2027 prototype and the CLI. All three execute the same `BuildingFloor.Calculate` entry point. The equations below describe a steady-state screening calculation and a geometric and hydraulic design preview. Standards validation, manufacturer product verification and installation approval require separate evidence.

## Workflow and inputs

| Step | Planner action | Result and checks |
| --- | --- | --- |
| 1 · Project and climate | Create a building project or open a `.lpfg`. Confirm the site, design outdoor temperature and source. | See [climate lookup and offline replay](../climate.md). A changed input invalidates the displayed result. |
| 2 · Envelope and plan | Review layers and surface resistances. Draw the rooms, assign wall types and place windows and doors on their wall IDs. Enter room height, setpoint and effective air changes. | Room and heating polygons are represented as unions of disjoint axis-aligned rectangles on one level. PDF pages, DXF and DWG curves and JPG/PNG images can be retained as calibrated references per storey. The load screening action supports flat multi-storey projects with supported vertical and soil boundaries. See [geometry and limitations](../building-geometry.md). Revit capture preserves the supported orthogonal geometry with identity and revision fingerprints. |
| 3 · Heating load | Run **Heizlast berechnen**. Compare room loss terms. Assign an external room design load and source where available. | The external value drives emitter sizing for that room. The screening estimate remains visible for comparison. |
| 4 · Floor and radiator design | Set water temperatures, active rectangles, perimeter pitches, excluded footprints, lead corridors and manifold location. Enter radiator share and verified curve data where applicable. | Inspect **Übersicht** for load and coverage, then **Raumdetails** for the contributing terms, layout and each branch. Inspect unplaced areas even when modeled capacity is sufficient. |
| 5 · Hydraulics and export | Open **Hydraulik** and inspect the parallel floor branches. Export the same study to a new folder. | The HTML/JSON record the results and assumptions. GraphML describes the floor manifold. DXF and IFC4 contain reference traces with IDs for walls, openings, zones and pipe paths. |

See the [German Revit workflow](../german-revit-workflow.md) for snapshot handoff and [building fixture](../bungalow.md) for the synthetic inputs. CLI reproduction from the repository root:

```sh
dotnet run -c Release --project src/LoopForge.Cli -- building examples/bungalow.floor.json artifacts/bungalow
```

## Room load

[BuildingFloor](../../src/LoopForge.Core/BuildingFloor.cs) and [BuildingGeometry](../../src/LoopForge.Core/BuildingPlan.cs) evaluate the following terms using metres, watts and kelvin differences. Temperatures displayed in Celsius can be subtracted directly for these differences.

- A homogeneous layer contributes `R_layer = d / λ` in m² K/W. The total assembly resistance adds the supplied boundary resistance and all layer terms. Assembly transmittance is `U = 1/R`.
- A typed wall begins with length times height. An interior party wall uses the lower of the two room heights. The net opaque area subtracts opening areas. Each opening contributes its own `U × width × height`. The external terms use `T_room − T_out`; walls between heated rooms use `T_room − T_adjacent` and appear with opposite signs in the two rooms. Legacy exterior faces and partitions use the global properties where the current plan rules permit them.
- Roof loss uses `A_room (T_room − T_out)/R_roof`. Ground loss uses `A_room (T_room − T_ground)/R_ground`. Both use the room footprint. This ground term represents conduction to the user-supplied boundary temperature.
- The airflow term uses `0.34 × A_room × h × n × (T_room − T_out)`, where `n` is the effective air-change rate in h⁻¹. The coefficient uses volumetric heat capacity in Wh/(m³ K). The preview does not derive infiltration, airflow balance or heat recovery.
- Room screening output is the sum of all signed terms clamped at zero. The dashboard aggregates selected room targets. A validated building heat-load procedure may require aggregation rules beyond that sum, especially with differing setpoints, ground contact, thermal bridges, ventilation systems, adjoining unheated spaces or heating-up requirements.

LOAD-02 and LOAD-03 verify the arithmetic against independent sums and cancellation of transfer between rooms. The generic scenario calculation has a separate LOAD-01 test with user-defined bridge and ventilation terms. Neither test establishes completion of [DIN/TS 12831-1](https://www.dinmedia.de/de/vornorm/din-ts-12831-1/316645651).

## Multi-storey load screening

`BuildingHeatLoad.Calculate` projects the same project into each level. It finds touching floors by storey elevation and computes shared slab area from intersections of disjoint orthogonal room panels. A shared area contributes `U × A × (T_room − T_neighbour)` with equal and opposite signs in the two rooms. The U-value is an explicit project input and is required where the two setpoints differ. Remaining ceiling area uses the outside roof assembly. The base at or below ground datum uses the modeled ground boundary. Exposed upper-floor area requires a separate underside U-value. Rooms without geometry, unsuitable slab contours and unresolved U-values produce diagnostics without partial success.

For a typed exterior wall with explicit linear terrain, the area below grade uses the project soil temperature and the remaining opaque part uses the design outdoor temperature. Each opening is checked against local grade using its sill and width. A buried opening is unresolved. Same-temperature connected open rooms have zero transmission across that interface in the screening model. Connections at different setpoints require an airflow model. The exterior ventilation input still applies in each room. Pitched roofs and dormers need resolved roof surfaces.

The HTML and JSON export reports the screening sum of room targets, with source and an accompanying project file. It is not normative building aggregation. For CLI replay use `loopforge heatload <project.lpfg> <new-directory>`.

## Zones and circuit generation

Draw heating, perimeter, exclusion and lead zones point by point. New zone polygons use right angles and may share edges. Positive-area intersections are rejected during editing. Each valid orthogonal shape decomposes into disjoint panels. Explicit heating polygons replace the default active floor in their room and combine with separate perimeter polygons. Previously saved rectangular zones retain their existing priority.

In **Heizflächen**, select a level and then **Kreise auslegen**. The design uses the current level's calculated room loads, including any documented external override. Each storey has its own manifold and hydraulic solve. For an upper or suspended floor, enter the documented temperature below the heating plane and the effective downward resistance in **Einbaubedingungen**. The lowest ground-supported level may reuse the project soil temperature and ground resistance. Downward power is `A × max(0, T_water,mean − T_below) / R_down`. The circuit reference checks downward output and resulting design flow independently of the shared-slab heat-load case. The report names its level and keeps the full building with its source inputs.

**Varianten vergleichen** runs the bounded circuit search independently for shortest pipe, reduced pipe pressure loss and maximum modeled output. All candidates use the same zone and project limits. The comparison shows heat shortfall, unplaced area, total pipe length and peak pipe loss. Applying a choice saves its objective with the project.

1. Start with designated room heating rectangles. Subtract the intersections with exclusion and transit rectangles. Keep the remaining disjoint strips. Split at perimeter rectangles and use the smallest applicable pitch cap in overlapping capped zones. A cap applies to pitches offered to the affected pieces.
2. Distribute the floor design target by the ratio of each piece area to the active room area. Try offered pitches and both axis orientations. A meander uses straight lanes and tangent semicircular U-bends of radius `pitch/2`. Lane centres start after the wall allowance plus half the pipe outer diameter, and centre the residual transverse width. A panel must fit two or more lanes. With `N` lanes and straight length `s`, its centreline length is `N s + (N−1) πr`.
3. With lead zones defined, the deterministic search gives the most distant access points first use of the lanes. An orthogonal 40 mm grid runs within corridor rectangles and the destination room. Walls block movement except at door portals. The search uses an 18 mm buffer for boundaries and 26 mm pairwise segment separation for routed leads. It tries nearby manifold port pairs, preserves reserved grid cells and checks path spacing before reserving both leads. Without corridor zones, the leads are schematic polylines. Lead polylines have no bend rounding and the search does not model complete three-dimensional installation clearances.
4. Circuit length is the coil centreline plus both lead polylines and one depth allowance on each lead. Candidates must fit the configured total length and pipe-pressure limits and room surface temperature limit. The feasible candidate with the least unmet panel target wins, breaking ties on shortest length. A rejected piece can split along its longer side up to three times. Remaining rejected pieces are marked as unrouted. A legal candidate can still have insufficient output.

The preview uses a 16 mm outer diameter, 12 mm bore, 7 µm roughness, 65 mm wall allowance and 60 mm minimum curve radius. The values describe the model. The pressure and length limits apply to all of the selected pipe length including both leads. UFH-01/04/05 cover bends, continuity, partitioning and isolated corridors. Contact around holes, leads near coils, real manifold access, actual pipe bending and vertical coordination still need additional validation.

## Thermal output and coverage

Let `T_mean = (T_supply + T_return)/2`. For a floor piece of area `A` and pitch `p` in metres:

| Quantity | Current calculation |
| --- | --- |
| Upward resistance | `0.105 + R_finish + 0.065 + 0.35 p` in m² K/W. The fixed terms and pitch multiplier are screening approximations. |
| Upward heat | `A max(0, T_mean − T_room) / R_up` in W |
| Surface temperature | `T_room + 0.105 × P_up/A` in °C |
| Downward heat | `A max(0, T_mean − T_ground) / R_ground` in W |
| Floor design flow | `(P_up + P_down)/(ρ c_p (T_supply − T_return))` in m³/s |

The room floor reserve is upward capacity minus the selected load. In a combined room, the floor credit is capped at the assigned share of the load. The radiator targets the remaining positive load. A supplied characteristic gives `P_ref (ΔT_mean/ΔT_ref)^n` within its documented interval, with return warmer than the room. A missing or out-of-range curve leaves unresolved capacity. The radiator design flow uses the smaller of radiator capacity and remaining demand. Optional supplied resistance gives `Δp = k Q²`. A missing resistance leaves the value blank. Radiators are currently assessed alongside the floor manifold and do not enter its graph. See RAD-04 and [German Revit workflow](../german-revit-workflow.md).

## Hydraulics and balancing

For volumetric flow `Q`, pipe internal diameter `D`, dynamic viscosity `μ` and density `ρ`, compute `v = 4Q/(πD²)` and `Re = ρ |v| D/μ`. Pipe drop is `(f L/D + ΣK) ρ v|v|/2` in Pa. The Darcy factor is `64/Re` at or below 2000, uses Colebrook at or above 4000, and blends the two smoothly in between. The loss is zero at rest. The model uses `K=0.45` per modeled coil bend, and divides a total fixed lead allowance of 3 between inlet and outlet. Routed lead bends also receive the model bend coefficient. [General hydraulic derivations, equations and references](mathematics.md) document signs, pressure datum, pump and valve laws and the solver.

The building graph compiles each branch into a valve, inlet, coil and outlet between shared headers. A constant reference pump uses the largest pipe loss plus 3,000 Pa. Each ideal valve is sized by inverting the `Kv` relation for the residual pressure at design flow. The continuity and energy equations are solved again for the graph. The graph illustrates nominal design flow and pressure allocation. It does not specify a real pump, preset or measured result. The preview emits no manifold solve when there are zero circuits or more than 60. The detached network editor has its own balancing path that evaluates supplied discrete settings and re-solves the accepted candidate.

Read `m³/s × 3,600,000` as L/h and `Pa / 1,000` as kPa. The water-property assumptions, routing limits, coverage and unresolved cases travel with the saved input and result. Run the [verification plan](../verification.md) for regression evidence. Elevation changes, near-zero and reverse flows belong to the separate network suite. For construction-grade floor output and spacing, independent product and design evidence is required. [BDH floor design guidance](https://www.flaechenheizung-bdh.de/publikationen/grundlagen/grundlagen-details/teil-3-die-raumflaechenintegrierte-flaechenheizung-kuehlung)

## Coupled circuit with a supplied characteristic

In **Heizflächen**, select the room and add **Systemkennlinie**. Enter the source and assembly, spacing, floor-cover resistance, upward flux at the stated logarithmic excess temperature, exponent and valid excess-temperature interval. Repeat for other documented spacings. The integrated router currently uses 16 × 2 mm pipe. A candidate must match its pitch, pipe dimensions and the room floor-cover resistance. Use **Einbaubedingungen** to enter the sourced temperature and effective resistance from the pipe plane to the lower boundary, including on the ground level. Supplies and returns follow the current project temperatures. A room with an assigned characteristic requires a match. Existing rooms without characteristics retain the screening calculation described above. The computed average floor-temperature estimate uses the existing 0.105 m²K/W surface film assumption. Local peak temperature and product temperature limits require independent checks.

A uniform panel uses the supplied fit `q_up = q_ref × (ΔT_lm / ΔT_ref)^n`. The two terminal excesses relative to the room are `T_supply − T_room` and `T_return − T_room`. Their logarithmic mean is `(x − y) / ln(x / y)`. Its equal-excess limit is `x` and its limit at zero terminal excess is zero. Useful power is `A × q_up`. The lower boundary uses its own excesses relative to `T_below` and `Q_down = A × ΔT_lm,below / R_down`. The sourced resistance must represent the path from the pipe plane. The separate building-envelope U-value is an input to the heat-loss study.

Water power is `ṁ × ∫ cp(T) dT` between return and supply. The fitted curve is applied only inside its declared temperature interval. Return must be below supply and at or above both receiving temperatures. This model describes uniform, forward heating at steady state. Unheated lead pipe is included in pressure loss and excluded from thermal power. With an optional fluid grid the solver integrates piecewise-linear heat capacity exactly at the selected concentration, converts inlet volume flow with inlet density and evaluates pipe loss at mean water temperature and the corresponding mean volumetric flow. The Darcy method and transition band follow [the existing hydraulics model](mathematics.md). Series resistance represents explicitly supplied quadratic losses at mean flow. The storey graph retains its ideal reference pump and valves.

Use `loopforge surface examples/surface-circuit.json artifacts/circuit.json` for the supplied synthetic CLI case. The four modes use the same set of input data and report temperatures in K, pressure in Pa, flow in m³/s, mass flow in kg/s and powers in W.

| Mode | Boundary value | Dependent result |
| --- | --- | --- |
| `ReturnTemperature` | Return temperature in K | Mass and volume flow |
| `SupplyVolumeFlow` | Inlet volume flow in m³/s | Return temperature from the energy balance |
| `TargetUsefulPower` | Upward power in W | Return temperature and required flow |
| `AvailablePressure` | Available differential pressure in Pa | Return temperature and flow at constant fluid properties |

Inverse modes bracket the curve-valid return temperatures and bisect the boundary residual. Targets outside that bracket return an infeasible diagnostic. A valid pressure or power root must satisfy an absolute tolerance of 10⁻⁷ Pa or W plus a relative tolerance of 10⁻⁸ against the target. For a fixed flow the energy residual uses the same absolute tolerance in W and the larger endpoint thermal output for the relative term. Zero water spread is singular. Variable-property pressure solving requires further validation.

UFH-09 independently checks both logarithmic means, exact linear enthalpy intervals and the analytical laminar pressure drop. UFH-10 verifies document replay, room-level characteristic selection and nominal graph flow. Source metadata preserves supplied evidence for review. Published manufacturer data and independently checked examples are needed to qualify assemblies and obtain validation against [DIN EN 1264-2](https://www.dinmedia.de/en/standard/din-en-1264-2/332537063).

## Envelope review and storey selection

Desktop, CLI and the Revit heating command use BuildingCalculation.Calculate before design. The checked method requires a sourced site, valid assemblies and openings, and the supported horizontal boundary model. It splits straight segments at incident endpoints using the existing 1e-8 m contour tolerance. Two rectangle edges from the same room cancel at an internal seam. Every remaining interval needs one matching physical boundary with the correct owner and neighbour. Internal free partitions do not close a room. The first fault per affected room includes the storey, room ID and segment endpoints in metres. Correct the geometry and recalculate.

A documented external load can supply a room target despite a missing wall. The internal estimate is suppressed in the report and the JSON loss is null. The synthetic Bungalow explicitly enables allowApproximateEnvelope for its legacy rooms with length-only partitions. These warnings remain visible and the estimates are provisional. This exception is unavailable for contour or Revit rooms. Older incomplete projects need boundary corrections or documented external loads. Draft previews and low-level analytical methods remain available for geometry editing and isolated tests.

Use `loopforge heatload building.lpfg output` for all levels and `loopforge building building.lpfg output --storey U` for a selected level. The latter requires an explicit ID for multi-storey inputs and retains the entire source project. Revit capture supports one level. Flat roof, terrain, contact, opening and U-value restrictions still apply. Geometric coverage cannot detect a real window omitted from all inputs or establish that a declared assembly matches the building.

## Recovery and result validity

The desktop writes a versioned snapshot under the platform local application data directory in LoopFORGE/recovery after committed building or detached network changes. Each active document uses a unique file. The writer flushes a temporary file before renaming it. Startup ignores temporary files and active sessions. A recovered project opens as an unsaved copy. Saving, returning to the saved revision or explicitly discarding changes removes the working snapshot. Unconfirmed form values and unfinished drawing gestures are outside the saved model.

Changing a building invalidates its studies. A failed design clears the affected result and blocks its export. A changed source file requires reopening or saving a copy. The room-boundary control highlights the selected room's affected edges. A dashed red segment and exclamation mark indicate a missing, duplicated or misassigned boundary. Non-geometric issues use the input and status messages.

The floor target is the room target times the floor share. Credited floor output is capped at this target. Radiator contribution is limited to the remaining target and available radiator power. Mixed capacity uses credited floor output plus available radiator power. A floor-only design retains actual floor capacity for surplus reporting. Coverage divides capacity by the positive room target. Zero targets have no coverage percentage. The deficit is the positive part of target minus capacity. Partial routing, schematic connections and missing hydraulic solutions require review even when the thermal target is met.

### Room load inputs

LOAD-07 extends LOAD-02 using the same stationary heat balance and air capacity. In the room editor, record the source or assumption for the additional inputs. Omit loadInputs to keep the original calculation. All entries are finite and nonnegative. Missing provenance, invalid numbers and recovery outside 0–100 percent invalidate the input.

- For outdoor bridges enter the room share of conductance in W/K, for example the sum of linear coefficients times lengths and point conductances. Exclude effects already included in assembly values. Multiply by the signed indoor minus outdoor temperature difference. Soil and internal bridges are outside this term.
- Optional split flows replace the entire volume times air-change term. Supply two disjoint outdoor streams in m³/h. The first includes unrecovered infiltration. For the balanced stream, recovery removes the entered fraction of its sensible load. Add the first flow to the remaining equivalent flow and multiply by 0.34 Wh/(m³ K) and the outdoor temperature difference. The stored ACH stays available when switching back. No airflow sizing or interaction model is implied.
- Add independently specified heating-up watts once before the room clamp. A documented external target still replaces the complete estimate. Room sums do not establish simultaneous building demand.

Synthetic check at 30 K with 5 m³/h untreated and 40 m³/h balanced at 75 percent recovery gives 15 m³/h effective and 153 W. At 2 W/K bridges add 60 W. With 75 W pickup the three terms total 288 W. These are arithmetic checks only. LOAD-01 still requires licensed method review and independent examples.

### Internal building balance and unheated spaces

LOAD-08 uses conservation of energy over the conditioned building boundary. Sum signed outdoor, ground, unheated-space and bridge terms over all rooms. Exclude all paired room transfers (including slabs). Add the sensible ventilation terms. Clamp this sum at zero for steady demand. For total demand add all specified pickup powers to the signed sum before clamping. This assumes simultaneous operation and independent outdoor flows, without zone diversity. Separately report the sum of nonnegative room targets including any external replacements. Never substitute those replacements into the internal balance. Checked studies with envelope warnings suppress the balance. Use CalculateChecked for reviewed output. The low-level Calculate method does not inspect envelope completeness.

LOAD-09 applies the existing LOAD-03 conductance law to a prescribed constant buffer temperature. For a full wall use (gross area minus inserts) / wall resistance plus the sum of insert U times area. Multiply by room minus buffer temperature. For example, a 10 m² wall with R = 2 m² K/W and a 2 m² window with U = 1.5 W/(m² K) gives 7 W/K or 70 W at 10 K. This term replaces outdoor wall and insert losses together. Terrain and shared walls are mutually exclusive with this assignment. Keep the assigned source when splitting a wall.

After deducting heated slab overlaps, an optional buffer above or below replaces the entire residual area on that side. Use the project roof assembly for the ceiling and ground assembly for the floor. Check that the selected assembly actually represents this boundary. A fully covered side, missing source or temperature outside the existing project range of −60 to 80 °C is invalid. Underfloor circuits over a buffer require separate heating-plane boundary data. No temperature is inferred from the unheated volume. The model does not resolve several buffer temperatures on one residual face.

These tests exercise energy accounting, not a normative procedure. The [German national supplement](https://www.dinmedia.de/de/vornorm/din-ts-12831-1/316645651) and the underlying European method require a separate edition-specific review. Outstanding work includes zone airflow and infiltration, ground coupling, derived buffer temperatures, heating-up and bridge selection, building simultaneity, non-flat envelope geometry and independent verification.

### Emitter screening baseline · UFH-009, RAD-001–003, THM-001/002

Keep the gross design load and emitter demand distinct. For the existing uniform ground or exposed-floor screening term, a preview uses the eligible heating area. After routing, use the sum of placed panel areas divided by room area, capped at one. Unplaced areas retain their losses. No credit applies to external loads or radiator-only rooms. This area approximation does not resolve partial slab contacts, heat arriving in another room or circuit energy closure. Report capacity separately from requested duty. A zero target schedules no heating, with zero flow, undefined return and no coverage ratio.

For the synthetic RAD-06 case, the design target is 1,100 W and credited floor output is 650 W. Linear manual curves with 500 and 1,000 W ratings at 50 K split the residual 450 W into 150 and 300 W. Both need 15 K mean excess. At 45 °C supply and 20 °C room temperature the arithmetic characteristic gives 25 °C return. At 1,000 kg/m³ and 4,000 J/(kg K) the two design flows are 1.875 and 3.75 × 10⁻⁶ m³/s respectively. These targets are conditional on curve validity and do not verify hydraulic delivery. Manufacturer grid points are never interpolated.
