# Development state

## Current increment

Preview 0.10 restores standalone flat multi-storey heat-load screening and adds slope-aware wall losses, window reveal dimensions, top-down storey controls, a storey elevation diagram and less repeated 3D projection work. The floor workflow now supports disjoint orthogonal zones and three deterministic circuit objectives. Keep the numbered milestone sequence and acceptance criteria in [BACKLOG.md](BACKLOG.md).

## Decisions and blockers

- The shared load core distinguishes horizontal adjacency, outdoor exposure and soil. Result reports identify the screening method and preserve the original project snapshot.
- Roof slopes, dormers, open connections at differing setpoints and unverified case-specific boundaries need further thermal models. Independent DIN and EN reference validation remains open.
- Separate storey manifolds, autonomous generation of transit zones, arbitrary polygon obstacle routing and native Revit 2027 validation remain open.
- The current geometry increment retains old rectangular and layered Bungalow zones. New polygon zones require disjoint area, with touching edges allowed.

## Next actionable task

Step 3, UX-02. Implement and verify atomic recovery snapshots for building and detached network projects, including unsaved projects, intentional discard, external file revisions and a write interruption. Continue with the unresolved geometry and normative load acceptance criteria in steps 4 and 5.
