# Planning milestones for Germany and Revit 2027

Reviewed against `f61184f` (0.6.0-preview.1). The [backlog](../BACKLOG.md) holds stable IDs and closure criteria. The planned sequence follows the data needed by each downstream result.

| Milestone | Repository baseline | Acceptance criteria for the next increment |
| --- | --- | --- |
| 1 · Architecture | Both interfaces call `BuildingFloor.Calculate`. Desktop workspace code owns UI, edits and snapshots together. Revit 2027 remains outside the portable solution. | Share revision navigation between both desktop editors. Preserve their existing calculations and project format. Build and verify portable references. |
| 2 · Workflow | Home offers building and detached hydraulic projects. Building tabs guide inputs, drawing, loads and results. Network edits have undo and redo. Building edits lack revision navigation. | Undo and redo committed building edits with keyboard and buttons. Clear stale results and preserve save conflict checks. Follow with recovery and fewer modal edits. |
| 3 · Climate, building and load | Manual climate metadata, typed wall assemblies, raster tracing and orthogonal rooms on one level. A screening heat-loss calculation and external load override. The raster calibration is session-local. | One explicit PLZ lookup with source and offline replay. Prove rejected responses cannot replace a climate input. Release a DIN method only after independent validation. Follow with durable calibrated drawing references, PDF/DXF underlays, levels and geometry fixtures. |
| 4 · Emitters and network | Bounded meander and lane search, ideal manifold, separate radiator output and optional branch loss. | Verify pipe sweep, crossings, bends and actual manifold terminals. Compile both emitter types into one stable network with supplied characteristics and verify solved flow, heat output and balance on independent references. |
| 5 · Revit | Read-only extraction and study review with file transfers, stable snapshot checks and limited geometry. | Build and test against an exact Revit 2027 update. Extract and trace an enclosed model with openings, assemblies and linked transforms. Add a native wizard and in-model diagnostics before considering transactional write-back. |
| 6 · Distribution | Portable preview archives and short-lived CI artifacts. | Sign, notarize or validate installation and uninstall on each OS as applicable. Provide persistent authorized release artifacts, version checks and managed climate access. |
| 7 · Verification | Console regression suite, independent Python hydraulic comparison, preview smoke runner and a host checklist. | Keep these gates on each increment. Add independent DIN cases, measured routing and solver scale tests, native desktop usability checks and a recorded Revit host run. |

## End-to-end acceptance

A planner starts with a German project or selects Revit spaces. Each input shows a source or assumption. The planner reviews thermal boundaries, calculates a room and building load, checks emitter coverage, follows each supply and return path, and reviews balance and unresolved diagnostics. The report and exchange files identify the same revision. A stale input invalidates dependent results. Engineering validation and installation approval remain separate evidence.
