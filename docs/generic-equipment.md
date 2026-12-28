# LF-G2 generic equipment

BIM-G1 and BIM-G2 cover six generic assemblies for layout review and one-level Revit 2027 placement. The models are independent approximations for early planning. They carry no performance rating, stock identifier, installation approval or manufacturer geometry. All lengths in the project and symbol JSON are in metres. The forms display millimetres. Angles, clearances and visual detail must be checked for the selected installation.

## Use in a project

Open **3D-Bauteilbibliothek** under **Heizsystem und Grenzen**, in the surface planning tools or in the Revit heating dialog. Drag to rotate and use the wheel to zoom. Orange shows a supply connection and blue shows a return connection. A pump has two supply connections. The symbols identify the circuit side independently of the direction of fluid travel.

- Change templates in the left pane. The preview changes while typing. The desktop reset applies to the selected template. Cancel discards all edits. Applying a change invalidates previous results. Recalculate before relying on the geometry.
- Open **Projekt · letzte Berechnung** after sizing to inspect the calculated positions, field paths and branch counts. Editing a template leaves this snapshot unchanged until recalculation.
- A radiator template initializes new positions. For a specific room use **Anschlusslage und Montage** in its radiator position. Selecting performance data keeps the connection choice separate. Positions with different connections should be entered separately.
- The floor tube and candidate spacing list apply across the project. Set the pattern for the active level. The first spacing drives the illustration. The routing engine checks the eligible spacings per panel. Provide the documented loss coefficients for 90° and 180° turns and a source when changing from the default meander. Installation limits and protected areas still apply.
- Store the project as an LPFG file. Older documents without equipment settings continue to load. Newly generated panels default to bottom right. The top connection option remains available. Existing Revit instances retain their original identities and geometry.

## Geometry and design inputs

These generic starting points reflect examples in public technical literature consulted on 2026-12-28. They do not establish market prevalence or certify interchangeability. The project keeps supplier evidence and operating curves separate. No catalogues, images or proprietary families are included.

| Assembly | Adjustable inputs and starting geometry | Dimensional references |
| --- | --- | --- |
| Circulator | Face-to-face length 180 mm, alternative 130 mm. Adjustable union and motor diameters, projection, control side and display. Vertical threaded casing, transverse shaft, motor, control panel and dial. | [Wilo 180](https://wilo.com/ch/de/Services/Tools/Austauschspiegel/de/wilo/stratos-pico-2015-2021_id145/4132453) and [130](https://wilo.com/de/de/Service/Tools-Downloads/Austauschspiegel/de/wilo/stratos-pico-oem_id60086/4151916) |
| Floor and radiator manifolds | Independent templates. Automatic occupied pair count or 1–60 positions, pitch 50 mm and vertical bank centres 195 mm. Adjust depth stagger, rail diameter, end margin, lower elevation, feed side, hot bank, meters and drain hardware. The gallery illustrates six pairs. | [Caleffi 01144, page 8](https://www.caleffi.com/sites/default/files/media/external-file/01144_de.pdf#page=8) for the two centre distances |
| Radiator | Example 1000 × 600 × 102 mm W × H × D. Bottom left, centre or right at 50 mm centres, side left or right at height minus 50 mm, or top. Override spacing, edge inset, depth from back, lift, front style and supply order. | [Purmo Ventil Compact dimensional drawings](https://www.purmo.com/docs/P_TEC_KHK_1-2021_DE_210212_web.pdf#page=19) |
| Floor circuit | 16 × 2 mm tube, alternate 14 × 2 mm. Candidate list starts at 120, 150 and 200 mm. The independent gallery illustrates 150 mm, plus other spacings and meander, double meander, bifilar and hybrid examples. | [Uponor Nubos tube sizes](https://www.uponor.com/de-de/produkte/fussbodenheizung-und-kuehlung/nubos-nassbausystem) and [Siccus spacing example](https://www.uponor.com/de-de/produkte/fussbodenheizung-und-kuehlung/siccus-trockenbausystem) refer to different systems |
| Inline control valve | 95 mm starting length. Adjustable body and head diameters, projection and control side. Direct supply mounting reverses the inlet for a downward branch. | [IMI V-exact II drawing, straight DN 15, L2](https://assets.imi-hydronic.com/Documents/Catalogues/German_Int/PDF_low/V-exact-II_IN_DE_low.pdf#page=7) |
| Heat source | Cabinet 440 × 720 × 335 mm W × H × D. Alternative depth 369 mm. Adjustable row spacing, elevation and display. | [Vaillant cabinet dimensions](https://www.vaillant.de/documents/download/72577#page=27) |

The colours, threads, fittings, brackets, mounts, visual proportions, offsets, control panels and illustrative connection bores are design choices. A thread designation or DN does not determine the hydraulic inside diameter. The project distribution profile specifies feed bore. The circuit characteristic and the entered tube must agree. Templates never supply a pump curve, valve coefficient, rated output, material conductivity or installation minimum.

### Geometry checks

- Local X follows a horizontal rail, negative Y faces the viewer, Z points up. Mirror the plan Y coordinate once. The mating face is the base point plus 10 mm along the outward connector normal. Pump and valve lengths include both pads. Source, pump and branch valves mount face to face without an added pressure-loss length.
- For N outlet pairs the rail length is (N − 1) × pitch + 2 × end margin. One primary supply and return pair sits on the feed side. Each occupied branch receives two downward pads. Unoccupied pairs have blank caps and no open connectors. Too few available outlets leave affected areas unrouted or block the hydraulic graph. The 60-pair ceiling is a software limit. Verify fit and availability separately.
- Side radiator axes are centred vertically unless an edge distance is supplied. The distance is measured from the bottom on side connections and from the named side on lower corner connections. Centre and top pairs stay centred. The first axis is the upper side port or the left horizontal port. A reversal swaps supply and return. Overlapping bores and off-panel axes are rejected.
- GEO-004/005/006 and UFH-002/010 use the solved sweep including circular bends. Tube bore equals outside diameter minus twice the wall thickness. The supported modelling envelope is 10–25 mm outside, 1–5 mm wall and at least 6 mm bore. Candidate spacing is 120–350 mm. These checks complement the assembly limits. Matching tube dimensions, spacing and cover resistance are mandatory for thermal credit.
- HYD-002/003 use the same bore and roughness for the field, supply and return. Routing keeps the original 18 mm boundary buffer and 26 mm centre separation for tubes up to 16 mm. Larger tubes add half the excess diameter to the boundary buffer and the full excess to separation. These are geometric screening assumptions. See [building calculation](engineering/building-calculation.md) for the thermal and hydraulic scope.
- The coil centreline is at level elevation. Lead waypoints lie at the specified depth below this plane. A 120 mm depth leaves a 110 mm geometric rise to the lower face of a 10 mm pad. Revit measures the created flex including the approach. The portable model includes the vertical transition. Never add a second rise to a measured host length.

## Inspection and verification

Run the following with a fresh output filename. The HTML works offline. A project view shows anonymized assembly labels. The geometry can still reveal the plan. Treat these files as project data. JSON provides the first displayed symbol of each category including geometry, ports, dimensions and options.

```sh
loopforge library artifacts/library.html
loopforge library artifacts/library.json
loopforge library examples/bungalow.floor.json artifacts/bungalow.html
loopforge library project.lpfg artifacts/storey.html --storey EG
```

The Revit **Platzieren** command uses the local mechanical equipment family template. Identical geometry and type properties share a generated family within the operation. Instance IDs remain independent. The adapter writes LF_G2_ length and option parameters as design snapshots using the [Autodesk FamilyManager API](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-API-MainReference/files/html/3ac89d60-4b71-694f-002f-125d2e6565fc.htm). Edit geometry in LoopFORGE. Editing a family property in Revit does not flex these generated solids. The adapter rejects conflicting revisions and duplicate placement on a level. Replacing an existing system in place, automatic collision resolution, secondary pumps and risers are outside this command.

[Portable tests](../tests/LoopForge.Tests/EquipmentCases.cs) verify axes, spacing, mounting, sample and calculated curves, LPFG round trips and an independent laminar pipe reference. Run the [native lab](../tests/Revit2027/NativeSmoke.cs) with local Revit 2027 templates in a disposable model. Check type parameter readback, material appearance, connector normals and classification, direct mounting, measured flex lengths, equipment reuse, rollback and identity after reopening. Host acceptance remains open.
