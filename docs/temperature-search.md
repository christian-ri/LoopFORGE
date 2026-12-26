# RAD-07 · heat pump design points

Open the balancing and variants page in Desktop and choose the temperature comparison. Enter explicit supply/return pairs in °C or enter a lower supply limit and a positive increment to step down from the current pair at constant design spread. The lower limit is inclusive when reached. Only the original input and up to 32 entered pairs are searched. A local file can provide pairs and a heat pump envelope. The Revit planning window uses this same file and the project lead lengths. Recheck actual host lengths after selection. The Revit host test remains pending.

Run `loopforge temperatures building.lpfg study.heatpump.json comparison.json` for the same calculation. A minimal file for a synthetic temperature comparison follows.

```json
{"candidates":[{"supplyC":45,"returnC":35},{"supplyC":44,"returnC":36}]}
```

The optional `plant` object follows [HeatPumpMap](../src/LoopForge.Core/TemperatureOperatingPoint.cs). Use the exact property names in camel case. Supplier files stay local. Keep private datasets outside Git. The comparison retains digests, the source citation, band index and calculated results. Applying a row changes the design temperatures and recalculates. No supplier map is embedded in the project.

| Required field | Meaning |
| --- | --- |
| reference, reviewer, control, useAuthorized | Revisioned source, responsible reviewer, control mode and authorized use. Declarations require external verification. |
| fluid | Identical project densityKgM3, viscosityPaS and heatCapacityJKgK. |
| includesDefrostAndAuxiliaries, excludesCirculator | Both must be true. The declared COP includes auxiliaries and defrost at the stated duty, with the circuit pump accounted separately. |
| bands | Array of explicitly qualified operating cells. Match outsideC and supplyC exactly. Match the calculated mixed return, source duty, pump flow and pressure gain against closed intervals minReturnC/maxReturnC, minHeatW/maxHeatW, minFlowM3S/maxFlowM3S and minHeadPa/maxHeadPa. Supply cop and circulatorEfficiency for each cell. The latter is a fraction in (0,1]. |

Use only values qualified over the whole stated cell for the selected plant and pump control. Ambiguous or absent matches exclude a point from the plant comparison. There is no interpolation, rounding to a nearby map point or fallback efficiency.

## Calculation and limits

- SYS-003 through SYS-006. Each pair gets a fresh checked building load, storey design, two-pipe network and discrete balance. Route, coverage, control, pump, emitter, pressure and thermal failures exclude the candidate. A single global temperature pair must pass every level. By default storey networks remain separate and have no common electrical ranking. Set `parallelStoreys` to true in the request or select the common pump option for the [parallel topology](parallel-plant.md). Each pair then runs one combined balance and one plant lookup at the total flow and mixed return. The comparison retains the topology. Applying a temperature pair only changes temperatures. Recheck the combined study for the selected pair.
- RAD-001 through RAD-003, UFH-006/009, THM-001 through THM-004. Constant fluid, common inlet and temperature-independent hydraulic resistances permit evaluation at the solved flows. Use the existing bracketed radiator power solve and floor flow solve. Hold a discrete manufacturer duty only when its implied transport closes. Replace the predicted transfer on each lower contact in the combined calculation. Reject changed transfer in an isolated storey study. Recheck room target, surface condition, actual source duty and mixed return. The 0.00001 W numerical closure is shared with the thermal balance. It grants no engineering coverage allowance.
- PLANT-001/002/004. Hydraulic pump W equals pressure gain in Pa times flow in m³/s. Divide by the qualified circulator efficiency for pump input. Heat pump input W equals water-side source W divided by the matched COP. Sum the two inputs at this operating point. There is no seasonal estimate.
- Rank eligible points by supply, then electrical input when available, hydraulic power and design return. For minimum electrical input use that ordering to resolve ties. The Pareto set minimizes supply and total electrical input or, without a map, supply and hydraulic pump power. Without a map these are conditional distribution checks only. The comparison has no engineering approval. Actual output checks in this study are separate from imposed-duty network reports. A search result is limited to the tested points and the configured balancing search.

[Independent cases](../tests/LoopForge.Tests/TemperatureCases.cs) use 200 W, 10 W/K arithmetic emission and two independently sized discrete valves at 2 kPa. The mean is 40 °C at a 20 °C room setpoint. For the synthetic water properties the two tested spreads require 18 and 22.5 l/h. Different COP values deliberately reverse the supply and electrical ranking. Tests also cover missing maps, ambiguous cells, boundaries, source failure, stale selections and cancellation.
