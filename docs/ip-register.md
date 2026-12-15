# Intellectual property and prior-art register

**IP-01 · Research inventory, 2026-12-15.** This is an engineering provenance record. No patent search, legal clearance, freedom-to-operate opinion, trademark search or owner release approval is recorded.

The target repository [christian-ri/LoopFORGE](https://github.com/christian-ri/LoopFORGE) is public. Treat the first source push as public disclosure and retain its commit and timestamp in the project history. The [licensing decision](../LICENSE) remains open. Review future potentially sensitive work before pushing it.

| Area | Technical starting point | Boundary and follow-up |
| --- | --- | --- |
| Network hydraulics | Conservation laws, Darcy–Weisbach, Colebrook, graph cycle coordinates and [EPA technical literature](https://nepis.epa.gov/Exe/ZyPURL.cgi?Dockey=P10113EM.TXT) | Independent C# implementation. Record methods and cross-checks. No third-party solver source incorporated. |
| Heat and valve screening | Energy conservation and [capacity conventions](engineering/mathematics.md) | Synthetic characteristics only. Retain origin, licence and verification per imported record. |
| Panel routing | Elementary line and circular arc geometry | Investigate coverage planning, paired contour routing, obstacle clearance and variable-spacing controls before claiming differentiation. |
| BIM extraction | [Autodesk developer guide](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-API/files/Revit_API_Developers_Guide/Discipline_Specific_Functionality/MEP_Engineering/Revit_API_Revit_API_Developers_Guide_Discipline_Specific_Functionality_MEP_Engineering_Connectors_html.html) | Independent command source. Exclude vendor binaries and project content from source control. Review SDK and deployment terms separately. |
| Work graph and traceability | Topological scheduling and signed engineering flows | Investigate existing BIM-to-work-package, commissioning and synchronization systems. Keep provenance for references. |
| Identity | User-supplied LoopFORGE name and SVG | Preserve the supplied artwork. Confirm mark and asset rights before public distribution. |

### Review procedure

Keep engineering usefulness, patent novelty, copyright permission and territorial freedom to operate as separate reviews. Before public disclosure, list proposed inventions with dates, contributors and independently derived evidence. Search relevant literature and official patent databases for geometry generation, thermal optimization, BIM synchronization and automatic work sequencing. Record search terms, jurisdictions, dates, result IDs, status checks and claim relevance in a restricted review record. Escalate plausible matches and disclosure decisions to qualified counsel. No patent conclusions can be inferred from missing entries.

Never reverse engineer a competing application or reproduce its UI, architecture, proprietary database or protected content. Use lawfully accessible references. Record source versions and licences before adding data or code. Keep commercial inputs and customer models outside the repository. Review the [proposed source terms](../LICENSE), documentation, fixtures, logo and third-party rights separately.
