# Development state

## Current increment

RAD-06 adds a building, room and emitter tree in Revit, separate radiator positions in both editors, a room sizing allowance and temperature-specific capacity filtering. Desktop room names, setpoints and emitter edits invalidate results while retaining an existing envelope review. Geometry and boundary changes still invalidate that review. The previous synchronization fix has been confirmed by the user. Native placement of multiple models and actual-flow control remain open.

BIM-07 · Desktop retains the original numeric value of unedited inputs. The Revit replay check also accepts a legacy G10 display round trip for a matching room and revision when the height differs by exactly one adjacent binary64 value. This accounts for display rounding without adding a construction tolerance. The room outline, element and revision checks remain exact. Portable checks and the Desktop smoke test passed. Native replay remains to be confirmed.

[Local catalog](docs/local-catalog.md) · Revit and Desktop share a searchable panel index and read-only source browser. LPFG retains incomplete selections without assigning thermal credit. Manufacturer data stays outside Git. Product qualification and live Revit acceptance remain open.

The [one-level two-pipe lab](docs/revit-two-pipe.md) connects Revit and Desktop via LPFG with evidence checks. Users confirmed room capture and load calculation on the earlier build. This revision adds emitter choice, construction proposals, distribution profiles, generic family generation, flex routing, discrete balancing and separate LF parameter writes. Placement and write-back await licensed native acceptance on disposable models.

The Revit 2027 adapter now registers a native ten-panel LoopFORGE tab through one application manifest. It reuses the room capture, project revision check, load and emitter services, port export and reviewed selection. Placement and write-back are separate opt-in commands. Release compilation against 27.0.4.412 succeeded with MSB3277 warnings for Microsoft.VisualBasic and System.Drawing. The user confirmed ribbon startup and file capture/reload with four rooms. The journal recorded 13 wall segments, 7 inserts, no open edges and a separate invalid network snapshot. The revised dialog supports offline German postcode lookup and explicit envelope review. A synthetic BIM-09 WPF smoke test outside Revit exercised calculation and invalidation. Retest inside Revit with model changes, piping selections and theme changes under UX-06 and BIM-02.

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
