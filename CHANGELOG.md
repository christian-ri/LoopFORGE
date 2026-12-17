# Change log

## 0.15.0-preview.1 · Thermal envelope review

- Add single-level room discovery and host inventory to the Revit adapter source. Native verification remains open.
- Analyze shared and exterior boundaries, identify unresolved segments and review provisional inputs in the desktop app.

## 0.14.0-preview.1 · Project recovery and design review

- Recover committed desktop edits as a separate document.
- Highlight affected room edges, guard exports after changes or failures and share room capacity and deficit calculations.

## 0.13.0-preview.1 · Building validation

- Review room boundaries and report missing, overlapping and incorrectly assigned wall segments.
- Share checked room loads and storey design across desktop, CLI and Revit command code. Native Revit acceptance remains open.

## 0.12.0-preview.1 · Coupled floor circuit design

- Add a sourced floor characteristic, separate upward and downward power, a closing water energy balance and pipe pressure loss.
- Add four circuit operating boundaries to the CLI. Accept documented fluid tables for temperature, flow and useful-power cases.
- Assign optional room characteristics in the desktop design workspace and retain the complete circuit calculation with the building study.

## 0.11.0-preview.1 · Project studio and floor-by-floor circuit design

- Added a light project hub with empty building templates, recent buildings and a single building workspace with persistent navigation and inspector preferences.
- Added room heat overlays, synchronized selection and focused plan and hydraulic views.
- Enabled per-storey circuit design from checked heating loads and sourced downward boundary inputs. Reviewed reports identify their storey scope.

## 0.10.0-preview.1 · Storey heat loads and polygon heating zones

- Restored heating-load screening for supported multi-storey flat-roof buildings, including signed shared floor and ceiling transfer and slope-aware exterior wall terms.
- Added a standalone heat-load report, top-down storey editing and elevation preview, visible reveal dimensions and cached 3D projection.
- Added disjoint orthogonal heating zone polygons and three bounded automatic layout objectives.

## 0.9.0-preview.1 · Room contours and building views

- Added point-to-point room sketching, reference snapping, automatic shared and exterior walls and wall-hosted openings.
- Added material-width walls, open separators, partial walls and distinct passages.
- Added linked elevations and room heights, an orbitable wall and storey preview and an outside elevation.

## 0.8.0-preview.1 · Offline climate and storey planning

- Bundled versioned DWD-derived climate data for local German postcode lookup, with source and licence attribution.
- Added persistent PDF, DXF, DWG and raster underlays and editable basement, upper and attic storeys with preliminary roof information.
- Split gross exterior wall area at a linear terrain profile. Multi-storey and complex envelope projects remain separate from the current single-level heating calculation.

## 0.7.0-preview.1 · Climate lookup and building review

- Added the optional German postal-code lookup for configured BWP deployments, manual entry and offline snapshot replay.
- Added undo and redo for committed building edits and warnings for unresolved floor layout areas and schematic leads.
- Documented climate provenance, building and emitter equations, routing, hydraulics and remaining acceptance gates.

## 0.6.0-preview.1 · German building workflow

- Made building planning the default for new projects and kept the hydraulic workspace as an explicit tool.
- Added mixed floor and radiator coverage with a documented, bounded radiator curve per room.
- Added a Revit 2027 heating command prototype with read-only model capture, snapshot matching, calculation in Revit and report export.

## 0.5.0-preview.1 · Staged building design

- Start with site and assembly input, then open a dedicated drawing surface, check loads and design floor circuits.
- Create identified interior and exterior wall types with compound layers, and place typed room walls, windows and doors in the plan.
- Record documented external room design loads alongside the calculated screening loads.
- Draw perimeter, exclusion and lead zones. Reserve individual supply and return lanes, split panels under length and pressure constraints, and report unconnected areas.

## 0.4.0-preview.1 · Building heat and floor circuits

- Added the dimensioned bungalow, editable thermal assumptions and room calculations.
- Added raster calibration, manual room capture and floor heating design, overview and hydraulic views.
- Added coherent IFC/DXF reference traces, HTML, GraphML and machine-readable study results.
- Added a Revit rooms and spaces export prototype. Native Revit host verification remains open.
- Save and export projects as `.lpfg`. Existing `.loopforge` and `.floor.json` inputs remain readable.

## 0.3.0-preview.1 · Standalone network editor

- Replaced the automatic example with a project home, recent files, a blank draft and an optional heating circuit template.
- Added a graphical editor with five two-port tools, junctions, reconnection, splits, inline devices, drag, pan, zoom and undo/redo.
- Linked the diagram, table and inspector. Added flow arrows, supply/return tracing and seven scalar overlays.
- Added atomic saves for drafts, stale file checks and a layout-independent calculation revision. Regenerated the synthetic reading fingerprint for this version.
- Added portable editor checks and native packaging tests. [Editor guide and remaining priorities](docs/editor.md).

## 0.2.0-preview.1 · Engineering preview

- Added native desktop packaging, a shared application layer and offline project replay.
- Added IFC and DXF reference exchange, planar routing, reviewed port mapping and a host selection prototype.
- Extended balancing, thermal coupling, product evidence, slab, manifold, transfer, load, field and work studies.
- Added workbook, CSV and GraphML exports. See the [delivery review](docs/delivery.md) for the limits of each implementation.

## 0.1.0-preview.1 · Unreleased

- Added the LoopFORGE solution, case format, mathematical notes, governance, synthetic benchmarks and local CLI.
- Implemented closed-network hydraulics, finite valve balancing, fixed-load thermal mixing, radiator screening and pipe alternatives.
- Added panel geometry studies, work scheduling, revision-linked measurement comparisons, SVG diagrams and printable reports with English and German labels.
- Added portable regression checks and CI configuration. Included an optional, host-unverified Revit 2027 port exporter.

No public release, regulatory validation, product validation or real-site approval is implied.
