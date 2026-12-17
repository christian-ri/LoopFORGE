# Development state

## Current increment

Phase 3 includes LOAD-07 through LOAD-09. Reports distinguish the internal building balance from the room target sum and include assigned unheated spaces. The shared screening method accepts sourced room contributions. Independent German reference cases, climate validation, volume geometry and rule review remain open. Native Revit 2027 acceptance is deferred.

UFH-09 and UFH-10 add a sourced floor-system characteristic, forward circuit energy closure, a four-boundary CLI solve and fixed-temperature integration into storey design. The desktop stores the entered data with the room. Detailed exports retain the characteristic, receiving conditions and circuit point.

Preview 0.11 introduces a light project hub and a building workspace inside the application window. Geometry, heating load, emitters, hydraulics, optimization and output share the current project. Recent entries include buildings, and synthetic examples are available through help. UFH-08 enables circuit design per supported storey from the current heating-load inputs.

## Decisions and blockers

- The shared load core distinguishes horizontal adjacency, outdoor exposure and soil. Result reports identify the screening method and preserve the original project snapshot.
- Roof slopes, dormers, open connections at differing setpoints and unverified case-specific boundaries need further thermal models. Independent DIN and EN reference validation remains open.
- Joint network design across storeys, automatic transit zones, arbitrary polygon obstacle routing and native Revit 2027 validation remain open. Individual designed storeys retain independent results during the session.
- The current geometry increment retains old rectangular and layered Bungalow zones. New polygon zones require disjoint area, with touching edges allowed.

## Next actionable task

Preview 0.15 introduces single-level source capture and thermal boundary analysis. Verify the adapter in a licensed Windows host (BIM-02), including room visibility, boundary hosts, linked references and model changes. Continue BIM-08 with layer conductivities, hosted openings and vertical neighbour classification. The current review assumes an isolated flat-roof building on soil. Keep external targets available for other supported room studies.
