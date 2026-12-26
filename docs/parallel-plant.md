# Common pump with parallel storey feeds

HYD-009/010 and PLANT-001. In the desktop balancing panel, choose **Gemeinsame Anlage prüfen** only when all storeys have the same fluid, supply temperature and one pump and source. Enter each separate supply and return length from the plant including the vertical runs. A shared riser, multiple pumps or mixing valves require a different network. Closed-loop pressure loss excludes static fill pressure. No balancing reserve or valve authority is inferred.

The immutable storey designs share the same top-down floor transfer calculation. Level-qualified room, circuit, radiator and header identifiers isolate coincident names. Each floor has its own routed circuits and measured or declared leads. Long graph keys use a deterministic digest so that edge suffixes fit the existing 64-character limit. The compiled system has a single plant edge and pump edge. The original 256-node and 384-edge limits apply. Missing individual leads, duplicate IDs and invalid networks block the solution.

The separate storey tabs remain individual comparisons. Their heads and flows cannot be added to select a pump. In the parallel study the plant, pump curve and capacity are evaluated at combined flow. All valves are rebalanced against one pressure field. The minimum design pressure excludes regulating reserve. Actual heat delivery is checked separately from imposed heat extractions. Results are preliminary.

[Independent cases](../tests/LoopForge.Tests/ParallelCases.cs) use equal 200 W receivers, 10 K spread, 1000 kg/m³ and 4000 J/(kg K). Together they require 10⁻⁵ m³/s. At a shared resistance of 10¹² Pa·s²/m⁶ the source loses 100 Pa. A 2075 Pa head supplies 0.02075 W hydraulic power. A 300 W source fails even though each level alone would fit.
