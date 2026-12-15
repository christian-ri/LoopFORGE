# Roadmap

The [implementation backlog](BACKLOG.md) ranks individual tasks by risk and dependency. Its P0 items take precedence over the broad stage priorities below. The [audit](docs/audit.md) maps all 25 sections of the original brief to evidence and remaining work.

The repository is a research preview. The portable workflow has numerical regression tests. All subsequent areas have bounded experiments or design records. No milestone has independent engineering acceptance. Release criteria are cumulative.

| Stage | Available in this tree | Next acceptance gate | Priority |
| --- | --- | --- | --- |
| 0 · Architecture | Requirements, architecture, mathematics, evidence and rights registers | Owner records host, licence, validation and exchange decisions in an ADR | P0 |
| 1 · Graph and hydraulics | Signed cycle solver, curves, local losses, diagnostics, residuals, deterministic fixtures | [First acceptance checks](docs/verification.md), independent engineering reproduction and scale benchmark | P0 |
| 2 · Revit extraction | Read-only command source and synthetic port graph tests | Compile and run on licensed Windows host, compare named connectors, map multi-port characteristics and explicit boundaries | P0 |
| 3 · Emitters and balancing | Two-pipe design targets, finite settings, re-solve, pump duty and diameter trials | Verify real valve curves, partial-load regulation, critical paths, authority, product-dependent resistance and pump envelopes | P1 |
| 4 · Product exchange | Versioned JSON curve and room import | Rights-reviewed external dataset, interpolation and schema migration tests, first authorized importer | P1 |
| 5 · Floor heating | Rectangular meander with two orientations, tangent bends and pressure screen | Independent clearance and thermal checks, manifold connections, obstacles, spiral and multiple circuits | P1 |
| 6 · Mixed networks | One-pipe bypass and fixed-load temperature transport | Iterate fluid properties and emitter curves to closure, mixed levels, heating-load and glycol validation | P1 |
| 7 · Documentation | Hydraulic SVG, selectable HTML, printing, task graph | Dimensioned installation drawings, BOM, traceable approved procedures and reviewed PDF manuals | P2 |
| 8 · Commissioning and compliance | Digest-bound observed flows and settings, explicit review and inspection states | Signed site records and reviewed jurisdiction profile with traceable rule tests | P2 |
| 9 · Optimization | Finite option search and scoped cost versus hydraulic power frontier | Sensitivity and uncertainty studies, independent comparison, coupled constraints and scaling | P2 |
| 10 · Internationalization and release | English and German report labels, portable build, CI definition | Locale and unit review, licensed dependency inventory, signed installers, host matrix and explicit publication decision | Release gate |

P0 protects correctness and architecture before product work. P1 items need explicit validation data. P2 work depends on reviewed outputs from previous stages. The [research backlog](docs/research.md) defines experiments and rejection criteria. Parallel work on geometry can proceed against synthetic panels without a host. Defer a public release until rights, privacy and professional review are recorded.
