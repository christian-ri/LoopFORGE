# Bungalow heating study

Open **Bungalow planen** on the LoopFORGE home screen. Select **Heizlast** to review the room calculations, then **Kreise erzeugen** to add geometry and solve the manifold network. Select rooms from the plan or the overview. **Raumdetails** shows wall, opening, roof, ground, adjacent room and ventilation losses. **Hydraulik** shows the branch sequence from supply to return. **Exportieren** writes the plan as DXF, IFC4 reference curves and SVG, a printable HTML report, the hydraulic graph, and input and result JSON.

## Geometry and assumptions

The example reconstructs the dimensioned drawing against 13.662 m and 10.026 m outer measures, using separate axis scales. Numerical coordinates refer to the reconstructed vectors. The seven conditioned rooms use interior plan boundaries. The terrace is excluded. The right-hand lower room is a 24 °C bathroom. The northern secondary room, storage recess, utility room, opening heights and several interior boundaries are interpretations. The bathroom's shower and fixture strip, kitchen cabinets and other restricted areas reduce the active floor area. The source raster is kept separate from the public example.

All wall, glazing, ventilation and floor properties are assumptions. Review actual assembly layers, design outdoor and ground temperatures, infiltration, adjacent room boundaries and usable areas before applying the study to a building. The annotation about draft status travels with export results. The assumed lead routing connects each coil to the manifold at a different depth from the heating plane. Crossings, risers, installation space, joint positions and lead isolation remain project checks. The workflow renders one storey at a time.

## Calculations

- Room heat loss uses `A × U × ΔT` for opaque and glazed surfaces, `L × h × U × ΔT` for supplied interior partitions and `0.34 × n × V × ΔT` for ventilation. Opening areas are subtracted from the gross exposed wall. The layers use `R = R_boundary + Σ(d/λ)` and `U = 1/R`.
- Floor output is an area-average estimate at arithmetic mean water temperature. The series resistance upward contains an assumed surface film of 0.105 m²K/W, the specified finish, and an empirical screening allowance of `0.065 + 0.35 × pitch_m` m²K/W for the slab and spread. It is not a manufacturer characteristic curve. The average floor-surface check follows from the film drop. Downward loss uses the assumed slab resistance and ground temperature. Ground heat transfer and slab losses are estimates, not a normative treatment.
- The router checks both orientations at 120, 150 and 200 mm pitch in the example, with 65 mm wall clearance plus tube radius and a 60 mm minimum bend radius. It can split a rectangular panel when no candidate fits the limits. The room outline may consist of several rectangles. The chosen pitch and carrier path depend on the verified free floor area. An uncatalogued 16 × 2 mm tube, constant water properties and estimated minor losses define the study.
- Nominal loop flow follows from the upward and downward loads at the chosen water temperature spread. The closed hydraulic model uses the same pipe lengths, Darcy friction, bends and lead losses. Ideal valve Kv values represent branch resistance at a common differential of the largest branch pipe loss plus 3 kPa. The model omits actual valve presets, pump curves and distribution accessory losses. Higher available output at full flow is shown separately from the design load. Excess in one room is not credited to another.

Professional design guidance and the role of product-specific operating curves are described by [BDH](https://www.flaechenheizung-bdh.de/publikationen/grundlagen/grundlagen-details/teil-3-die-raumflaechenintegrierte-flaechenheizung-kuehlung). Applicable room load methodology is described by [DIN Media](https://www.dinmedia.de/de/vornorm/din-ts-12831-1/316645651).

## Trace a plan or transfer a Revit room

**Gebäudestudie erstellen** opens an empty study. In **Eingaben**, load a JPG or PNG, select the two ends of a dimension line, and enter its length in metres. After one-axis calibration for a flat, proportionate raster, trace rectangles and mark exposed wall segments. Use the opening editor for window and door areas, choose the manifold position, and adjust room and thermal assembly values. A blank metre grid is also available. Baked-in skew, perspective and inconsistent scales need correction before using a raster. PDF and automatic wall or furniture recognition are outside this version. Save a study as `.lpfg`. Reopen older `.floor.json` studies and `.loopforge` hydraulic projects and save a new `.lpfg` copy. Reload and recalibrate separate reference imagery as needed.

The read-only Revit command exports selected, axis-aligned rooms or MEP spaces from one level. It uses finish boundaries and unbounded heights and preserves element identity and revision. Projects in different coordinate orientations, unusual heights, linked rooms and curved boundaries need review or a different geometry path. Thermally relevant parameters and exterior classification require manual input, and native Revit host validation remains open. See the [Revit adapter guide](../adapters/LoopForge.Revit2027/README.md).

The CAD exports are metre-based reference geometry with separate supply, coil and return traces and stable circuit IDs. The hydraulic JSON and GraphML represent connectivity. The IFC export uses annotations instead of authoring connected native Revit ducts or pipes.

## Remaining work in priority order

| Priority | Work | Acceptance check |
|---|---|---|
| P1 | Route buildable leads and verify crossings | Doorways, manifold ports and routing corridors connect to both ends of each coil. Verify bend radii, joint crossings, pipe separation and insulation. |
| P1 | Validate heat output and hydraulic sizing | Load product curves and documented valve and pump data. Compare floor output, surface temperatures, pressure losses and room heat demand with independently calculated cases. |
| P1 | Verify Revit and transfer envelope data | Test on licensed Revit 2027. Transfer confirmed walls, openings, adjacent spaces and accessible thermal parameters with units and provenance. Retain explicit corrections in the study. |
| P2 | Broaden plan authoring | Add PDF pages as calibration backgrounds, editable polygons and exclusions, rotated and curved edges, and IFC space geometry. |
| P2 | Semantic BIM export | Export connected, identified pipes and manifolds with product and calculation links. Validate in target CAD and BIM tools. |

```sh
dotnet run --project src/LoopForge.Cli -c Release -- building examples/bungalow.floor.json artifacts/bungalow
```
