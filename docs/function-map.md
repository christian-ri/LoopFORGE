# LoopFORGE function map

This map describes the **0.3.0-preview.1** desktop and command-line programs. See the [editor guide](editor.md) for a step-by-step project workflow. The experimental Revit commands still require host testing.

## What opens in the desktop app

The start page offers an empty project, a heating circuit template, recent files, open/import and an optional synthetic **Atelier 01** demonstration. The window holds one active draft with an optional calculation result. The layout, input and results use stable IDs. Raw CAD references and field readings stay separate.

![Project home](assets/home.png)

```mermaid
flowchart TD
    Home["Project home"] --> New["Empty or one-loop template"]
    New --> Project
    Home --> Demo["Optional Atelier 01 study"] --> Project
    Home --> File
    File["Saved .loopforge project or network JSON"] --> Project
    BIM["Revit export or IFC ports"] --> Map["Reviewed mapping JSON"]
    Map -->|Verify references and characteristics| Project
    CAD["IFC or DXF drawing"] -->|Choose curve and existing pipe| Project
    CAD -->|IFC ports if present| Map
    Header["Manifold definition"] -->|Compile a separate network| Project
    Project["Active project"] --> Calc["Check network and solve operating point"]
    Project <--> Net["Rohrnetz · diagram, table and inspector"]
    Calc -->|Results if available| Net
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
| Project | **Rückgängig** and **Wiederholen** restore revisions. **Projekt öffnen** recognizes projects, networks, connector snapshots and drawings. **Speichern** writes a layout with the draft. **Bericht** creates a new dated folder for a calculated project. Save reference drawings separately. Keep measurements with the report. |
| Rohrnetz | Review total demand, pump flow, maximum target deviation, tried, rejected and unresolved combinations. Use **Schema**, **Tabelle** or **Beides**. Select a symbol or row by ID. Display supply/return, flow, inlet, outlet, heat, upstream pressure, pressure drop or velocity. Inspect product capacity and unmet watts where data exist. |
| Component editor | Place five types of two-port component, edit connections, split free pipes, insert devices, change node elevations and set a pressure reference. Edit starting characteristics, fluid data, tolerance and operating inputs. Scenario loads override manual load editing. Recalculate, enable or disable balancing. A manual length change clears the geometry association. A model edit resets the selected bore alternative. |
| Varianten | Load a catalogue and scenario from JSON. Compare a group of pipe bores by cost, pressure gradient, flow deviation and rejection reason. Apply an eligible option or revert to the starting bore. Inspect supported one-pump paths and valve authority. |
| Heizfläche | Load a rectangular panel definition. Inspect the chosen meander, length, pitch, drop, flow and rejections. View, zoom, fit or export curves. Load a manifold definition to generate a separate network of zones. Run a separate floor assembly study to compare upward heat, downward losses, peak temperature and mesh change. A panel preview alone does not attach to a hydraulic branch. |
| IFC & DXF | Open a drawing. Select an explicit scale for unitless DXF. Pan, zoom, fit and highlight curves. Inspect object counts and warnings. Load routing constraints and generate a planar route. Copy a reviewed open curve's length into one existing pipe, retaining the curve and updating the calculation. Save reference geometry as IFC or DXF. IFC ports can also be exported as JSON or processed with a mapping. The panel can serve as an example drawing. |
| Nachweise | Inspect the revision and blocking reasons. Load matching field measurements, compare readings and settings, load a work plan or derive tasks from assembly assignments. Inspect stage, component IDs and inspection status. Field evidence does not grant approval. |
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

## Current common model and proposed BIM extensions

```mermaid
flowchart TD
    Blank["Blank project or template"] --> Draft
    Draw["IFC / DXF references"] -->|Reviewed geometry| Draft
    Host["Optional Revit connector"] -->|Element and port IDs| Draft
    Draft["Editable draft graph"] <--> Diagram["Schematic"]
    Draft <--> Grid["Component table"]
    Draft <-.-> Plan["Planned editable floor plan"]
    Draft --> Check["Check connections, units and operating data"]
    Check -->|Missing input| Draft
    Check -->|Complete| Run["Versioned calculation"]
    Run --> Results["Linked results and reports"]
    Run -.-> Diff["Planned Revit difference review"]
    Diff -.->|Explicit approval and version check| Host
```

The schematic, inspector and table share one editable draft today. Native plan authoring and the return of reviewed parameter or geometry changes to Revit remain future work. See the [open priorities](editor.md). The existing selection JSON only locates a host element.

Source paths for verification include [desktop lifecycle](../src/LoopForge.Desktop/Workspace.cs), [drawing controls](../src/LoopForge.Desktop/NetworkCanvas.cs), [draft operations](../src/LoopForge.Application/Drafts.cs), [calculation and exports](../src/LoopForge.Application/Engine.cs) and [command routing](../src/LoopForge.Application/Program.cs).
