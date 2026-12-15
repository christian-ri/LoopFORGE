# Third-party notices and material boundaries

- Core, CLI and tests use the .NET 10 platform including System.Text.Json. The framework-dependent build has no additional NuGet package references. Consult the [.NET runtime distribution](https://github.com/dotnet/runtime) and its licence and third-party notices for the exact build. Preserve matching notices with any local self-contained build. See [SBOM](docs/sbom.cdx.json).
- The Windows lab command resolves RevitAPI and RevitAPIUI from a local licensed Autodesk installation. No redistribution rights are assumed. These files are excluded from the portable build and source distribution.
- The SVG at `docs/assets/LoopFORGE.svg` was supplied by the project owner. It is embedded in HTML reports. Verify rights before distributing source, binaries or reports externally. Fonts are requested from the viewing system.
- Example curves, settings, costs, temperatures, workflows and readings are synthetic. Documentation and fixtures await a separate licence decision. No manufacturer library or protected standard text is bundled.
- GitHub Actions for [checkout](https://github.com/actions/checkout) and [SDK setup](https://github.com/actions/setup-dotnet) are pinned build tools. Python is optional for the separate reference calculation. These tools are not shipped with the application.

Record new libraries, transitive packages, native binaries and datasets here and in the SBOM before adoption. Reconcile inventories against the exact release build and retain required notices.
