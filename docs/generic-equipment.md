# LF-G1 generic equipment

BIM-G1 requires independent system identities, matching port faces and bore sizes, and no new unmeasured pipes. All geometry is in metres. Generic visual proportions have no engineering or purchasing significance.

| Type | Geometry and connections |
| --- | --- |
| HeatSource | Cabinet with base and control panel. One supply to the pump and a return collector. |
| Circulator | Flanges, rotor and discharge collector. A bottom supply inlet mates directly with the source. |
| Manifold | Separate supply and return rows with one pair per feed or branch. |
| ControlValve | One directly mounted supply inlet and one supply outlet for the branch. |
| Radiator | Ribbed panel inside the entered width, depth and height. One supply and one return. |
| FloorCircuit | Centreline sweep with the actual semicircular turns. Endpoints follow the solved panel. |

Run `loopforge library artifacts/library.html` for the offline viewer or `loopforge library artifacts/library.json` for the illustrative definitions. The geometry is generated in Core. The example sizes and sample coil never enter a calculation. Rotate the model using drag or arrows, use the wheel to zoom, and switch between top and isometric views. A coloured marker identifies each supply or return port, including those on the underside.

The Revit 2027 command **Platzieren** uses the local mechanical equipment family template and creates new RFA files. Identical part and connector geometry shares a family within one placement. Repeated valve instances retain independent LF_ID values. A source-mounted pump and one supply valve per branch map to the existing pump and branch-valve edges. Facing connector pads mate directly, so no fictitious length enters the pressure calculation. Flex lengths still come from Revit. The schematic dimensions apply only to this generic series. No manufacturer library or Autodesk template is redistributed.

The adapter checks every connection during placement and rejects open ports. The existing preview and version check also protect pump and valve writes. Pump drop is signed, so pressure gain appears negative. Older manifests have no separate devices and are never silently upgraded. Additional risers and secondary pumps in a separate duty study are not placed by this one-level command.

Run the licensed Revit 2027 lab on a disposable model before use. Verify family generation, connector classification and direction, two equal valves sharing a type, transaction rollback, measured flex lengths, identifiers after reopen and stale conflict handling. Portable tests validate geometry and connector offsets only.

## Coil and feed elevation

BIM-G1 / GEO-004. The model level is the coil centreline datum. Place every supply and return waypoint at the negative lead depth relative to this plane. The terminal rises into a downward-facing pad, including the last plan waypoint below the coil. At 120 mm depth, the pad occupies the last 10 mm of the transition. The remaining geometric rise to its face is 110 mm. Revit measures the created flex pipe including the actual manifold approach. The portable design uses the complete vertical transition. Do not add a second rise to the host length. Verify bend radii and sweeps on the actual model.

The optional native lab uses the same synthetic mixed-emitter fixture as the portable check. It requires all six families, connected ports and persisted instance identities. It cannot certify field installation.
