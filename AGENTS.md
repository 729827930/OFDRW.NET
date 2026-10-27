# OFDRW.NET workspace rules

This is an independent, incremental, pure .NET port of the pinned public OFDRW source. Keep all work in this repository. Do not read or copy unrelated business repositories, credentials, application data, or real database services.

- Use `gpt-6.1-sol` only for this migration, including independent review. Do not use a more expensive fallback.
- Preserve the upstream MIT copyright/license and separately audit third-party source, dependencies and font assets.
- Implement real behavior with evidence. Do not add placeholder APIs that imply layout, conversion, merge, cryptography or signature support.
- Record exact upstream paths, supported subsets, tests and remaining behavior in the migration inventory; complete means reviewed parity, not file-count progress.
- Build with `dotnet build OFDRW.NET.sln -c Release`; run the standalone suite with `dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/test-results.xml`. `dotnet test` is not the suite entry point.
- Keep build artifacts and toolchain installations out of Git. Do not publish NuGet packages or deploy.
- GitHub upload is limited to this independent repository at the exact new remote verified by the parent task/user. Never push it to an existing business repository's remote.
