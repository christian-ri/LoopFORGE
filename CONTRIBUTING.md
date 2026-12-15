# Contributing

Start with the [backlog](BACKLOG.md), [requirements](docs/requirements.md) and [roadmap](ROADMAP.md). Use a small, independently reproducible synthetic case for each behavior. Link the requirement ID in the change description. Write English commit messages and documentation. Keep numerical work separate from rendering and host integration.

Describe assumptions, units, validity range, failure states, implementation choices and numerical tolerances. Include an independent check, the commands run and any remaining validation gaps. For architecture changes add a dated decision record with alternatives and rollback considerations. Run the [verification suite](docs/verification.md) on a clean checkout.

Only supply work you are authorized to share. Do not include proprietary models, family libraries, manufacturer tables, paid standard extracts, credentials or decompiled material. Document dependency versions and terms. External contributions and public redistribution await an owner-approved licensing policy.

## GitHub Actions budget

[Verify](.github/workflows/verify.yml) uses one portable Linux job on matching pull requests and main pushes. Standard macOS and Windows jobs run on qualifying public main pushes after verification. Both package and test the actual executable. Manual verification defaults to Linux only. Enable the desktop checkbox to request both packages. No desktop build validates the proprietary Revit host. [Details](docs/delivery.md#delivery-and-cost-control).
