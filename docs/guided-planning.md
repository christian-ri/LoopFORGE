# UX-07 · Guided building design

Open or create a building project. Desktop opens the guide on first use and remembers the choice between **Planungsassistent** and **Fachansicht** locally. The home screen, explicit examples and separate network editor remain available. Direct expert pages stay in the sidebar. Use **Zum Assistenten** after drawing geometry or editing a detailed setting. The project, selected storey, room, plan viewport, history and engineering results belong to the same workspace.

| Step | User action | Calculation and review |
| --- | --- | --- |
| 1 · Gebäude | Enter the location, check the climate source, define storeys and review the envelope. Select a storey or start drawing. | Every storey needs rooms. Revit owns captured geometry. Imported envelope assumptions require review where loads depend on them. |
| 2 · Räume | Click a room on the load map, change its target temperature or open the full room inputs. | Display room W and W/m². Review missing allowances, unresolved walls and external load references. |
| 3 · Heizflächen | Select floor heating, radiators or a split. Review floor data and zones, radiator positions and distribution inputs. | A split applies to the emitter sizing target. A floor share of 100% with existing radiators leaves them available for residual demand. A change preserves existing positions, evidence-bearing product records, geometry and sizing reserve. Add a radiator explicitly if required. |
| 4 · Ergebnisse | Examine active-storey loads, deficits or reserve by room, pump flow and warnings. Click a room to review its emitters. | Capacity at design conditions and solved network delivery have different meanings. Open the network, balancing or [temperature comparison](temperature-search.md) for the corresponding checks. Room targets across all storeys are shown separately from the active level. |
| 5 · Dokumente | Check the evidence register, fill in declarations, export a report and save the project. | The load report covers all storeys. A design report covers the selected level and includes available plan and graph outputs. The [procedure B worksheet](evidence-and-procedure-b.md) remains a draft. |

## Computation and invalidation

[PlanningGuide](../src/LoopForge.Application/PlanningGuide.cs) runs the existing checked building load and active-storey design in sequence. See [building calculation](engineering/building-calculation.md) for the underlying methods. The guide adds no physical law, data source, installation limit or implicit product selection. Missing inputs remain visible. A rejected load calculation leaves export unavailable. A failed emitter design can retain the current load report. A partial design retains its warnings and the normal export restrictions.

Desktop waits 250 ms after a committed edit in the guide, undo, redo or a change of storey. This interval only groups UI events. A single worker per workspace evaluates the immutable input. Leaving the guide, replacing the project or changing the input cancels publication of older work. An individual solver call can finish in the background. Results are accepted only for the current request, project instance and level, with local file and model checks. Switching guide steps reuses current results. Direct expert workspaces keep their explicit calculation commands. Returning to the guide refreshes missing results. Neither a calculation nor a step change saves or writes back the project.

While a calculated building stays open, Desktop checks the saved file revision and same-user model notices every two seconds in the background. A changed or missing file clears cached designs and disables export. Reload the changed copy or use **Kopie speichern** to keep local inputs in another file. No timer check replaces the write and export guards. A delayed result for a superseded project or saved hash is discarded.

The Revit 2027 planning window has five shortcuts above the existing expert commands. The review entry opens the guide. It uses the captured single level after host preflight, checks project and zone revisions and runs the same use cases on project data. Auto-update occurs on opening the guide and after accepted changes while it is visible. The host actions are serialized. A separate write preview is still required. Desktop handles detailed evidence editing.

## Acceptance

- [Portable cases](../tests/LoopForge.Tests/GuideCases.cs) compare both workflows on identical input and independently check 200 W divided by 1000 kg/m³, 4000 J/(kg·K) and 10 K, giving 0.000005 m³/s or 18 l/h. They also cover cancellation, incomplete inputs, a 275 W load-only result, 25% of a 220 W target and 200 + 420 W across separate storeys.
- The packaged Desktop smoke test captures all five steps, changes the mixed share through the dialog, checks mode persistence, undo, redo and stale-result rejection. Run the package script on each target platform.
- Native Revit acceptance is pending. Exercise the review and ribbon entry points with missing and reviewed geometry, edit a room, confirm the updated load, import changed zones, synchronize after Desktop edits, check external conflicts and verify both report modes. Compare saved inputs and results with Desktop on the same revision.
