# LoopFORGE function map

This map describes the **0.2.0-preview.1** desktop and command-line programs at [c7c756b](https://github.com/christian-ri/LoopFORGE/tree/c7c756bb1641a56396a31bb3f3739c9e7e81c977). It separates implemented operations, experimental host commands and the proposed editor. Desktop labels below follow the German UI.

## What opens in the desktop app

The application starts with the built-in **Atelier 01** study. The window holds one active calculation and an in-memory history. Choose **Öffnen** to load another project or network. A drawing opens separately. Start a new file from a complete network definition or a reviewed import. There is no blank-project command, graphical topology editor, project library or automatic reopening of the last session in this build.

```mermaid
flowchart TD
    Demo["Atelier 01"] --> Project
    File["Saved .loopforge project or network JSON"] --> Project
    BIM["Revit export or IFC ports"] --> Map["Reviewed mapping JSON"]
    Map -->|Verify references and characteristics| Project
    CAD["IFC or DXF drawing"] -->|Choose curve and existing pipe| Project
    CAD -->|IFC ports if present| Map
    Header["Manifold definition"] -->|Compile a separate network| Project
    Project["Active project"] --> Calc["Check network and solve operating point"]
    Calc --> Net["Rohrnetz · table and component details"]
    Net -->|Edit operating data or change balancing| Project
    Calc --> Compare["Varianten · compare pipe and emitter choices"]
    Compare -->|Accept bore and recalculate| Project
    Calc --> Review["Nachweise · checks, readings and work"]
    Review --> Export["Report folder"]
    Calc --> Export
    Panel["Heizfläche · independent panel"] -->|Optional study| Export
    Project --> Save["Save as .loopforge"]
    Export --> View["Interactive network diagram in report.html"]
    Net -->|Versioned host element only| Pick["Selection JSON for Revit"]
```

### Controls and dependencies

| Area | Actions and effects |
| --- | --- |
| Project | **Zurück** restores a previous calculation. **Öffnen** recognizes projects, networks, connector snapshots and drawings. **Speichern als** writes the model to a fresh project file. **Bericht exportieren** creates a new dated folder. Save reference drawings separately. Keep measurements with the report. |
| Rohrnetz | Review total demand, pump flow, maximum target deviation, tried, rejected and unresolved combinations. Select a row by ID. Display flow, inlet, outlet, heat or upstream node pressure alongside the endpoints and pressure drop. Inspect product capacity and unmet watts where data exist. |
| Component editor | Edit pipe length and bore, emitter demand and design spread, relative pump speed, source supply temperature or initial valve preset when the corresponding data exist. Scenario loads override manual load editing. Recalculate, enable or disable balancing. A manual length change clears the geometry association. A model edit resets the selected bore alternative. |
| Varianten | Load a catalogue and scenario from JSON. Compare a group of pipe bores by cost, pressure gradient, flow deviation and rejection reason. Apply an eligible option or revert to the starting bore. Inspect supported one-pump paths and valve authority. |
| Heizfläche | Load a rectangular panel definition. Inspect the chosen meander, length, pitch, drop, flow and rejections. View, zoom, fit or export curves. Load a manifold definition to generate a separate network of zones. Run a separate floor assembly study to compare upward heat, downward losses, peak temperature and mesh change. A panel preview alone does not attach to a hydraulic branch. |
| IFC & DXF | Open a drawing. Select an explicit scale for unitless DXF. Pan, zoom, fit and highlight curves. Inspect object counts and warnings. Load routing constraints and generate a planar route. Copy a reviewed open curve's length into one existing pipe, retaining the curve and updating the calculation. Save reference geometry as IFC or DXF. IFC ports can also be exported as JSON or processed with a mapping. The panel can serve as an example drawing. |
| Nachweise | Inspect the revision and blocking reasons. Load matching field measurements, compare readings and settings, load a work plan or derive tasks from assembly assignments. Inspect stage, component IDs and inspection status. **Beispiel laden** restores the demo. Field evidence does not grant approval. |
| Report | In **report.html**, compare initial and balanced states when available, select a symbol to locate its row, expand node pressures and print to PDF. Review demand, coverage, design, panel, measurements and work where supplied. Exports include project and result files, GraphML, CSV, XLSX, SVG and applicable IFC/DXF reference curves. Complex layouts can fall back to a connection list. |
| Separate command line | Calculate and replay projects, choose report language, inspect ports, compile mappings, convert geometry, route, adopt lengths and run manifold, slab and work studies. CSV/XML product staging with evidence checks and a two-domain heat exchanger study are additional CLI workflows. They do not have dedicated desktop controls. |

## How the Revit commands work

Both commands are read-only prototypes in the [Revit 2027 source](../adapters/LoopForge.Revit2027/ExportCommand.cs). The desktop runs independently. The [licensed host test](../adapters/LoopForge.Revit2027/README.md) remains open. Files cross the application boundary manually.

```mermaid
sequenceDiagram
    participant R as Revit 2027
    participant F as Local files
    participant D as LoopFORGE desktop
    participant C as Calculation core
    R->>R: Select piping elements
    R->>F: Export selected ports
    F->>D: Snapshot JSON with IDs, versions, positions and references
    F->>D: Separately prepared mapping and engineering data
    D->>C: Check connections, paths, boundaries and pressure datum
    alt Missing or inconsistent data
        C-->>D: Diagnostics for review
    else Complete mapping
        C-->>D: Network and operating point
        opt Reviewed host element with a version
            D->>F: Save selection JSON
            F->>R: Show reviewed component
            R->>R: Match document, element and version
            R->>R: Select and display, or reject stale reference
        end
    end
```

The exporter reads physical piping connectors on supported curves, family instances and fabrication parts. Context includes selected object names, categories, IDs, versions and bounding corners. A selected link can contribute transformed bounding corners for supported spaces, building elements, equipment and accessories. These boxes are context, not hydraulic connections. The selection return path does not write parameters, create pipes, generate sheets or keep a live session.

## What the example network contains

```mermaid
flowchart LR
    N01 -->|H-01 source| N02
    N02 -->|P-01 pump| N03
    N03 -->|S-01 supply| S
    S -->|S-11| A1 -->|V-11| A2 -->|E-11| A3 -->|R-11| R
    S -->|S-12| B1 -->|V-12| B2 -->|E-12| B3 -->|R-12| R
    R -->|R-01 return| N01
```

The [synthetic case](../examples/two-pipe.json) has 11 nodes and 12 components. The balanced solution sends approximately 108 L/h to E-11 and 72 L/h to E-12. The two return paths merge at R. Pressure gain, valve loss and emitter capacity are separate results.

## Proposed design, pending implementation

```mermaid
flowchart TD
    Blank["Blank project or template"] --> Draft
    Draw["IFC / DXF references"] -->|Reviewed geometry| Draft
    Host["Optional Revit connector"] -->|Element and port IDs| Draft
    Draft["Editable draft graph"] <--> Diagram["Schematic"]
    Draft <--> Grid["Component table"]
    Draft <--> Plan["Plan view"]
    Draft --> Check["Check connections, units and operating data"]
    Check -->|Missing input| Draft
    Check -->|Complete| Run["Versioned calculation"]
    Run --> Results["Linked results and reports"]
    Run --> Diff["Review Revit differences"]
    Diff -->|Explicit approval and version check| Host
```

1. Make the schematic and the component table selectable views of the same network. Selecting E-11 should identify the same emitter in both views. Distinguish symbol placement from physical pipe length.
2. Add **New**, templates and recent projects. A draft can have open connections and remain saveable. Placing, joining, splitting, reconnecting and deleting components should support undo. Mark stale results until the revised network solves.
3. Keep building geometry and native element identity in Revit. Store calculation assumptions, variants and results in LoopFORGE. Show conflicts and require an explicit decision before any future write to Revit. Preserve the file workflow for Mac users without a running host.

Source paths for verification include [desktop lifecycle](../src/LoopForge.Desktop/Workspace.cs), [desktop controls](../src/LoopForge.Desktop/Pages.cs), [calculation and exports](../src/LoopForge.Application/Engine.cs), [command routing](../src/LoopForge.Application/Program.cs), [report graphics](../src/LoopForge.Application/Graphics.cs) and [the outstanding work](delivery.md).
