# Geometry and model exchange

For an editable building from IFC spaces, use [IFC building import](ifc-buildings.md). The following section covers the independent drawing workflow.

Open a drawing in **IFC & DXF**, or use [the CLI](delivery.md#reproduce-the-additional-studies). Geometry is stored as XYZ metres. The desktop displays a top projection. Review the warnings and elevations. Interchange is intentionally limited to the following subset.

| Path | Supported | Review boundary |
| --- | --- | --- |
| IFC input | STEP via xBIM, declared project length units, nested local placements, product IDs, types, names, polylines, simple indexed curves, geometric sets, selected extrusions, untrimmed swept disk axes, distribution ports and explicit references | No general solid kernel, mapped family instances, boolean operations, georeferencing reconciliation or automatic hydraulic attribution. Unsupported representations may leave metadata only. |
| IFC output | IFC4 annotation curves, local building placement, SI units, layer labels | Reference export only. Object semantics, relationships, product IDs and fittings are not reconstructed from segments. |
| DXF input | Model-space LINE, ordinary POLYLINE, LWPOLYLINE including bulge, ARC and CIRCLE with supported positive-Z orientation | Expand blocks first. Unsupported geometry is omitted with diagnostics. Set $INSUNITS or explicitly provide metres per unit for unitless input. |
| DXF output | ASCII AC1024 3D POLYLINE with layer names and metre units | Arcs become chords. Layer names are normalized. No block, paper-space or proprietary DWG export. |
| Ports | Hydraulic compilation requires the original connector snapshot plus an explicit [mapping](../examples/enrichment.json) with document, endpoint, junction and component data | Model proximity never creates a connection. Confirm reciprocal references and element ownership. Revit host work has a [separate procedure](../adapters/LoopForge.Revit2027/README.md). |

The CAD input limit is 128 MiB. The result is a subset of the source. Save a separate copy and retain the original. The preview loads files in memory. Use trusted drawings only. It is not designed to sandbox adversarial input.

## Routing

Indices in [route.json](../examples/route.json) start at 1 in the imported curve list. Review IDs before every run. Explicitly list each barrier and keep-out ring and the ordered anchors in metres. Only coplanar runs are supported. A closed boundary must be simple. An open exclusion blocks traversal and a closed exclusion also removes its interior. Any omitted object has no effect on the solution.

The routing graph merges a regular XY grid with the anchor coordinates. Dijkstra search stores the incoming axis and adds turnPenaltyM on changes. Each step must clear every listed segment by the outer radius plus insulation, clearance and 0.25 mm tessellation reserve. A second pass checks the simplified polyline and non-adjacent segments. Anchors are traversed in order. A blocked grid is not proof that no continuous route exists. Corners are unrounded. Do not infer fitting, partial rerouting or 3D collision approval.

The chord subdivision uses Δθ ≤ 2 acos(1 − ε/r) with ε = 0.00025 m and a smaller angular cap for small radii. Round-trip and independent tests are described in [verification](verification.md).

## From geometry to a verified length input

Choose an open curve and an existing pipe in **IFC & DXF**, then **Länge übernehmen**. This creates a new revision with the XYZ points, drawing name, source ID, layer and index. Project replay verifies the stored length to 10⁻⁸ m. Editing the length manually removes the geometry association. A closed room outline cannot become a pipe. The prior diameter choice is cleared. The calculation rechecks the full network. Confirm fitting and elevation assumptions separately.

The CLI equivalent is `loopforge length project.lpfg proposal.dxf 3 S-11 new-results`. The ID refers to the target in the project. Exports include pipes.ifc and pipes.dxf for associated lines only. The project records a geometry snapshot. There is no live model link. Confirm that multiple source drawings share coordinates before using the combined export.
