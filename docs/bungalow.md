# Bungalow heating study

Open **Bungalow planen** on the LoopFORGE home screen. Enter a site and review the assemblies on **Eingaben**. Draw or review rooms, walls, openings and heating zones in **Grundriss**. Open **Heizlast**, calculate the loads and use **Kreise auslegen** to add geometry and solve the manifold network. **Übersicht** lists room demand and coverage, **Raumdetails** breaks down losses and loops, and **Rohrnetz & Hydraulik** links the schematic, plan overlay, critical branch, pressure profile, thermal values and flow comparison. **Exportieren** writes DXF, IFC4 reference curves, SVG, a printable HTML report, the hydraulic graph and project data.

## Geometry and assumptions

The example reconstructs the dimensioned drawing against 13.662 m and 10.026 m outer measures, using separate axis scales. Numerical coordinates refer to the reconstructed vectors. The seven conditioned rooms use interior plan boundaries. The terrace is excluded. The right-hand lower room is a 24 °C bathroom. The northern secondary room, storage recess, utility room, opening heights and several interior boundaries are interpretations. The bathroom's shower and fixture strip, kitchen cabinets and other restricted areas reduce the active floor area. The source raster is kept separate from the public example.

All wall, glazing, ventilation and floor properties are assumptions. The bungalow site is unknown, and the example retains its assumed −10 °C outdoor design value. Record town, postal code, country, temperature and source for each real site. The BWP map publishes postal-code design temperatures. The documented API requires authentication. The app links to the map for manual entry. A room may instead use a documented external design load as the sizing target. The screening breakdown remains visible and the source travels with the project.

The drawing has reusable exterior and interior wall types with stable IDs, names, resistance and material layers. Each segment references its type and room or room pair. Openings reference a wall, offset, width, height, kind and U-value. The app subtracts the opening area from the wall and computes the opening contribution independently. Legacy outlines and room data remain readable. The workflow renders one storey at a time.

Supply and return leads use a 40 mm orthogonal grid with separate centreline reservations and a continuous spacing check on simplified traces. The distributor allocates paired slots along +X from the placement point. Paths use the designated corridors, the destination room and any eligible door apertures. Wall thickness and exclusions constrain routing. Reserved areas are removed from heating panels. The search is bounded and commits each pair atomically. Panels may split when full circuit length and pressure would exceed the limits. Perimeter zones set a maximum spacing for each affected panel. Unconnected areas are listed and excluded from capacity, graphs and pipe exports. Studies without corridor input retain clearly labelled schematic leads.

The lead grid tests spatial reservation at a conceptual routing plane. Pipe bends, insulation, floor depths, relative heights, fire separations, and product-specific clearance still require design and independent checking. A failed search is a reported gap rather than a proof that every routing alternative fails.

The sample uses a candidate distributor location in the central hall. Several positions were evaluated with the same room and zone data. The central placement connected more usable area than the sampled alternatives. Verify a real cabinet location and routing access on site. Open areas are outlined in the plan and use the `LF_UNROUTED` CAD layer.

## Calculations

- Room heat loss uses `A × U × ΔT` for opaque and glazed surfaces, `L × h × U × ΔT` for supplied interior partitions and `0.34 × n × V × ΔT` for ventilation. Opening areas are subtracted from the gross exposed wall. The layers use `R = R_boundary + Σ(d/λ)` and `U = 1/R`.
- This synthetic example reuses the UFH-10 regression curve for the 150 mm panel only. Transfer is to an ideal black enclosure at room setpoint without convection. The lower path is the synthetic UFH-10 water-referenced resistance. These limiting assumptions test the solver and are unsuitable for selecting real products. Living, hall and bathroom illustrate fixed-return capacity because the target cannot be achieved with this example system. Other rooms use demand-driven mode. Inspect shortfalls and uncovered areas.
- The router filters the candidate spacings of 120, 150 and 200 mm by the available characteristic and checks both orientations, with 65 mm wall clearance plus tube radius and a 60 mm minimum bend radius. It can split a rectangular panel when no candidate fits the limits. The room outline may consist of several rectangles. The chosen pitch and carrier path depend on the verified free floor area. An uncatalogued 16 × 2 mm tube, constant water properties and estimated minor losses define the study.
- Nominal loop flow follows from the upward and downward loads at the chosen water temperature spread. The closed hydraulic model uses the same pipe lengths, Darcy friction, bends and lead losses. The example reuses the synthetic HYD-09 mixed-network profile and two-metre header legs, with the symmetric HYD-09 test settings in descending order. These data are a solver exercise only. Inspect the flow error and thermal warnings before interpreting the results. Higher available output at full flow is shown separately from the design load. Excess in one room is not credited to another.

Professional design guidance and the role of product-specific operating curves are described by [BDH](https://www.flaechenheizung-bdh.de/publikationen/grundlagen/grundlagen-details/teil-3-die-raumflaechenintegrierte-flaechenheizung-kuehlung). Applicable room load methodology is described by [DIN Media](https://www.dinmedia.de/de/vornorm/din-ts-12831-1/316645651).

## Trace a plan or transfer a Revit room

**Gebäudestudie erstellen** opens an empty study. In **Eingaben**, load a JPG or PNG, select the two ends of a dimension line, and enter its length in metres. After one-axis calibration for a flat, proportionate raster, trace rectangles and mark exposed wall segments. Use the opening editor for window and door areas, choose the manifold position, and adjust room and thermal assembly values. A blank metre grid is also available. Baked-in skew, perspective and inconsistent scales need correction before using a raster. PDF and automatic wall or furniture recognition are outside this version. Save a study as `.lpfg`. Reopen older `.floor.json` studies and `.loopforge` hydraulic projects and save a new `.lpfg` copy. Reload and recalibrate separate reference imagery as needed.

The read-only Revit command exports selected, axis-aligned rooms or MEP spaces from one level. It uses finish boundaries and unbounded heights and preserves element identity and revision. Projects in different coordinate orientations, unusual heights, linked rooms and curved boundaries need review or a different geometry path. Thermally relevant parameters and exterior classification require manual input, and native Revit host validation remains open. See the [Revit adapter guide](../adapters/LoopForge.Revit2027/README.md).

The CAD exports are metre-based reference geometry with separate supply, coil and return traces and stable circuit IDs. The hydraulic JSON and GraphML represent connectivity. The IFC export uses annotations instead of authoring connected native Revit ducts or pipes.

## Remaining work in priority order

| Priority | Work | Acceptance check |
|---|---|---|
| P1 | Complete corridor routing and validate buildability | Resolve the bungalow's reported unconnected areas. Add alternative order and distributor selection, lead bend arcs, insulation, floor depth and actual joint crossings. |
| P1 | Validate heat output and hydraulic sizing | Load product curves and documented valve and pump data. Compare floor output, surface temperatures, pressure losses and room heat demand with independently calculated cases. |
| P1 | Verify Revit and transfer envelope data | Test on licensed Revit 2027. Transfer confirmed walls, openings, adjacent spaces and accessible thermal parameters with units and provenance. Retain explicit corrections in the study. |
| P2 | Broaden plan authoring | Add PDF pages as calibration backgrounds, editable polygons and exclusions, rotated and curved edges, and IFC space geometry. |
| P2 | Semantic BIM export | Export connected, identified pipes and manifolds with product and calculation links. Validate in target CAD and BIM tools. |

```sh
dotnet run --project src/LoopForge.Cli -c Release -- building examples/bungalow.floor.json artifacts/bungalow
```
