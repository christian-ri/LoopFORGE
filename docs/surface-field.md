# Spatial temperature check

UFH-007, THM-001 and GEO-004. Choose **Temperaturfeld prüfen** on a routed circuit or run `loopforge field building.lpfg EG BAD-01 local.surface.json artifacts/check.json`. The inputs below are required from a documented assembly. There are no bundled product defaults.

| JSON field | Meaning |
| --- | --- |
| reference | Source, assembly revision and applicability |
| conductivityWMK | Homogeneous slab conductivity in W/(m K) |
| aboveAxisM, belowAxisM | Thickness from pipe axis to each slab face in m, each greater than the pipe radius |
| pipeConductanceWMK | Linear conductance in W/(m K) from water to the local slab node, excluding resolved slab and face paths |
| filmM2KW, lowerM2KW | Linearized upper film and lower face to receiving environment resistance in m² K/W |
| columns, rows, depthSteps | Coarse XY grid counts (2–48) and intervals on each side of the pipe plane (1–8) |
| peakToleranceK, energyToleranceW | User acceptance limits on peak and flux changes between grids |

The existing cover is added once above the slab. The assembly's water-referenced downward resistance is not used as a face resistance. Fixed upper air and lower temperatures come from the circuit. Side faces are insulated. Supply flow uses the solved branch flow when available, otherwise the design target. Properties are constant. The separate field does not feed additional watts into the building calculation.

The mesh has nodes at the top face, pipe axis and bottom face. Half volumes terminate at the outer faces. Each connection uses conductivity times area divided by nodal distance. For a stream segment of length L in a cell at T, its temperature excess at exit equals the inlet excess multiplied by exp(−G′L/C), with C equal to mass flow times specific heat. Traverse straight segments and actual semicircles in flow order. Midpoint sampling uses at least eight samples per smallest horizontal cell length. Coalesce only consecutive samples in the same cell. The slab iteration requires changes below 10⁻⁹ K and water versus boundary heat closure within 10⁻⁵ W.

Double the resolution in each direction and report both grids. A grid discrepancy above either tolerance blocks evaluation. Exceeding the room surface limit is infeasible. A passing result requires review. This line-source model does not resolve material interfaces, the inside of a pipe, edge bridges, time dependence, or the effect of uninsulated leads. Grid agreement alone cannot verify the physical inputs. Symmetric-boundary and isothermal reference cases are in [FieldCases](../tests/LoopForge.Tests/FieldCases.cs).
