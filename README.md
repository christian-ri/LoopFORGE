<p align="center"><img src="docs/assets/LoopFORGE.svg" alt="LoopFORGE" width="270"></p>

# LoopFORGE

**Flow Optimization, Routing and Graph Engineering** is a manufacturer-independent C# research prototype for closed hydronic heating networks. The portable core works without Revit. A separate experimental Revit command exports physical piping ports for review.

The example below compares nine settings of two valves, solves pressure and flow for each, mixes return temperatures and shows the selected operating point in a local interactive report. All example data are synthetic. This preview carries no engineering approval, standards certification or authorization for construction.

See the [prioritized backlog](BACKLOG.md) for the comparison with the original project brief, known limitations and acceptance criteria. The [audit cases](docs/audit.md) include a two-pump case that the current balancing search misses.

## Run locally

Use a [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Open `LoopFORGE.slnx` in a compatible Visual Studio release or run from the repository root.

```sh
dotnet build -c Release
dotnet test -c Release
dotnet run --project src/LoopForge.Cli -c Release -- examples/two-pipe.json artifacts/demo --balance --design examples/products.json --floor examples/floor.json --work examples/work.json --readings examples/readings.json --lang en
```

Open `artifacts/demo/report.html` in a browser. Switch between the two states, select a symbol to find the matching schedule row, expand the node table or print to PDF. Each run needs a **new output directory**. Use `--lang de` for German report labels. Identifiers, machine statuses, input text and diagnostics retain their source language. Raw numbers use invariant decimal points.

| Output | Contents |
| --- | --- |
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

For the two-pipe fixture, design loads of 1,260 W and 840 W at a 10 K water drop imply 108 and 72 L/h. The best tested settings are both II. The pump provides about 14 kPa at 180 L/h. These numbers belong only to the fixture. The input describes a constant-property liquid. The thermal model imposes loads and separately screens radiator capacity.

The hydraulic status concerns the requested solve or balance. The overall run may still require review. Exit 0 means the calculation completed, including explicit review states. Exit 1 indicates an input, execution or solver exception with a diagnostic on stderr. Exit 2 indicates a produced report containing an unresolved or infeasible study. Always check individual statuses, diagnostics and residuals.

## Scope and evidence

- [Requirements and risk review](docs/requirements.md) · [Roadmap](ROADMAP.md) · [Architecture](docs/architecture.md) · [Owner decisions](docs/adr/001-prototype.md)
- [Case format](docs/case-format.md) · [Product data](docs/products.md) · [Mathematical foundations](docs/engineering/mathematics.md)
- [Verification plan and reference cases](docs/verification.md) · [Research backlog](docs/research.md) · [Construction and commissioning](docs/construction.md)
- [Standards register](docs/standards.md) · [IP and prior art](docs/ip-register.md) · [Software bill of materials](docs/sbom.cdx.json)
- [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md) · [Change log](CHANGELOG.md) · [Licence status](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md)

The project aims for an open-source release. Source licensing and release approval are pending. This working tree includes no Autodesk binaries or manufacturer catalogues.
