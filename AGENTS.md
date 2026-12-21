# OFDRW.NET workspace rules

This is an independent, incremental, pure .NET port of the pinned public OFDRW source. Keep all work in this repository. Do not read or copy unrelated business repositories, credentials, application data, or real database services.

- Start with [README.md](README.md) and [docs/USAGE.md](docs/USAGE.md). The project has no subscription or model dependency. Use the model/tools actually authorized and available in the session, report limitations, and do not silently invoke paid fallback services.
- In the original managed worktree, every SDK caller must first source `/tmp/ofdrw-env42.sh` and explicitly retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`. Do not change that original CLI Home or rely on `DOTNET_SKIP_FIRST_TIME_EXPERIENCE`. For the user-requested fresh-clone handoff validation and future machines, source the tracked `scripts/dev-env.sh`; its isolated per-clone CLI Home and explicit certificate-generation disable are the portable setup. No old temporary script is required there. Use default sandbox permissions; if a mutex/permission failure or new sensitive side effect occurs, stop that action and report it instead of escalating. Do not read/export/trust/delete the existing development PFX or alter certificate stores; cleanup requires separate authorization.
- Preserve the upstream MIT copyright/license and separately audit third-party source, dependencies and font assets.
- Implement real behavior with evidence. Do not add placeholder APIs that imply layout, conversion, merge, cryptography or signature support.
- Record exact upstream paths, supported subsets, tests and remaining behavior in the migration inventory; complete means reviewed parity, not file-count progress.
- Build with `dotnet build OFDRW.NET.sln -c Release`; run the standalone suite with `dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/test-results.xml`. `dotnet test` is not the suite entry point.
- Usability acceptance also requires local publish output exercised from a fresh directory, output inspected by independent tools, explicit failure/Unsupported checks, and a recorded platform/runtime. Expand licensed OFD/PDF reference coverage as features land. Do not infer interoperability from the project's own reader/writer round trip; Java may be isolated test reference only. Never claim Windows acceptance without running it.
- Keep build artifacts and toolchain installations out of Git. Do not publish NuGet packages or deploy.
- GitHub upload is limited to this independent repository at the exact new remote verified by the parent task/user. Never push it to an existing business repository's remote.

- After each completed and checked iteration, normal fast-forward push to the existing public org remote `origin/main` (`ofdrw-net/OFDRW.NET`) and fetch/verify the result. Never force push or deploy. A denied action stays stopped; do not change tools or routes to bypass it.
- Keep source, uncommitted work and unique necessary evidence. Do not create cumulative recovery copies each iteration. Use Git plus tracked fixtures/reproducible compact evidence.
