# Verification and validation plan

**Evidence boundary.** The portable implementation is numerically tested on synthetic cases. No independent professional validation, real manufacturer certification, field test or Revit host test has taken place. The code and the independent scalar check share physical assumptions. They use different numerical methods. A separate reviewer should reproduce these cases without relying on either implementation before engineering use.

## First milestone acceptance gates

| Gate | Pass criterion | Procedure |
| --- | --- | --- |
| Build | Release build, no warnings. Core has no Autodesk or UI references. | `dotnet build -c Release`, inspect project references |
| Physical laws | Poiseuille and 1-bar valve values within 10⁻⁹ Pa, Colebrook equation residual ≤ 10⁻¹¹ | HYD-01/02 in [tests](../tests/LoopForge.Tests/Reference/HydraulicSolverChecks.cs) |
| Analytic loop | Flow within 10⁻¹³ m³/s and pressure within 10⁻⁵ Pa | HYD-02/03 |
| Network conservation | Max mass imbalance ≤ 10⁻⁹ kg/s, loop residual ≤ 10⁻⁵ Pa, reversal and ordering invariant within 10⁻¹² m³/s for 40 seeded trials | HYD-03 |
| Failure modes | Missing datum, duplicate, dangling, invalid input, singular and exhausted iterations produce specific diagnostics | CORE-01/02, HYD-04 |
| Balancing | All 9 candidates, levels II and II, peak relative error < 10⁻⁵, no input mutation. Reject impossible target tolerance. | BAL-01 |
| Cross-method check | Both branch flows and total agree to 10⁻¹² m³/s | [Independent Python bisection](../tests/reference.py) against the full example |
| Exchange and preview | All 12 component IDs in valid SVG. EN and DE runs have identical numerical JSON. | VIS-01/REP-01 |

Run `dotnet test -c Release` or `dotnet run -c Release --project tests/LoopForge.Tests`. The no-package console runner is invoked by the test project's MSBuild target. A failed assertion produces a nonzero process exit. To check the second method run the [README example](../README.md) and its Python verification command.

## Independent cases

1. **Pressure loop.** A pump with 10,000 Pa shutoff and quadratic coefficient 2×10¹¹ Pa·s²/m⁶ faces an 8×10¹¹ resistance. Direct solution gives q = √(10⁴/10¹²) = 10⁻⁴ m³/s and 8,000 Pa rise. Elevating the downstream node by 20 m changes its static pressure by −196,133 Pa. Flow remains unchanged.
2. **Two-pipe fixture.** At target q₁ = 3×10⁻⁵ and q₂ = 2×10⁻⁵ m³/s, total pump rise is 14,000 Pa. Subtract 500 Pa source loss and two common pipe losses of about 147.6884 Pa. The headers have about 13,204.623 Pa available. The branch pipe pairs cost about 644.963 and 918.982 Pa, and emitter drops are 1,800 and 1,200 Pa. The resulting valve coefficients are about 0.329249 and 0.216248. The example uses rounded settings. The scalar check solves a common header pressure by bisection with nested branch and friction-factor bracketing.
3. **One-pipe fixture.** Two equal local resistances 8×10¹¹ in parallel give equivalent quadratic resistance 2×10¹¹. The whole loop gives 10⁻⁴ m³/s with half through the first emitter. A 2,000 W withdrawal cools that stream by 10 K. Mixing with the bypass drops the 333.15 K supply to 328.15 K. The second load removes another 4 K at full flow. Source output is 3,600 W.
4. **Geometry.** Recompute length from line chords and half-arc lengths, check every shared endpoint, required radius and bounds. Force impossible pressure and radius limits. Add an independent swept-disc intersection checker before accepting free-form routing.

## Remaining validation

- Compare low-flow, near-singular, multi-source, adverse pump and large sparse networks to a separately maintained simulator. Record inputs, solver version, hardware, median/tail timings, tolerances and disagreements. Keep failed cases as regressions.
- Compare fluid and product interpolation against authorized tabulated points, including edges and out-of-range values. Recheck after dataset or code revisions.
- Verify thermal coupling against a calorimetric rig and uncertainty budget. Review panel geometry with contractors and compare measured pressure and surface fields against preregistered targets.
- Use the [Revit lab checklist](../adapters/LoopForge.Revit2027/README.md) for each signed-off host build. Test UI, unit conversion, mappings, read-only behavior, change conflicts and rollback separately.
- Require jurisdiction-specific peer review of every active rule. Record accountable approvals separately from solver results. No public release until the [release gates](../ROADMAP.md) are met.

## Local evidence · 2026-12-15

For preview 0.1.0-preview.1, the portable solution was restored and built in a separate clean directory on macOS arm64 with SDK 10.0.405 and runtime 10.0.16. All 25 console checks passed, with zero build warnings or errors. The independent Python bracket calculation returned 108.000179 and 72.000508 L/h at a header difference of 13,204.602084 Pa. The C# operating point passed the stated comparison tolerance.

The self-contained arm64 executable and framework-dependent CLI generated byte-identical JSON, HTML and three SVG exports for the full German two-pipe run. A local Chromium test switched both states, selected V-11 and checked the narrow viewport. The printed example was inspected as three A4 pages. This evidence is limited to the named fixtures, operating system and runtime. See the [hosted CI history](https://github.com/christian-ri/LoopFORGE/actions/workflows/verify.yml) for separate runs. Windows/Revit validation remains outstanding.

## Preview 0.2 evidence · 2026-12-15

All 43 portable checks passed locally using SDK 10.0.405. The two-pipe reference flows still match. HYD-05 compares sparse and dense solves to 10⁻¹² m³/s, with the original residual limits. Allocation and timing are indicative single-process diagnostics. At rank 64 on the synthetic shared-header stress case the dictionary implementation allocated more and ran slower. Dense remains the default.

BIM-15. Run `python3 tests/ifc_buildings.py src/LoopForge.Cli/bin/Release/net10.0/loopforge.dll` from the repository root after creating `artifacts/`. The optional test uses IfcOpenShell, NumPy and pytest. It checks the bundled room model and an independently authored IFC4 model against EXPRESS. Two L-shaped rooms each occupy 5 × 3 + 2 × 1 = 17 m² with a 2.8 m clear height. Their bases differ by 3.2 m. Check both wall associations and verify the conversion from millimetres. Independent application-specific exports remain separate acceptance work.

The packaged arm64 smoke path covers startup, rendering, report creation, IFC and DXF readback, saved project replay and a bore change. After generating the full example, run `python3 tests/interoperability.py artifacts/demo src/LoopForge.Cli/bin/Release/net10.0/loopforge.dll` with IfcOpenShell, pytest, ezdxf and openpyxl. Local independent checks found no IFC EXPRESS violations or DXF audit errors or fixes on the panel. The pipe has 338 vertices and a chord length of 70.154811 m. An external DXF bulge and a translated and rotated millimetre IFC fixture exercise the readers independently. The Excel reader checks IDs, revision, status and flows for all 12 links. These examples do not establish general format conformance.
## Preview 0.3 evidence · 2026-12-15

All 47 portable checks passed locally using SDK 10.0.405. The independent Python bracket calculation reproduced the two-pipe reference with the 0.3 synthetic readings. EDIT-01 and EDIT-02 cover draft replay, disconnected ends, assembly operations and immutable history inputs. VIS-03 protects the calculation digest from layout edits. VIS-04 traces supply and return with a reversed pipe, stagnant flow and a bypass.

The native Apple Silicon package test starts the executable from an unpacked ZIP after verifying its signature without extended attributes. It uses isolated preferences. It renders home, new, recent and unsolved states, draws a partial loop, saves, reopens and completes the loop. It exercises zoom, pan, node dragging, symbol selection, deletion, undo/redo, a stale save conflict, the template, compact window, split view, the inspector with German decimal input, model replay, reporting, drawing readback and variant acceptance. The test drives canvas and workspace operations programmatically. Native OS pickers, assistive technology and physical user gestures still benefit from manual testing. A separate Windows job runs the same desktop smoke entry point.

## Preview 0.7 evidence

The Release build on macOS arm64 with SDK 10.0.405 completed with zero warnings and errors. The portable suite passed 56 checks. CLM-01 uses an isolated HTTP handler with synthetic responses and verifies a leading-zero postal code, request shape, status handling, matching data, serialization and load replay. A live API check requires an authorized deployment credential. The CLI building run produced seven rooms and twelve circuits from the Bungalow fixture. The independent two-pipe comparison reproduced 108.000179 and 72.000508 L/h.

The desktop smoke runner also exercises committed building undo and redo with invalidation of the previously calculated result. The Revit 2027 host and independent German code-method validations are separate gates.

## Preview 0.8 evidence

The Release build on macOS arm64 completed with zero warnings and errors. The portable suite passed 59 checks. Tests verify the exact published Dresden and Berlin derived climate values, failed lookup for a missing postcode, replay, an independent piecewise area sum for a partly buried wall, rejection of a premature heat load and native millimetre DWG replay. The Bungalow still produces seven rooms and twelve circuits. The independent two-pipe comparison reproduced 108.000179 and 72.000508 L/h.

The packaged smoke runner loads page two of a generated PDF, checks its dimensions, retains it on the basement level and switches back to the unaffected ground floor. Separate host validation and engineering reference cases remain required.

## Preview 0.9 evidence

The Release build on macOS arm64 completed with zero warnings and errors. The portable suite passed 61 checks. GEO-05 verifies a concave area, overlap rejection, one wall for a shared interval, hosted opening remapping, rejection of a cut opening and exclusion of material thickness from a square floor panel. GEO-06 verifies basement, upper and attic elevations and preservation of an explicitly overridden room height. The analytic two-pipe comparison reproduced 108.000179 and 72.000508 L/h. The legacy Bungalow remained at seven rooms and twelve circuits.

The native desktop smoke workflow sketches two joined rooms on the basement level, checks wall identity and retained viewport, and renders plan, spatial and elevation views. Unsupported envelopes and non-orthogonal circuit paths remain gated. Revit host validation is separate.

## Preview 0.10 evidence

The Release build completed with zero warnings and errors and 64 portable checks passed. LOAD-04 checks a staggered pair of rooms with a shared vertical transfer of 8 W and an exposed underside of 102.4 W. LOAD-05 checks a sloped wall, independent soil and air temperature terms and a buried opening rejection. UFH-06 checks disjoint polygon area, perimeter pitch and independent variant runs against pipe length and pressure constraints. The hydraulic Python reference still reproduces 108.000179 and 72.000508 L/h. The legacy Bungalow retains seven rooms and twelve circuits.

The desktop smoke runner draws a polygon heating zone in the basement, calculates the supported two-storey study and checks that the result remains available after changing storey. Native host and standards validation remain independent release gates.

## Preview 0.11 evidence

The Release build completed with zero warnings and errors and 65 portable checks passed. UFH-08 checks independent storey sizing, an explicit upper-floor downward boundary, water flow and preservation of the complete building project in a scoped export. The hydraulic Python reference still reproduces 108.000179 and 72.000508 L/h. The legacy Bungalow retains seven rooms and twelve circuits.

The native desktop smoke opens a building in the existing application host, draws a basement floor zone, calculates its heat load, designs its circuits and renders the associated plan. The screenshot paths cover the project hub, building workspace, heating-load overlay and heating surfaces. Native Revit host validation and installation-grade routing remain separate gates.
