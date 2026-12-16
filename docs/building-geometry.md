# Storeys, terrain and plan references

## Standalone workflow

1. Create a building project. In **Geschosse und Dach**, enter the ground-floor storey height and add basement, upper or attic levels. Their finished floor elevations are relative to the ground floor at 0 m. Negative elevations record basement depth relative to that datum. Enter the storey height separately from the clear room height.
2. Select flat, gable or hip roof. For a pitched roof record the pitch, vertical knee wall and number of dormers. These fields describe design intent. The current model does not generate roof surfaces, thermal boundaries or dormer solids from them.
3. Enter location and construction assemblies. Open **Grundriss** and choose the level above the plan. Each level keeps its own rooms, walls, openings, floor zones, manifold and underlay. Level identities remain fixed when a user renames a level or adjusts its elevation.
4. Choose **PDF / DXF / DWG / Bild laden**. Select a PDF page and calibrate it using two points and a known distance. Use the same calibration for a raster image. CAD import uses drawing units if present. For a unitless drawing, supply metres per drawing unit and verify a known distance on the plan.
5. For a sloping site, select an exterior wall and open **Geländekontakt**. Enter the terrain elevations at the actual wall start and end, relative to the ground floor. The wall card shows the gross areas bordering air and soil. Use separate wall segments where the terrain profile changes slope.

A project saves the imported PDF page preview or normalized CAD curves, scale, position, source file name and source digest in its `.lpfg`. Reopening it requires no original underlay. The 4 MiB project size limit still applies. Underlays use at most 1.5 MB per retained image or 25,000 CAD points per level. Replace a selected background or remove it from the level toolbar. Undo and redo cover committed project edits including calibration.

## Import coverage

| Format | Interpreted content | Boundaries |
| --- | --- | --- |
| PDF | Render the chosen page locally with PDFium. Both vector pages and scanned pages become calibrated raster references. | Password-protected files require an unlocked copy. Page contents are not inferred as room objects. |
| DXF | Model-space lines, supported polylines, arcs and circles via IxMilia.Dxf. | Text, external references, paper-space sheets, inserts and unsupported orientations are omitted. Explode relevant blocks and check the omission message. |
| DWG | Native ACadSharp reading, using supported model-space curves and drawing units. | Start with AC1014 through AC1032. Unsupported entities, blocks and external references require preparation in the authoring tool. |
| JPG and PNG | Scaled raster reference for manual tracing. | Read a known dimension from a suitable plan before using it as geometric evidence. |

The initial CAD underlay is aligned to the local top-left plan corner and projected to XY. It preserves dimensions and relative coordinates, not survey placement or CAD visibility semantics. The project keeps the source digest so a reviewer can identify the source version. Underlays themselves are separate from calculated geometry and IFC/DXF reference exports.

## Geometry and calculation boundary

The current floor workspace is planar. Storey base elevations give it a consistent vertical frame. `EnvelopeGeometry.SplitWall` computes a useful first 3D quantity without claiming a completed envelope model. For length `L`, base elevation `z₀`, clear room height `h`, and linearly interpolated terrain `g(t)` with normalized position `t` from 0 to 1, the gross soil area is the integral of `L × clamp(g(t) − z₀, 0, h)`. The code splits the integral where terrain crosses the base or top, then sums exact trapezoids. Gross air area is `Lh` minus the gross soil area. No opening area is deducted at this step.

The existing building calculator refuses a model containing multiple storeys, a pitched roof or explicit wall terrain. The single-level flat study still runs through the old calculation entry point. This prevents adding full roof and ground losses on every level, or deducting windows incorrectly where terrain and glazing overlap. The Bungalow remains a regression case for the original workflow.

## Target envelope contract

The next geometry increment needs positioned room volumes and oriented bounded surfaces with holes. Derive shared floors and ceilings from overlap between levels, reconcile one-to-many adjacencies, and retain separate outside, soil, heated and unheated boundaries within a wall. Planar profiles can cover simple geometry. Concave terrain, roof intersections and dormers need explicitly clipped polygons. Link every surface and opening to its original stable Revit or standalone identifier. Preserve source volume, surface area calculations, unit transforms and unresolved adjacency as reviewable facts.

Use those boundaries to calculate heating loads with a separately verified edition of the applicable German method. Soil contact area alone is insufficient for a ground heat-loss method. Validate roof and wall areas, opening deductions, levels and adjacency conservation before coupling to the heating load. A stylized 3D view can use the same geometry after those contracts exist. Revit remains the geometry authoring target for detailed BIM models.
