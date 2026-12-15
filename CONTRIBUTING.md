# Contributing

Start with the [backlog](BACKLOG.md), [requirements](docs/requirements.md) and [roadmap](ROADMAP.md). Use a small, independently reproducible synthetic case for each behavior. Link the requirement ID in the change description. Write English commit messages and documentation. Keep numerical work separate from rendering and host integration.

Describe assumptions, units, validity range, failure states, implementation choices and numerical tolerances. Include an independent check, the commands run and any remaining validation gaps. For architecture changes add a dated decision record with alternatives and rollback considerations. Run the [verification suite](docs/verification.md) on a clean checkout.

Only supply work you are authorized to share. Do not include proprietary models, family libraries, manufacturer tables, paid standard extracts, credentials or decompiled material. Document dependency versions and terms. External contributions and public redistribution await an owner-approved licensing policy.

## GitHub Actions budget

[Verify](.github/workflows/verify.yml) runs a single Linux job for portable build inputs on pushes to main and pull requests targeting main. Ordinary documentation edits, standalone feature branch pushes, tags and adapter-only changes skip that job. The embedded logo is a build input. Superseded runs for the same event, ref and platform are cancelled. Each job has an eight-minute timeout. Dependency updates are grouped by ecosystem.

Use the manual workflow to select one OS for platform-specific verification. Windows and macOS are opt-in. The portable Windows job still requires a separate [Revit lab check](adapters/LoopForge.Revit2027/README.md) for host changes. Run local tests before pushing and group related changes into a single push.
