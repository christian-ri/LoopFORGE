# Revit 2027 · read-only extraction spike

**Preview 0.2 lab extension.** The manifest includes export and selection commands. Add test room, door, wall and equipment IDs to the piping selection. If a link instance is selected, the exporter includes supported linked categories and bounding corners transformed to host coordinates. Test a rotated and translated link twice under different instances. Use anonymized fixtures. Check unloaded links, missing bounds and element version strings. In the desktop app open the snapshot, choose the reviewed mapping and save a Revit selection from the matching row. Run Show reviewed component and verify exact host selection. Check rejection after a version change or in another document. No model transaction or parameter update is implemented. Both commands await a licensed host test.

**Unverified host build.** This optional Windows project is deliberately outside the portable solution. The extraction source has not been built against Autodesk assemblies or exercised inside Revit on the macOS development host. No Autodesk assembly is bundled.

## Lab procedure

1. Use a licensed Revit 2027 installation, matching API assemblies, compatible Visual Studio and .NET 10 SDK. Record the Revit build and verify [runtime guidance](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-WhatsNew/files/GUID-8D7A4715-EAF8-4BD1-BE78-061F900D0BCE.htm).
2. From the repository root run `dotnet build adapters/LoopForge.Revit2027 -c Release`. For a custom path pass `-p:RevitDir="D:\Apps\Revit 2027"`. Check that RevitAPI and RevitAPIUI are resolved from that host and excluded from output.
3. In a test profile, copy the example to a .addin file, replace the assembly path with the absolute output DLL path and leave LoopForge.Core beside it. Confirm the test vendor ID and [registration location](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-API/files/Revit_API_Developers_Guide/Introduction/Add_In_Integration/Revit_API_Revit_API_Developers_Guide_Introduction_Add_In_Integration_Add_in_Registration_html.html). Do not deploy the example unchanged.
4. Select known pipes, fittings and equipment in a disposable local model. Run the command from External Tools and choose an unused JSON filename. The [read-only transaction mode](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-API/files/Revit_API_Developers_Guide/Introduction/Add_In_Integration/Revit_API_Revit_API_Developers_Guide_Introduction_Add_In_Integration_Attributes_html.html) limits model writes.
5. Run `dotnet run --project src/LoopForge.Cli -- ports path/to/ports.json`. Compare distinct physical connections, coordinates in metres, open connectors, external references, duplicate instances and stable keys before and after reopening. Verify cancellation, unsupported selection, no document changes and no overwrite. Repeat for each supported host update.

## Mapping limits

Use [physical connector types and external references](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-API/files/Revit_API_Developers_Guide/Discipline_Specific_Functionality/MEP_Engineering/Revit_API_Revit_API_Developers_Guide_Discipline_Specific_Functionality_MEP_Engineering_Connectors_html.html) on selected MEP curves, family instances and fabrication parts. Snapshot coordinates are in the active document frame. One project information element key scopes element UniqueId and connector Id. Duplicate documents and edited families can invalidate identity. Check keys before reuse. No linked-model transforms, family editing, internal characteristic inference, model generation or host-side highlighting are implemented.

Preserve each physical assembly, map its document and element keys to the optional `bim` field of hydraulic links, and review each internal path and junction. Define a hydraulic source and a datum explicitly. A physical port pair alone cannot determine a characteristic or a boundary.

## Building study transfer

Select rooms or MEP spaces on a single level and run **LoopFORGE · Export selected rooms**. Open the `.lpfg` in the standalone app. The command records finish boundaries, unbounded height, IDs and revisions. It accepts straight, axis-aligned boundaries, including holes. Confirm heights and clear floor areas, add exposed walls and opening areas, set material and ventilation values and relocate the manifold before interpreting the study. Use the command in a licensed Revit 2027 validation session before distribution. The portable [bungalow example](../../docs/bungalow.md) already exercises the receiving workflow.
