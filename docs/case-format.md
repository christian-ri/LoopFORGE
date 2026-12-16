# Case format · version 1

The executable contract consists of the records under `src/LoopForge.Core` and strict System.Text.Json options in the application layer. See [two-pipe](../examples/two-pipe.json) and [bypass](../examples/one-pipe.json) fixtures. Use UTF-8 JSON, exact camelCase, numbers without strings and SI values. Each file is limited to 4 MiB. Duplicate and unknown properties fail. The optional CLI studies consume separate files and preserve their parsed inputs in the result. CLI network inputSha256 covers file bytes including whitespace. Project replay and the desktop use serialized network input. designSha256 binds the version, method, project, selected products and valve settings. [Workflow and example commands](delivery.md).

Projects are UTF-8 JSON with network, balance, optional catalog, panel, plan, scenario and acceptedDiameterM. Use --scenario for dated load, fluid and limit records defined in Review.cs. Use --accept-mm with a feasible studied diameter. For measurements use schema 2 and designSha256. A .loopforge file excludes separate observations and CAD files. The pump speed field is a ratio. Optional pipe heatLoss uses uaWK and adjacentK. A profile identifies jurisdiction, reviewer, licence and active interval. Its limits apply to explicit component IDs. No automatic statutory compliance is implied.

LoopFORGE 0.4 writes hydraulic projects and building studies with the `.lpfg` extension. Both use UTF-8 JSON. Hydraulic projects have a top-level `network` and building studies have top-level `rooms` and `manifold`. Older `.loopforge` and `.floor.json` files remain readable. Saving from the desktop creates a new file for a project opened from a legacy extension. The building schemas use metre plan coordinates, degrees Celsius and the [boundary and material inputs](bungalow.md).

## Desktop draft extension (0.3)

The optional `layout` contains `nodes` and `symbols` dictionaries keyed by stable IDs. Each value carries unitless `x` and `y` coordinates in the range ±1,000,000. Each node needs exactly one position. An absent symbol uses the midpoint of its two nodes. Layout is excluded from `designSha256`. Optional `startingValues` tracks components created with synthetic assumptions, including after edits. These IDs are included in the revision. The application raises a review flag for them.

An empty desktop draft uses empty node and link arrays and an empty reference ID. Partial networks may have open paths or disconnected components. The solver and CLI retain all closed-loop preconditions. Desktop replay of an incomplete draft shows no calculation. Use 0.3 or later to open the extended format. Older strict readers reject the additional fields. Version changes require fresh measurement fingerprints. Never relabel real field data for a new revision.

## Network

- `schemaVersion` must be 1. `name` and `origin` identify the scenario and provenance. `referenceNode` has relative static pressure zero. This supplies a mathematical gauge only.
- `fluid` contains positive constant `densityKgM3`, `viscosityPaS` (dynamic) and `heatCapacityJKgK`. Use a property set justified for the scenario. The code does not infer a temperature, glycol fraction or operating range.
- `nodes` contain `id` and `elevationM` with common datum. `links` contain `kind`, `id`, `from`, `to` and optionally `bim` with `document`, `element` and optional `linkInstance`. IDs use 1–64 ASCII letters, digits, dot, underscore or hyphen. Node and link keys must be distinct and are case sensitive.
- The dense prototype permits 2–256 nodes, up to 384 links, 1–64 independent loops, one connected domain and no bridges. Self-links are rejected. Only the pump imposes a pressure rise.
- For balancing, supply `targetTolerance` as a fraction in [0,1), at least one valve and design data for every emitter.

| kind | Required characteristic | Optional |
| --- | --- | --- |
| pipe | lengthM, diameterM (bore), roughnessM (absolute), localK (sum of local losses) | — |
| pump | shutoffPa, curvePaS2M6. Zero slope denotes ideal prescribed pressure rise. | — |
| source | resistancePaS2M6 | supplyK for temperature solution and capacityW for capacity check |
| emitter | resistancePaS2M6 | design with loadW and deltaK |
| valve | selected setting name and settings array containing name and kvM3H | — |

The Kv input follows the conventional m³/h at 1 bar reference. It is converted in the edge law. See [math](engineering/mathematics.md). A closed valve needs a new topology in this version. All present valves have positive conductance.

## Outputs and diagnostics

A solution contains static node pressures in Pa relative to the selected datum, signed mass residuals in kg/s, signed volume flows in m³/s and oriented dissipative pressure differences in Pa including pump gain. Read `flowM3S` relative to input orientation. The diagram and schedule show magnitudes in actual flow direction. The static pressure includes elevation. A negative gauge value alone says nothing about absolute pressure or cavitation. A target compares the magnitude of the through-flow to the design flow. The report uses L/h, kPa and °C.

| Status | Meaning |
| --- | --- |
| FEASIBLE | The requested numerical checks passed within the model and specified bounds. |
| OPTIMAL | Reserved. No current routine certifies a global optimum. |
| INFEASIBLE | A specific constraint is violated for the requested case or exhausted setting set. |
| NO_SOLUTION_FOUND | A bounded search cannot provide a candidate. This is not a general impossibility proof. |
| INSUFFICIENT_DATA | A required boundary or technical fact is unavailable. |
| INVALID_INPUT | The case or reference structure is invalid or unsupported. |
| NON_CONVERGED | Numerical tolerances or conditioning checks failed. |
| REVIEW_REQUIRED | Additional interpretation, input or field checks are needed. |
| NOT_VERIFIED | No engineering approval or completed inspection is recorded. |

`--design` requires `--balance` and [product and pipe inputs](products.md). `--floor` expects [a separate panel](../examples/floor.json), with metres, Pa, W, K, fluid properties and local loss per bend. `--work` and `--readings` follow [the execution contracts](construction.md). `ports` processes the [physical schema](../examples/ports.json). Recalculate after any engineering input change. Preserve the full report alongside the referenced files.
