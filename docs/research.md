# Research and innovation backlog

These are testable hypotheses. No novelty or comparative performance is claimed.

## GEO-02 / UFH-02 · Installable coverage

1. **Build a corpus.** Start with [the rectangular fixture](../examples/floor.json) and analytically impossible spacing. Add mirrored L-shapes, holes, columns, curved walls, doors, fixed equipment, narrow necks, expansion joints and independent manifold zones. Label permitted transit, heated area and exclusions separately. Keep derived customer geometry outside the public corpus.
2. **Construct free space.** Normalize units and ring winding, reject invalid rings, bound chord error when tessellating curves. Subtract the swept exclusion region enlarged by pipe radius and project-specific tolerances. Treat movement joints and restricted crossing corridors explicitly. Store original and derived geometry for review.
3. **Generate candidates.** Compare sweep decomposition with alternating lanes, paired contour offsets and hybrid partitioning. Connect starts and ends to assigned manifold ports with curvature-bounded paths. Include leads and turns in resistance, material and reachability. Preserve continuous lines and arcs. Never approximate continuous tubing as a chain of invented fittings.
4. **Validate independently.** Check endpoints, tangency, minimum local radius, swept clearances, nonadjacent intersections, spacing, joints, fixing system, depth, manifold port count, pressure and available heating area. Reject violations with location and shortfall. Incomplete constraints mean review required. An exhausted heuristic means no solution found.
5. **Compare thermal fidelity.** Use an authorized characteristic curve for early screening. Validate a finite-volume 2D slab against analytic conduction cases with mesh refinement, then compare selected layouts to independent spatial simulation and measurements. Test boundary loss fields and floor coverings. Only introduce perimeter density for a justified local demand. Fit and evaluate on separate rooms.
6. **Score.** Record feasible fraction, uncovered heat, surface extrema and variance, pressure, pump duty, tube length, turn count, rejected intersections, execution time and memory. Publish seeds, material sources, failure examples and precision. Compare to a fixed-spacing control under identical constraints.

## HYD-05 / OPT-02 · Scale and robustness

Compare a sparse nodal gradient method to the dense cycle prototype. Sweep cycle rank, flow reversal, near-zero branches and resistance ratios. Use the same physical residuals in both implementations. Report conditioning, run time, storage and convergence failures. Reject speedups that lose conservation or project constraints. Sample loads, roughness, control offsets and cost scenarios within justified bounds. Recompute the frontier per scenario and report sensitivity of the preferred design.

## THM-02 / RAD-02 · Heat delivery

Solve emitter performance and downstream temperature together with hydraulic properties. Compare constant-property and iterative results for two-pipe, bypass, manifold, mixed low-temperature and reverse-return systems. Represent separate fluid domains for exchangers. Verify manufacturer-specific limits for towel radiators, assisted units and any electric auxiliary modes. Keep electrical design separate. Future envelope calculations require transmission, ventilation, thermal bridges, climatic inputs and validation.

## CON-02 / COM-03 · Work evidence

Compare a flow-order list to precedence graphs annotated with access, trade and hold points. Ask independent installers to identify impossible steps and omitted evidence. Measure unresolved prerequisites and rework. Study component QR references with revocation, privacy and revision controls before deployment.

## Candidate libraries under evaluation

The prototype uses the platform library only. Compare Clipper2 and NetTopologySuite for offset robustness, validity and coordinate precision. Evaluate Math.NET for factorization and OR-Tools for discrete candidate selection. Consider SQLite only after defining revision and concurrent access semantics. For each exact release record maintenance, target runtime, licences, transitive and native redistribution terms, deployment cost and benchmark result before adoption. No dependency approval follows from this list.
