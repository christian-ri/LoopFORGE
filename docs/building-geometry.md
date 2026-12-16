# Storeys, terrain and plan references

## Standalone workflow

1. Create a building project. In **Geschosse und Dach**, enter the ground-floor storey height and add basement, upper or attic levels. Their finished floor elevations are relative to the ground floor at 0 m. Negative elevations record basement depth relative to that datum. Enter the storey height separately from the clear room height.
2. Select flat, gable or hip roof. For a pitched roof record the pitch, vertical knee wall and number of dormers. These fields describe design intent. The current model does not generate roof surfaces, thermal boundaries or dormer solids from them.
3. Enter location and construction assemblies. Open **Grundriss** and choose the level above the plan. Each level keeps its own rooms, walls, openings, floor zones, manifold and underlay. Level identities remain fixed when a user renames a level or adjusts its elevation.
4. Choose **PDF / DXF / DWG / Bild laden**. Select a PDF page and calibrate it using two points and a known distance. Use the same calibration for a raster image. CAD import uses drawing units if present. For a unitless drawing, supply metres per drawing unit and verify a known distance on the plan.
5. For a sloping site, select an exterior wall and open **Geländekontakt**. Enter the terrain elevations at the actual wall start and end, relative to the ground floor. The wall card shows the gross areas bordering air and soil. Use separate wall segments where the terrain profile changes slope.

A project saves the imported PDF page preview or normalized CAD curves, scale, position, source file name and source digest in its `.lpfg`. Reopening it requires no original underlay. The 4 MiB project size limit still applies. Underlays use at most 1.5 MB per retained image or 25,000 CAD points per level. Replace a selected background or remove it from the level toolbar. Undo and redo cover committed project edits including calibration.

## Draw the room and review the generated walls

1. Under **Grundriss → Raumkontur**, click successive corners. Close on the first corner or press Enter. Use **Kontur ändern** on a selected room to replace its outline. Esc cancels the draft.
2. With **Fangen** enabled, the pointer snaps to existing corners, room and wall edges, supported CAD lines and nearby horizontal or vertical alignment. The displayed marker indicates the exact point used. Wall axes define the sketch reference. Set wall thickness by editing the wall assembly layers. The plan renders the model width at the current scale.
3. Contours split wherever a room starts or ends along a common edge. A fully shared segment produces one interior wall, and the exposed remainder produces exterior walls. Confirm the proposed types. A geometry edit can move a hosted opening to a shorter wall segment when the whole opening remains on it. If a split would cut an opening or change soil contact, the editor asks for resolution before applying the edit.
4. Choose **Fenster**, **Tür** or **Durchgang** and click two ends on a host wall. Both clicks must be within its capture region, and the second stays locked to the original wall. Edit width, height, position and window sill in the opening form.
5. For a wall that stops partway across a large room, draw a **Teilwand** within the room. It can extend to the room height or end below the ceiling. For two separately named areas with a fully open connection, select the shared wall and choose **Offene Raumgrenze**. A physical wall with a gap uses a bounded **Durchgang**.

The drawing and results views share a plan, an orbitable wall and storey preview, and an orthographic elevation. Select the storey in the same toolbar. Plan zoom, pan and fitted bounds are separate for each level and survive switching views. Use **Einpassen** to refit geometry explicitly. The spatial view uses wall thickness and opening dimensions. Detailed roof, glazing, terrace and stair solids remain outside the preview.

New projects chain floor elevations from the ground datum. With chaining enabled, raising the ground storey moves all levels above it. Basements stack downward from zero using their own heights. Imported or existing projects can retain explicit elevations. New rooms inherit the host storey height by default. **Raumwerte** allows a documented geometric override for the clear room height. Changing a height checks that existing openings still fit.

A room separation line and a physical wall are different geometry objects. LoopFORGE uses that distinction for open plans, analogous to the use of [room separation lines in Autodesk Revit](https://help.autodesk.com/cloudhelp/2026/ENU/RevitLT-ArchDes/files/GUID-6B8BDC71-D0A4-4ABA-8561-34F7AD6BAB55.htm).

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

The single-level flat study uses the existing screening entry point. The new polygon sketch supplies its exact axis-based footprint area and wall lengths. Orthogonal polygons project into the existing rectangular circuit planner. The planner excludes half the modeled wall thickness on the room side and then applies its existing pipe constraints. Diagonal polygon rooms can supply screening loads, while automatic circuits require orthogonal routable panels. A standalone physical partial wall can be displayed within a room. Circuits for that configuration remain blocked pending obstacle routing.

The standalone heating-load action uses the shared screening engine for supported flat-roof storeys and explicit sloping wall terrain. Pitched roofs, openings intersecting ground and open connections between different indoor setpoints produce actionable diagnostics. Circuit planning uses the selected storey, its documented downward boundary and its assigned manifold. Exact routing requires supported orthogonal geometry. See [building calculations](engineering/building-calculation.md) for calculation boundaries. The Bungalow remains a regression case for existing .lpfg projects.

The storey dialog orders entries from above to below and includes an elevation diagram. Selecting a storey in the diagram moves focus to its height field. In the plan, selecting a wall exposes the opening width, clear reveal height and lower and upper elevations relative to the finished floor.

## Target envelope contract

The next geometry increment needs positioned room volumes and oriented bounded surfaces with holes. Derive shared floors and ceilings from overlap between levels, reconcile one-to-many adjacencies, and retain separate outside, soil, heated and unheated boundaries within a wall. Planar profiles can cover simple geometry. Concave terrain, roof intersections and dormers need explicitly clipped polygons. Link every surface and opening to its original stable Revit or standalone identifier. Preserve source volume, surface area calculations, unit transforms and unresolved adjacency as reviewable facts.

Use those boundaries to calculate heating loads with a separately verified edition of the applicable German method. Soil contact area alone is insufficient for a ground heat-loss method. Validate roof and wall areas, opening deductions, levels and adjacency conservation before coupling to the heating load. A stylized 3D view can use the same geometry after those contracts exist. Revit remains the geometry authoring target for detailed BIM models.
