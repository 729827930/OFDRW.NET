# Reproducible build contract

Use the exact SDK in `global.json` (10.0.403); automatic feature/patch roll-forward is disabled. Comparisons require the same committed source, SDK/compiler, build options and platform/runtime identifier. This is not a cross-SDK or cross-platform binary identity claim. Runtime still targets .NET10.

`Deterministic=true` alone does not remove source paths or freeze version inputs. Stage62 compared a precommit build carrying the real previous Git HEAD with a later build carrying the actual committed HEAD. Their absolute PDB paths and origin-derived SourceLink information also differed. The original binaries and failed comparisons remain evidence; the build fix never rewrites or normalizes a DLL/PDB to make hashes match.

`Directory.Build.props` maps this repository root to `/_/` for compiler/debug paths and sets the project's canonical RepositoryUrl. Origin-dependent implicit SourceLink is disabled, so a local source-bundle reconstruction and an ordinary checkout use the same debug-input policy. Debugging with these PDBs requires mapping `/_/` to the local source directory. Git InformationalVersion provenance is retained: canonical builds require a clean Git snapshot, and every DLL must contain its actual commit. Builds from different commits are expected to differ; metadata is not replaced with a fictitious shared revision.

The real comparison command below independently clones the clean source twice, using a repository origin and a bundle origin. It varies physical paths (including spaces, comma and equals), source-file mtimes, TZ and SOURCE_DATE_EPOCH. It publishes both trees with build servers disabled, then compares unmodified bytes of all11 product DLLs, all11 portable PDBs and the complete published file inventory. It binds source hashes and actual SDK/compiler hashes. A failure is a failure; no byte normalization, changed reference, fallback SDK or relaxed comparison occurs. Raw UTF8 path scanning is only a supplementary scan, not a complete PortablePDB parser.

In the selected environment every SDK caller, including an independent reviewer, must use the existing guard and CLI Home:

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
python3 scripts/verify_reproducible_build.py --dotnet /workspace/.toolchains/dotnet/dotnet --work-dir /new/owned/parent/repro
```

The parent of the new work directory must exist. The command refuses a dirty source tree and retains work/logs/report.json for inspection; it does not delete previous files. It estimates the two source/build peaks and reserves128MiB. This does not authorize certificate, permission, authentication, toolchain or unrelated project changes. A mutex/permission failure must be reported without elevation.

Actual verification results, platform/runtime, artifact hashes and any remaining old-byte attribution boundaries belong in the stage63 receipts. Full-library functional/visual parity and Windows/macOS/GUI/PDFUA acceptance remain separate. The migration inventory still counts14 actual modules and570 Java source mappings; this build-only change completes no upstream module.
