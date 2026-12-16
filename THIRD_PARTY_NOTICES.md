# Third-party notices and material boundaries

The preview uses .NET 10. The Core library has no third-party package references. The desktop and CLI restore external libraries. Every packaged preview contains a Notices directory with the resolved dependency list, NuGet package checksums, upstream source links, packaged copyright notices and runtime licence files. See the [example inventory](docs/sbom.cdx.json). Reconcile notices with the exact installed dependency versions before any licensed release.

- Avalonia Desktop, Inter integration and Fluent theme 11.3.23 use the [Avalonia MIT terms](docs/licenses/Avalonia.txt). The embedded Inter font has [separate OFL terms](docs/licenses/Inter.txt). Avalonia build statistics are excluded in the desktop project.
- [xBIM Essentials](https://github.com/xBimTeam/XbimEssentials/tree/e3c877712aeff39813219b9dd13383c266d07055) 6.1.605 is included unmodified. Copyright XBIM Ltd. Its source is available from the linked revision under [CDDL 1.0](docs/licenses/CDDL-1.0.txt). Retain source availability, attribution and notices when redistributing.
- [IxMilia.Dxf](https://github.com/ixmilia/dxf) 0.8.4 and the managed rendering and supporting libraries use MIT terms as identified in the package inventory. See the copyright lines in DEPENDENCIES.txt and the included [MIT text](docs/licenses/MIT.txt). Preserve native dependencies' separate notices including Skia, HarfBuzz and ANGLE when present.
- [ACadSharp](https://github.com/DomCR/ACadSharp) 3.8.67 reads DWG geometry under the [MIT terms](docs/licenses/ACadSharp.txt).
- [PDFium binaries](https://github.com/bblanchon/pdfium-binaries) 160.0.8193 render PDF plans locally in supported desktop packages. See [PDFium and third-party notices](docs/licenses/PDFium.txt).
- The bundled [mepbau climate dataset](data/climate/ATTRIBUTION.txt) version 1-64bcc3f1 uses CC BY 4.0 with identified upstream sources. It remains separate from the software licence and manufacturer data.
- The [runtime](https://github.com/dotnet/runtime) distribution includes licence and third-party notices. The optional Windows commands reference licensed Autodesk assemblies locally. No Autodesk binaries or redistribution rights are included.
- The project owner supplied the SVG at docs/assets/LoopFORGE.svg. The app icons use its geometry. Verify artwork rights before release. Synthetic examples are for testing. No manufacturer library or protected standard text is bundled.
- GitHub Actions use pinned checkout, setup-dotnet and upload-artifact. Python, IfcOpenShell, ezdxf and openpyxl are separate build or verification tools.

Project licensing, dataset rights, documentation and artwork remain subject to owner review. The inventory is a technical aid. It does not record a legal clearance.
