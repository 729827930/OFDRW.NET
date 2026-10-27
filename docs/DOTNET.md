# .NET target decision

Decision date: 2026-10-27 UTC. Target framework: `net10.0` for all initial libraries, tests and the CLI.

[Microsoft's support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core), checked on the decision date, lists .NET 10 as active LTS through 2028-11-14. .NET 8 and .NET 9 reach end of support on 2026-11-10. This long-running migration therefore starts on the supported LTS with the longer remaining lifetime. No unsupported .NET Framework or Java runtime requirement is introduced.

`global.json` requests a stable 10.0 SDK and rolls forward to the latest installed feature band within that major/minor. This is an SDK selection policy, not an instruction to remain on an obsolete patch; use current servicing updates. The first local verification used SDK **10.0.403**, runtime **10.0.14**, on Debian 13 linux-x64. No workloads were needed.

The initial projects reference only each other and the framework. `NuGet.Config` clears package feeds so ordinary restore does not consult user-configured credentialed feeds. Tests use a standalone executable with explicit exit status and JUnit output instead of a framework package. Font, rendering, PDF and crypto libraries have not been selected; adding any requires recording exact versions, licenses and platform behavior in the dependency audit.

The SDK was absent from the selected container, so a private local installation was made at `/workspace/.toolchains/dotnet`, outside the project Git repository. SDK first-use and named mutex paths were redirected through `DOTNET_CLI_HOME`, `XDG_DATA_HOME` and `XDG_RUNTIME_DIR` to task-specific `/tmp` directories because the container user's home is read-only. `HOME` was not changed. These container-specific paths are not required by the library and are not committed toolchain binaries.

No older framework target is promised. A later multi-target decision must be justified by actual consumers, supported runtimes, dependency compatibility and test evidence.

The third increment adds `Ofdrw.Font` and `Ofdrw.Graphics`, bringing the solution to eight projects, still without external NuGet runtime dependencies. Local framework-dependent CLI publish output was exercised on Debian 13 linux-x64 in a new directory with an empty executable PATH; the installed .NET runtime was supplied through DOTNET_ROOT. This is local packaging validation, not deployment or NuGet publication. Windows acceptance has not run. Test-only Python/Java/Poppler tools and font licenses are recorded separately in INCREMENT-03.md.
