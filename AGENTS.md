# OFDRW.NET workspace rules

This is an independent, incremental, pure .NET port of the pinned public OFDRW source. Keep all work in this repository. Do not read or copy unrelated business repositories, credentials, application data, or real database services.

- The latest explicit user instruction selects `gpt-6-astra` with high reasoning for subsequent OFD work (after increment208). Do not silently switch models as a capacity fallback.
- In this execution environment, every SDK caller, including independent test/review agents, must first source `/tmp/ofdrw-env42.sh` and explicitly retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`. Do not create an alternate CLI Home or rely on `DOTNET_SKIP_FIRST_TIME_EXPERIENCE`. Use default sandbox permissions; if a mutex/permission failure or new sensitive side effect occurs, stop that action and report it instead of escalating. Do not read/export/trust/delete the existing development PFX or alter certificate stores; cleanup requires separate authorization.
- Preserve the upstream MIT copyright/license and separately audit third-party source, dependencies and font assets.
- Implement real behavior with evidence. Do not add placeholder APIs that imply layout, conversion, merge, cryptography or signature support.
- Record exact upstream paths, supported subsets, tests and remaining behavior in the migration inventory; complete means reviewed parity, not file-count progress.
- Build with `dotnet build OFDRW.NET.sln -c Release`; run the standalone suite with `dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/test-results.xml`. `dotnet test` is not the suite entry point.
- Usability acceptance also requires local publish output exercised from a fresh directory, output inspected by independent tools, explicit failure/Unsupported checks, and a recorded platform/runtime. Use `scripts/acceptance.py` and expand licensed OFD/PDF reference coverage as features land. Do not infer interoperability from the project's own reader/writer round trip; Java may be isolated test reference only. Never claim Windows acceptance without running it.
- Keep build artifacts and toolchain installations out of Git. Do not publish NuGet packages or deploy.
- GitHub upload is limited to this independent repository at the exact new remote verified by the parent task/user. Never push it to an existing business repository's remote.
