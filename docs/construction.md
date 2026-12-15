# Construction, manuals and commissioning

The scope compiler can derive inspections and dependencies from [assembly assignments](../examples/scope.json). The implementation transforms a supplied [work graph](../examples/work.json) into numbered stages with explicit component mappings. Each task needs `id`, `phase` (construction, inspection or commissioning), `title`, `components` and `requires`. Every component must exist. Every prerequisite must be another known task. Repeatedly remove all ready tasks as a group. A nonempty residual graph with no ready tasks is cyclic and rejected. Same-stage tasks are logically independent under these constraints. They may still compete for access or trades.

Hydraulic direction creates no precedence rule. A schedule is always a proposal. Each work item has inspection state NOT_VERIFIED. The output lists unassigned components and copies the selected operating-point values for referenced assets. No fabricated test pressure, flushing duration or installation procedure is emitted.

The [readings file](../examples/readings.json) specifies schema version 2, the designSha256 of the full calculation revision, balanced mode, evidence origin, relative tolerance and readings. A reading identifies a component, an ISO 8601 timestamp with offset, signed flow in m³/s using input orientation and an optional observed valve setting. Compare (measured−calculated)/|calculated| and compare setting labels independently. Unknown IDs, zero reference flows, inapplicable settings, altered network or mode are rejected. Optional installedProduct, inletK, outletK, observationNote, evidenceSha256 and inspector fields preserve additional observations. Evidence hashes require an inspector name. They do not authenticate a signature. Archive the full calculated revision and all companion datasets for future audit. A reading never completes an inspection or modifies a design.

## Production manual concept

1. Freeze a reviewed model revision, approved products, locations, technical references and field restrictions. Generate a component schedule and assembly keys from physical mappings.
2. Add trade availability, access, joints, supports, inspections, method statements and approved test references as dependency evidence. Missing prerequisites are hold points. Show why work cannot proceed.
3. Assemble a revision-controlled PDF with project context, system schematic, dimensioned plans, connections, material quantities, approved instructions, hazards, checklists, unresolved issues and signature pages. Provide SVG, structured records and permitted BIM/CAD exports tied to the same IDs.
4. Record observations, measured data, as-built substitutions, deviations and professional acceptance separately. Require explicit verification per hold point. Recalculate changed paths, propagate dependent thermal and scheduling changes, and keep superseded records.

The current print report covers calculations, schematic, panel concept, work stages and optional comparisons. It does not constitute that production manual.
