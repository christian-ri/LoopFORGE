# Floor layout checks

GEO-002/003, UFH-006/010. For a slanted contour the planner inscribes rectangles between successive vertex heights. Subdivision at four times the smallest proposed pitch is a search resolution only. In each band the most restrictive endpoint of each linear side bounds the entire panel. Remaining triangles contribute to room demand and have no installed output. Round contours can be sampled inside a boundary or outside a column using a maximum radial error in metres. The vertex budget is 100. A physical partition removes its width with conservative square caps. A non-orthogonal partition is covered by overlapping exclusion boxes. No subtraction of these footprints from ventilation volume is implied.

Large rooms reserve both grid routes first. A connected-component check only prunes unreachable ports. The existing final separation test remains in force. This is a bounded heuristic. A failed trial is not a proof of impossibility. The optional building installation record specifies outletPairs, minLeadDepthM, maxLeadDepthM, fixingPitchesM and evidence. The 40 mm grid and 60-pair search ceiling are preview restrictions. Physical port positions and bend clearance on the leads still require review. Partitions and sloping rooms require a corridor. No characteristic is inferred for a tighter perimeter.

The synthetic bungalow has a 150 mm characteristic and perimeter caps of 120 mm. The route is intentionally partial. It must not be used as evidence for an installation or a validated EN 1264 design.

## Automatic proposals

Choose **Zonen vorschlagen** in the surface editor. Supply widths, maximum perimeter pitch and number of pairs. The model stores the pair limit per storey. The planner requires a closed reviewed geometry, keeps all existing zones and only proposes a trunk where none exists. The search probes the usable floor and actual doors on the same grid as final leads. A successful two-lane probe reserves the path to the receiving room. Unreachable rooms are listed before acceptance. Exterior bands are clipped to clear panels on axis-aligned exterior walls. Each insertion subtracts previously occupied area. Slivers below the zone editor's 0.1 m side limit are omitted. Use the subsequent full routing check for all circuits. An available path to one room does not prove capacity for additional branches.

## Patterns and hydraulic loss

The desktop pattern chooser stores a pattern and reference per storey. Supply project-specific loss coefficients for a quarter and half turn. The original meander remains available without new data as a screening fixture. Alternative patterns use the same documented bore, wall clearance and minimum radius filters. They require a supplied assembly characteristic at the chosen pitch. A manufacturer must establish that it applies to the selected pattern.

GEO-004/006 and HYD-003. The double meander connects two opposing banks. The rectangular bifilar pattern winds in and out in concentric pairs. The hybrid uses an exterior pair and a meandering centre. A grid with even column count allows an adjacent inlet and outlet in a filled inner core. Insufficient lanes reject a candidate. Variable spacing between perimeter and interior panels requires matching characteristics for each pitch. A single mixed-pitch thermal characteristic is never inferred.

Round each orthogonal corner at half pitch. Consecutive turns with the same centre combine into a semicircle. The physical length includes circular lengths rθ, the segment losses sum the supplied coefficients and the network uses the same sum. The IFC and DXF drawing uses a maximum chord error of 0.1 mm. The native sweep uses the analytic arc midpoint. The four-by-four reference replaces twelve corner lengths of 0.2 m with twelve arcs of length π × 0.05 m. Test all orientations and multiple inner shapes for endpoint and tangent continuity.

## Paired feed search

Within a room, the panel furthest from the manifold is reserved first. Test both lead orders and compare combined grid length. If the assigned ends are inaccessible, reflect the panel and test the resulting terminals. Keep the actual inlet and outlet orientation with the selected coil. The search stores one best cost per grid cell including a turn preference. An alternative direction at that same cell can be lost. This procedure does not establish a global optimum.

On the unchanged synthetic bungalow the regression fixture produces 14 circuits. About 7.1 m² remain without a panel. A tighter perimeter still needs matching data. The example remains infeasible and no area is credited with output from an unplaced panel.

## Protected obstacles

GEO-003/005. Draw **Aussparung** to identify a column, opening, fixed appliance, movement joint or existing service. Draw the occupied envelope at actual size. A round column can be bounded conservatively with a square. Enter any additional project setback in millimetres. Zero adds no project setback. All kinds block both lead planes and the coil plane. No crossing or penetration detail is inferred. A shaft exclusion only describes pipe access. It does not change thermal floor area, ventilation volume or the wall model.

Expand each rectangular part of the footprint by the entered setback on all sides. Their union protects adjacent rooms as well. The original measured area stays visible and dashed outlines identify the protection. A corridor is mandatory for designs with obstacles. The proposal removes protected regions before placing new zones. Both final leads are clipped against protected rectangles and against solid wall intervals in local wall coordinates, excluding door and passage openings. This checks entire straight spans including terminal stubs. The existing 18 mm search buffer is a preview assumption. Tangency to an expanded forbidden box rejects a path. A separate bending and construction check remains necessary.

## Installation limits in Desktop

Use **Montagevorgaben ergänzen** next to the pattern selector. Supply allowable lead depths, the number of outlet pairs, the available fixing pitches and the project source. Separate the pitches in millimetres with spaces. Enter the actual depth in **Heizsystem bearbeiten**. The project limit applies independently on each storey in addition to the local outlet count. A pitch also needs a matching thermal characteristic. Removing the project profile restores the screening assumptions.

GEO-005/006. Optional coilBendRadiusM and panelClearanceM can tighten the existing preview minima of 60 and 65 mm respectively. These minima describe the synthetic study only. The pipe centre lies at least one outer radius beyond the required wall clearance. The 16 mm fixture therefore needs a 108 mm margin at a 100 mm clearance. At 150 mm pitch the tangent bends have 75 mm radius. A requirement of 76 mm disqualifies this pitch. The pressure ceiling applies to the actual total coil and lead path. Valve, manifold and source duty require the separate full distribution calculation.
