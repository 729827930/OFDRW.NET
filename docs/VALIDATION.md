# Foundation validation

Verified on 2026-10-27 UTC with .NET SDK 10.0.403 / runtime 10.0.14 on Debian 13 linux-x64. This record describes the initial foundation milestone, not full OFDRW compatibility.

## Results

| Check | Observed result |
| --- | --- |
| Release solution build | Passed, 0 warnings, 0 errors; all six C# projects |
| Standalone regression suite | **36 / 36 passed**; [recorded JUnit result](verification/foundation-tests.xml) |
| Independent `gpt-6.1-sol` review/build/test | **36 / 36 passed**, 0 warnings/errors; [review record](REVIEW.md) and [independent JUnit](verification/independent-tests.xml) |
| Native CLI sample | Created a two-page OFD and read its metadata, page count and Chinese/English text successfully |
| Full public upstream OFD smoke reads | Three fixtures opened; page counts agree with a separate Python ZIP/XML inspection, table below |
| Inventory repeat generation | Repeated deterministic generation matched; 570 main-source hashes, 258 test files, 137 source assets, 15 POMs indexed |
| Copyright/license | Root LICENSE byte-for-byte matches pinned upstream MIT text |

The regression suite covers invariant numbers/geometry, strict namespaces, DTD rejection, XML size bounds, ZIP traversal/duplicates/limits, nonseekable input, lifetime and stream ownership, classic central-directory validation, ambiguous end-record rejection **before** ZIP entry materialization, explicit ZIP64/multidisk failure, selected metadata/page/text/resource parsing, XML escaping and Unicode scalar advances, multi-document locations, page XML snapshots, default boxes and template refusal, deterministic generation, ID/resource-reference integrity, and protected file replacement/temporary-file cleanup.

Generated output is independently inspected with `ZipArchive` and LINQ to XML inside `WriterStructure`; assertions check all generated IDs are positive/unique, `MaxUnitID` matches the maximum, page locations exist, font references resolve to resource descriptions, and the package entry structure is consistent. This complements the .NET reader/writer round trip.

## Upstream fixtures

The committed test fixture consists only of four XML parts extracted from pinned upstream `ofdrw-layout/src/test/resources/helloworld.ofd`. The font binary is not redistributed. The original archive and extracted-part SHA-256 hashes are in [fixture provenance](../tests/Ofdrw.Tests/Fixtures/provenance.json). Tests cover metadata, its historical `Version="1.0"`, page size, resource descriptions and exact literal Chinese text. This XML-only bundle is not a complete rendering fixture.

The following additional smoke reads used the **original complete public archives** from the separate pinned checkout. They were not copied into this Git repository. No font rendering or font rights clearance follows from opening them.

| Upstream path | .NET pages | Independent XML pages | Literal text runs extracted |
| --- | ---: | ---: | ---: |
| `ofdrw-layout/src/test/resources/helloworld.ofd` | 1 | 1 | 1 |
| `ofdrw-layout/src/test/resources/Page5.ofd` | 5 | 5 | 0 |
| `ofdrw-layout/src/test/resources/SplitParagraph.ofd` | 2 | 2 | 38 |

The raw smoke result is [verification/upstream-smoke.json](verification/upstream-smoke.json). Zero text runs in a document is an extraction result; it does not prove visual page emptiness or absence of text in templates/other structures.

## Reproduce

```sh
dotnet build OFDRW.NET.sln --configuration Release --nologo
dotnet run --project tests/Ofdrw.Tests --configuration Release --no-build -- artifacts/test-results.xml
```

Linux/macOS: `./scripts/test.sh` combines those commands. The executable suite returns nonzero on failure. `dotnet test` is not the entry point for this framework-free suite.

The CI definition runs build and tests on Linux and Windows, but no remote CI run is claimed here. An inventory regeneration requires a separate public checkout at the exact baseline; see [UPSTREAM.md](UPSTREAM.md).

## Unverified behavior

No complete schema validator, Java-reader opening of .NET-generated output, external viewer visual comparison, PDF conversion, full upstream test suite, cryptographic interoperability, archive conformance certification or cross-platform execution has been established. Linux is the locally tested platform. The `.NET 10` target supports future cross-platform testing; that is distinct from already proving every platform.

All 14 modules remain incomplete: 3 have foundational partial behavior and 11 remain pending. The per-file inventory has 25 Partial, 545 Pending and zero Complete entries. A passing foundational suite is not a completion percentage for the full library.

## Repository and environment boundary

No applicable `/AGENTS.md`, `/workspace/AGENTS.md`, or files in `/workspace/.agents/skills` were present at setup; no `AGENTS.md` or `.agents/skills` was found in the pinned public source. This repository now contains its own [AGENTS.md](../AGENTS.md) for follow-on work.

Implementation, generated artifacts and Git history are confined to `/workspace/OFDRW.NET`. The public reference checkout is `/workspace/ofdrw-upstream-reference`; the SDK is separate under `/workspace/.toolchains/dotnet`. No unrelated application repository or its data, credentials or database services were read or copied. No NuGet publishing or deployment was performed. Initial work is prepared as a local independent Git repository; GitHub upload requires the parent task's verified exact new private repository address.
