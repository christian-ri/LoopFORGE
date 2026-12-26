# Evidence and hydraulic balancing worksheet

## Workflow

1. Open a building or a Revit project snapshot in Desktop. In the review and export view choose the input review. Search for a room, value, source or input path. Filter the list or select several values sharing the same reference. Only assign a common source or reviewer after checking the whole selection.
2. Enter evidence and, for reviewed values, the reviewer. Save a project revision. Form details are separate from calculated data. They can contain personal information in the project, recovery file, evidence index and export. Keep these files private.
3. Calculate room loads. The load report includes every storey and leaves hydraulics open. After designing the active storey and configuring TwoPipe, export the storey study for the pump and valve data. A standalone network has an evidence index but lacks the room and building basis for a residential worksheet.
4. For Revit use the Desktop handoff to edit the same project fields, then reopen the saved copy in the host. Native balancing uses the current model pipe lengths. Its worksheet checks those lengths against the compiled pipe set and records them separately from manual leads. Revit 2027 runtime acceptance is pending.
5. The report links to `verfahren-b.html` for reading or printing, `verfahren-b.json` for transfer, and `evidence.json` for the itemized inputs. Check the open items before transferring any values. The Fachbetrieb is responsible for physical checks, settings, handover and the applicable official form.

## EVD-01 · provenance

PHY-001, PHY-002, SYS-005 and SYS-006 apply. The inventory walks the writable project input contract including implicit numeric zeros, flags and enum defaults. Read-only calculations and the evidence ledger itself are excluded. Background image and drawing payloads are represented by a digest. The local panel converter retains only its existing portable reference. Missing bridge and heating-up inputs and unfilled form fields appear as null with no approval. Some form fields are conditional. Optional objects that were never selected do not create engineering values.

Each entry records a JSON Pointer, displayed value, fingerprint and one of three states. Untagged entries default to assumed. Source snapshots with a host frame and native model lengths have an explicit Revit source. Editable copies remain assumptions until documented. Sourced entries require a reference. Reviewed entries additionally require a reviewer. Manual records carry a timestamp with offset. These are declarations, without identity verification or a digital signature. Changing a value or its owner invalidates the association. Anonymous array members use a conservative whole-member fingerprint. Reordering elements may require renewed review. Duplicate keys, stale edit dialogs and attempts to approve missing values fail closed. Evidence metadata is excluded from the standalone hydraulic design digest so field observations keep their physical revision. A separate input file digest can still change.

## EVD-02 · editable transfer data

The scope is German residential planning. See the [VdZ form selector](https://vdzev.de/service/formulare-hydraulischer-abgleich/), [individual measures](https://files.vdzev.de/pdfs/hydraulischer-abgleich-einzelmassnahme/VDZ_Formular_HydrAbgleich_Einzelmassnahme_BEG.pdf) and [residential efficiency houses](https://files.vdzev.de/pdfs/hydraulischer-abgleich-effizienzhaus/VDZ_Formular_HydrAbgleich_Effizienzhaus_BEG.pdf). The worksheet does not embed or sign the original forms. A user selects the applicable variant. Single-pipe and non-residential systems are outside this mapping.

| Output | Origin and boundary |
| --- | --- |
| Applicant, postal and site addresses, business, variant, comments | Explicit project fields. No inference from project name or model location. |
| Expansion vessel, fill pressure in bar and differential controller | Field declarations entered separately. PLANT-007 prohibits deriving fill pressure from the network datum. An empty field stays open. |
| Rooms | Storey, ID, area, setpoint, design load including any external reference, sizing target and remaining deficit. No substitution of room demand or sum of room targets for the building heat balance. |
| Pump circuit | One shared supply and common mixed return per solved storey. Radiators and floor outlets are indicated on that circuit. They do not each receive a copy of the pump head. Separate storey studies cannot be summed into a building pump selection. |
| Flows and return | THM-001 through THM-004. Sum target flows for comparison. Take the actual calculated pump flow in m³/s times 3,600,000 for l/h. Use the plant inlet and receiver outlets from the energy balance, in K minus 273.15. An infeasible thermal balance leaves returns open. |
| Head | HYD-001 and PLANT-001. For finite positive density and finite nonnegative pressure gain, H in m equals negative pump drop in Pa divided by density in kg/m³ and standard gravity 9.80665 m/s². Use the calculated operating point. The minimum path budget at requested flows uses the least restrictive available valve settings and excludes regulating reserve. |
| Outlets | HYD-009. Sum losses of the local supply pipe, optional coil, receiver, return pipe and valve. Common supply, source and return are excluded from this local subtotal. Keep pre-balance and calculated flows distinct. Omit a setting proposal for incomplete routing, undercapacity, excessive floor branch pipe loss or infeasible hydraulic or energy results. |

The worksheet is always a draft. No validated German calculation profile is shipped. No project flag, named reviewer, user-defined network limit profile, successful solve or amount of evidence can bypass this. Outstanding release evidence includes authorized applicable editions of DIN EN 12831-1 and DIN/TS 12831-1 for Germany, a reviewed implementation of national climate and design conditions, boundary and ground procedures, ventilation, thermal bridges and intermittent heating, qualifying emitter and valve data, a reviewed procedure for balancing and commissioning, independent reference cases and professional validation. The [engineering rulebook](engineering/LoopFORGE-Physics-Rulebook.md) gives the source boundaries. No new normative factor was introduced.

## Reference cases

See [EvidenceCases](../tests/LoopForge.Tests/EvidenceCases.cs). For synthetic constant-density water with 1,000 kg/m³ and 4,000 J/(kg K), 200 W at 10 K requires 18 l/h. A 1,052.546479 Pa pump gain gives 0.107329871 m. A declared 1.3 bar fill pressure is unchanged. The two-pipe test independently accounts for the two laminar legs, receiver, source and valve. Additional checks cover missing values versus zero, changed owner, changed source data, LPFG replay, a fully reviewed draft, changed native lengths, incomplete projects and infeasible returns.
