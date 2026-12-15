# ADR 001 · Prototype boundary and owner decisions

**Proposed · 2026-12-15.** All decisions below are reversible experiments. No production architecture or distribution approval is implied.

| Decision for the experiment | Reason and trade-off | Decision for the owner before adoption |
| --- | --- | --- |
| C# on net10.0, Visual Studio solution, platform-neutral CLI | [Supported LTS](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) with a candidate Revit 2027 host. An older host may need an out-of-process bridge. | Select host versions, Windows lab, packaging and support window. |
| Typed records, one Core, versioned JSON, no external NuGet packages | Fast review and offline reproduction. Changing a public schema will require migrations. | Confirm identifier scope, units, exchange format and BIM retention policy. |
| Fundamental cycles and dense damped Newton | Enforces continuity by construction. Dense factorization is intended for small benchmarks. Compare sparse nodal gradients before scaling. | Agree target network size, timing, verification thresholds and independent reviewer. |
| Synthetic, fixed-property liquid and finite valve settings | Reproducible whole-network comparisons without commercial data. Limited physical scope. | Choose licensed datasets, first market, standards review and acceptance authority. |
| English internal artifacts, SI, local reports | Stable interchange. Regional display and localization can be added at the boundary. | Decide first UI/report locales and distribution channels. |
| Apache-2.0 proposed for original source only | Separate terms are required for marks, data and vendor artifacts. | Confirm rights, patent/disclosure review, contribution policy and final licence before publication. |

Considered a separate assembly per capability, a database-first model and a full BIM add-in as the first deliverable. These would couple numerical verification to deployment choices. Reassess after an extraction spike and a measured large-network benchmark. Record replacements in a subsequent ADR.
