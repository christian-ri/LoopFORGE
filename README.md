<p align="center"><img src="docs/assets/LoopFORGE.svg" alt="LoopFORGE" width="270"></p>

# LoopFORGE

**LoopFORGE (Flow Optimization, Routing and Graph Engineering)** is a manufacturer-independent C# research prototype for closed hydronic heating networks. A standalone desktop app for macOS on Apple Silicon and Windows x64 shares its calculation and exchange libraries with the CLI. The experimental [Revit 2027 lab](docs/revit-two-pipe.md) also supports emitter planning, generated two-pipe systems and separate proposal writes. Native acceptance remains open. Use disposable model copies.

The example below compares nine settings of two valves, solves pressure and flow for each, mixes return temperatures and shows the selected operating point in a local interactive report. All example data are synthetic. This preview carries no engineering approval, standards certification or authorization for construction.

The desktop [floor system selector](docs/ufh-catalog.md) reads reviewed heating curves from local manufacturer files. Manual entry remains available. Product data is excluded from distribution.

See the [prioritized backlog](BACKLOG.md) for the comparison with the original project brief, known limitations and acceptance criteria. The [current delivery review](docs/delivery.md) covers each P0–P2 item and the [historical audit](docs/audit.md) records the first five findings.

## Desktop preview

New projects start in building planning. Enter the site and assemblies, sketch room polygons with shared walls, place hosted openings and draw floor zones, and review multi-storey heat-load screening, bounded circuits and hydraulics. Open **Hilfe und Beispiele** to inspect the synthetic Bungalow workflow. PDF, DXF, DWG and image plans can be retained as calibrated references on separate levels. The plan, 3D wall model and elevation use the same project. The bundled climate catalog works offline and records its source with the derived design temperature. [Climate setup](docs/climate.md) · [Building geometry and plan import](docs/building-geometry.md) · [Building calculations](docs/engineering/building-calculation.md) · [Planning milestones](docs/planning-milestones.md).

The detached network editor remains available from **Meine Projekte**. Start an empty network, use the one-loop template, reopen a recent project or explicitly launch **Atelier 01**. Draw connected components and switch between diagram and schedule. [Network editor](docs/editor.md).

Under **Heizflächen**, assign a sourced floor-system characteristic to a room and enter the downward boundary in **Einbaubedingungen**. A matching circuit reports useful room power, downward loss, required flow and pipe pressure loss. The CLI also solves individual circuits for a supplied flow, output or available pressure. [Characteristic inputs and reference case](docs/engineering/building-calculation.md#coupled-circuit-with-a-supplied-characteristic).

Download the two platform archives from a successful [main workflow](https://github.com/christian-ri/LoopFORGE/actions/workflows/verify.yml) within three days. Extract the complete archive. Launch LoopFORGE.app or LoopFORGE.Desktop.exe. These are development builds with a bundled runtime. Apple notarization and Windows publisher signing remain open.

[Desktop and Revit function map](docs/function-map.md) · [Desktop workflow and CLI studies](docs/delivery.md) · [IFC and DXF exchange](docs/exchange.md) · [Revit lab](adapters/LoopForge.Revit2027/README.md)

![Desktop with synthetic two-pipe study](docs/assets/desktop.png)

### Generic 3D equipment and installation studies

Open **3D-Bauteilbibliothek** to edit the [six parametric equipment templates](docs/generic-equipment.md) and inspect calculated assemblies. The desktop and Revit 2027 dialogs share the same project settings. Run either command for an offline viewer. The second includes the bungalow's calculated floor circuits.

```sh
dotnet run --project src/LoopForge.Cli -c Release -- library artifacts/library.html
dotnet run --project src/LoopForge.Cli -c Release -- library examples/bungalow.floor.json artifacts/bungalow.html
```

[Floor layout and protection](docs/p1-routing.md) · [Local surface peaks](docs/surface-field.md) · [Risers and part load](docs/plant-duty.md) · [Device and fluid evidence](docs/local-controls.md) · [P1 verification and limits](docs/package-status.md#p1-verification)

## Run locally

Use a [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Open `LoopFORGE.slnx` in a compatible Visual Studio release or run from the repository root.

```sh
dotnet build -c Release
dotnet test -c Release
dotnet run --project src/LoopForge.Desktop -c Release
dotnet run --project src/LoopForge.Cli -c Release -- examples/two-pipe.json artifacts/demo --balance --design examples/products.json --floor examples/floor.json --work examples/work.json --readings examples/readings.json --lang en
```

Open `artifacts/demo/report.html` in a browser. Switch between the two states, select a symbol to find the matching schedule row, expand the node table or print to PDF. Each run needs a **new output directory**. Use `--lang de` for German report labels. Identifiers, machine statuses, input text and diagnostics retain their source language. Raw numbers use invariant decimal points.

| Output | Contents |
| --- | --- |
| `project.lpfg` | Reopen the calculation, with its options and accepted bore |
| `schedule.xlsx`, `schedule.csv`, `network.graphml` | Component data, operating point and topology |
| `panel.ifc`, `panel.dxf` | Optional reference curves in metres |
| `results.json` | Input snapshot and SHA-256, software version, hydraulic and thermal states, options, constraints, diagnostics and field comparisons |
| `network.svg`, `initial.svg` | Final and pre-adjustment connectivity and operating points. Initial diagram requires balancing. |
| `panel.svg` | Optional standalone rectangular panel preview. No connection to the reference network is implied. |
| `report.html` | Offline report with embedded diagrams and links to sibling exports |

### Smaller experiments

```sh
dotnet run --project src/LoopForge.Cli -- examples/one-pipe.json artifacts/mixing
dotnet run --project src/LoopForge.Cli -- examples/two-pipe.json artifacts/valves --balance
dotnet run --project src/LoopForge.Cli -- ports examples/ports.json
python3 tests/reference.py artifacts/demo/results.json
```

The Python check uses only the standard library and brackets a scalar pressure difference independently of the C# solver. The one-pipe fixture mixes a bypass and a cooled emitter stream before the second emitter. The port command prints an annotated physical graph. [Revit 2027 lab instructions](adapters/LoopForge.Revit2027/README.md) describe the separate Windows project.

### Read the result

For the two-pipe fixture, design loads of 1,260 W and 840 W at a 10 K water drop imply 108 and 72 L/h. The best tested settings are both II. The pump provides about 14 kPa at 180 L/h. These numbers belong only to the fixture. The input describes a constant-property liquid. Where curves are available, the thermal model limits withdrawn heat to the available capacity. Without them the load remains an unverified assumption.

The hydraulic status concerns the requested solve or balance. The overall run may still require review. Exit 0 means the calculation completed, including explicit review states. Exit 1 indicates an input, execution or solver exception with a diagnostic on stderr. Exit 2 indicates a produced report containing an unresolved or infeasible study. Always check individual statuses, diagnostics and residuals.

## Scope and evidence

- [Requirements and risk review](docs/requirements.md) · [Roadmap](ROADMAP.md) · [Architecture](docs/architecture.md) · [Owner decisions](docs/adr/001-prototype.md)
- [Case format](docs/case-format.md) · [Product data](docs/products.md) · [Mathematical foundations](docs/engineering/mathematics.md)
- [Verification plan and reference cases](docs/verification.md) · [Research backlog](docs/research.md) · [Construction and commissioning](docs/construction.md)
- [Standards register](docs/standards.md) · [IP and prior art](docs/ip-register.md) · [Software bill of materials](docs/sbom.cdx.json)
- [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md) · [Change log](CHANGELOG.md) · [Licence status](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md)

The project aims for an open-source release. Source licensing and release approval are pending. This working tree includes no Autodesk binaries or manufacturer catalogues.
