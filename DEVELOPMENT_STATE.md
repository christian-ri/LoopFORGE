# Development state

## Current increment

UFH-09 and UFH-10 add a sourced floor-system characteristic, forward circuit energy closure, a four-boundary CLI solve and fixed-temperature integration into storey design. The desktop stores the entered data with the room. Detailed exports retain the characteristic, receiving conditions and circuit point.

Preview 0.11 introduces a light project hub and a building workspace inside the application window. Geometry, heating load, emitters, hydraulics, optimization and output share the current project. Recent entries include buildings, and synthetic examples are available through help. UFH-08 enables circuit design per supported storey from the current heating-load inputs.

## Decisions and blockers

- The shared load core distinguishes horizontal adjacency, outdoor exposure and soil. Result reports identify the screening method and preserve the original project snapshot.
- Roof slopes, dormers, open connections at differing setpoints and unverified case-specific boundaries need further thermal models. Independent DIN and EN reference validation remains open.
- Joint network design across storeys, automatic transit zones, arbitrary polygon obstacle routing and native Revit 2027 validation remain open. Individual designed storeys retain independent results during the session.
- The current geometry increment retains old rectangular and layered Bungalow zones. New polygon zones require disjoint area, with touching edges allowed.

## Next actionable task

The [December review](BACKLOG.md#next-acceptance-cases--p0) starts with LOAD-06. Reproduce a room with just one assigned wall through the shared core, desktop, CLI and Revit command. A missing boundary must identify the room and prevent an apparently complete internal estimate. Verify a corrected room and a documented external target. Then consolidate the calculation paths (CORE-04) and the displayed and exported result state (REP-04).

Begin acquiring independent German load cases, floor-system and fluid evidence (UFH-11) and licensed Revit host access in parallel. The current analytical circuit tests cover synthetic inputs. Real-system validation, a common operating point and the editable circuit table remain open.
