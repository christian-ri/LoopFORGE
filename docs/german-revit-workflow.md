# German building design in LoopFORGE

The initial target is Germany and Revit 2027 on Windows. The desktop and the Revit command share the building data, calculation and report modules. The Revit adapter remains a read-only host prototype.

## User workflow

- **Neues Projekt** defaults to **Gebäude planen**. Use **Rohrnetz untersuchen** on the home screen for a detached hydraulic study. Building projects start with location and assemblies, then use the plan, room loads and emitter results.
- In Revit select rooms or MEP spaces from one level. Run **LoopFORGE · Heizlast und Heizflächen**. Save the captured project, complete the location, enclosure and room values in the standalone app, and reload the project into the Revit command with the same room selection.
- The command compares the source model, room IDs, revisions, contours and captured heights. It keeps Revit read-only. IFC and DXF exports are reference geometry. Host installation and acceptance still require licensed Revit 2027.
- In the desktop room details, open **Heizflächen**. Enter the floor share and attach a documented radiator characteristic if needed. The floor design consumes its share of the demand. Its credited output is capped at that share and the radiator targets the remaining demand. An unavailable characteristic leaves a deficit. In mixed rooms the radiator summary is separate from the manifold hydraulic graph.

## Calculation contract and release gates

Use the [climate workflow](climate.md) for German postal-code lookup and offline project replay. The standalone app can capture separate storey plans and roof and terrain intent. Revit captures one level. The desktop and CLI heatload command support multiple storeys within the flat-roof screening scope. The desktop designs circuits per storey. All three use the checked building service. The CLI building command requires --storey ID for multi-level projects. Revit capture remains limited to one level. [Geometry boundaries](building-geometry.md) The [calculation reference](engineering/building-calculation.md) documents the implemented load, layout, emitter and hydraulic models and their validity limits.

The radiator evaluator accepts a reference power, arithmetic mean excess temperature in kelvin, exponent, declared minimum and maximum mean excess temperature in kelvin, and source. It evaluates `P = P_ref (ΔT_mean / ΔT_ref)^n` inside the supplied range and reports missing or inapplicable curves. At the design spread, the sizing flow corresponds to the lesser of capacity and remaining demand. The optional user-supplied quadratic resistance gives `Δp = k Q²` at that sizing flow. No default hydraulic resistance, certified product data or EN 442 extrapolation is supplied. Floor and radiator use one common supply and return setting in this milestone.

The integrated building load is a screening calculation. A defensible German release still needs the applicable DIN EN 12831-1 and DIN/TS 12831-1 calculation procedures, documented national climate data, reviewed treatments of ground losses, thermal bridges, ventilation and building aggregation, and independent reference cases. Documented external room design loads can already act as the sizing target. Confirm the regulatory and product method before declaring a released calculation. See [DIN Media](https://www.dinmedia.de/de/vornorm/din-ts-12831-1/316645651) and the [BDH floor design guidance](https://www.flaechenheizung-bdh.de/publikationen/grundlagen/grundlagen-details/teil-3-die-raumflaechenintegrierte-flaechenheizung-kuehlung).

Further milestones are native Revit acquisition and review of bound surfaces, material layers and openings, model write-back on explicit approval, manufactured system curves for floor heating, buildable leads and a combined hydraulic network. The Bungalow remains a geometry and workflow fixture with assumed construction values.
