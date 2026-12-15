# LoopFORGE development guide

Use English for code, comments, commits, issues and documentation. Localize report labels at the application boundary. Read [architecture](docs/architecture.md) and [requirements](docs/requirements.md) before changing contracts.

- Keep engineering code independent of Autodesk and UI assemblies. Keep host calls in supported callbacks.
- Preserve stable identifiers and explicit units. State validity ranges, assumptions, error behavior, derivations and references with numerical changes.
- Add a named requirement and independent reference test for a new law. Retain disconnected, reversed, singular and infeasible cases. Explain tolerance changes.
- Preserve source and manufacturer data separately from user assumptions, solved results and field measurements. Never turn computation into a site approval.
- Avoid invented product values, regulatory claims and fabricated installation instructions. Mark synthetic data. Review licences, SBOM, origin and disclosure before distribution.
- Verify with `dotnet build -c Release` and `dotnet test -c Release`. Exercise the CLI and compare `tests/reference.py` when changing hydraulic behavior. Revit host validation is separate. Keep generated outputs under `artifacts/`.
