# LoopFORGE 0.3 · standalone editor

The macOS and Windows apps share the same project and graphical editor. A Revit installation is optional. This is an engineering preview with synthetic starting data. Review equipment, operating conditions, loss coefficients, dimensions and elevation before interpreting any result.

## First project

1. **Meine Projekte** starts empty on first launch. Choose **Neues Projekt**, name the project and select **Leeres Rohrnetz** or **Einfacher Heizkreis**. The second choice creates a closed six-component circuit. **Atelier 01 ansehen** opens a separate two-branch demonstration only when selected.
2. On the canvas choose a component. Click the start and end, or drag from one to the other. Each tool creates a two-port component. Clicking a circle connects to that junction. Use another tool to continue. Right-click cancels a connection. Esc returns to selection.
3. For an empty network try a source, a pump, a supply pipe, a valve, a radiator and a return pipe. Connect each component's start to the preceding end. Finish at the first open circle. The pump arrow gives its forward direction. Select a symbol to switch the endpoints with the arrow button.
4. Choose **Beides** for the schedule below the drawing. A symbol or row opens the same inspector. Change values and select **Übernehmen**. Esc discards a pending edit. **Kennwerte** expands additional inputs. Click an empty spot or the settings icon for fluid properties, name and target tolerance.
5. Drag a symbol or node to reposition it. Drag empty space to pan. Zoom at the pointer or use the ± buttons. The corners icon fits the view. The network icon recomputes the layout. **Position is schematic**. Review pipe lengths and node elevations independently.
6. Select a free pipe and use **Rohr teilen** to create a branch point or insert a device. Connect the new junction to another part of the circuit to form a return path. Splitting halves length, loss coefficient and any declared UA. Check the actual distribution. Pipes with CAD or BIM references are excluded from this shortcut.
7. Select a junction and use **Lösen** to detach an endpoint. Drag an open circle onto a junction to reconnect it at the target elevation, or change **Von / Nach** in the inspector. A shared node carries the elevation of all its incident endpoints. Select a component and use the bin or Delete to remove it. Only orphan nodes disappear. Undo and redo retain up to 100 changes in this window.
8. The desktop attempts to solve closed networks on edit. Open ends remain orange and drafts stay saveable. Check any diagnostics. **Berechnen** uses the current mode. **Abgleichen** searches the available valve settings. A topology edit switches back to the starting settings. The report button requires a current result. The status summarizes the run and **Nachweise** lists issues.
9. Save a project before closing or switching. **Speichern als** supports a separate copy. The first save of an imported JSON network creates a project. Recent files contain up to twelve local names, paths, times and component counts. The × button forgets a path and leaves the file in place. Drawings and measurement evidence remain separate.

Use Cmd on macOS and Ctrl on Windows with N for new, O for open, S for save, Shift+S for save as, Z for undo and Shift+Z for redo. The desktop stores the exact layout with the project. Rearrangement alone preserves the calculation revision. Old projects without a layout receive an automatic arrangement.

## Reading the drawing

The default supply and return view traces signed flow from the source outlet and back from its inlet, stopping at thermal boundaries. Warm orange denotes supply, blue denotes return and purple denotes a shared path. Grey is unclassified or stagnant. Boundary components use dark ink. The labels show signed flow in L/h. The other seven overlays show flow, inlet temperature, outlet temperature, heat, upstream pressure, pressure drop and velocity. Each scalar scale spans the currently available values. A dash denotes unavailable data. The colors encode values without judging compliance. In a draft the arrows show input orientation and labels show starting data.

## Delivery checklist

| Priority | Feature | Verification |
| --- | --- | --- |
| P0 · done | Start without a project, new, open, recent, save and save as | Packaged startup and file replay, conflict and recent-list checks |
| P0 · done | Native schematic, selection, zoom, fit and pan | Native canvas tests and compact window render |
| P0 · done | Five tools, junctions, connections, open drafts, splitting, deletion, undo and redo | EDIT-01, EDIT-02 and desktop smoke path |
| P0 · done | Linked schematic, schedule, inspector and invalidation | VIS-03, VIS-04 and desktop replay after editing |

## Open work in order

| Priority | Deliverable | Acceptance condition |
| --- | --- | --- |
| P1 | IFC and DXF plan editing | Snap pipes to reviewed plan geometry, manage units, layers and floors, and update the same network in all views. Today a reviewed curve can supply the length of one existing pipe. |
| P1 | Product and assembly library | Filter by dimensions, medium and performance. Maintain verified data sources, define custom presets and reuse assemblies without importing JSON. |
| P1 | Large diagrams and comparison | Route crossings and labels in dense meshes, add multi-selection, search, area selection, critical paths, fixed scales and side-by-side variants. |
| P1 | Project resilience | Add crash recovery, autosave checkpoints, revision browsing and relinking of external drawings. Current save is explicit. |
| P2 | Revit round trip | Verify the existing read-only commands in Revit, then compare versions and preview changes before a reversible write. |
| P2 | Building model and routing | Coordinate levels and risers in 3D, check fittings and clearances, and reroute affected paths. |

External gates remain open for licensed Revit host validation and fixtures, independent engineering verification, data and distribution rights, Windows publisher signing and Apple notarization. See the [engineering backlog](../BACKLOG.md) for all engineering IDs and [function map](function-map.md) for the application boundaries.
