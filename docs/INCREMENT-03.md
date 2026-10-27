# Increment 03: usable font metrics and selected drawing pipeline

Continues from `2e4684bb0f6f4a2368c165d4197459641f6d105b` in the same independent repository. Upstream remains pinned to `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. The full 14-module, pure .NET goal is unchanged. Current inventory: **60 Partial / 510 Pending / 0 Complete**, across **5 Partial / 9 Pending modules**. Counts are scope tracking, not a migration percentage.

## What is usable now

| Capability | Actual behavior and evidence | Limits |
| --- | --- | --- |
| Native SFNT metrics | Owned/bounded table reads; head/hhea/maxp/hmtx; Unicode cmap 4/12; missing glyph 0; signed bearings, trailing shared widths and scalar-based measurement | No shaping, kerning, outline validation/decoding, TTC/WOFF/Type1, general cmap/variation selector or variable-font instance support |
| Measured embedded font output | `AddEmbeddedFont` preserves bytes; applicable OS/2 flag checks; generated DeltaX follows hmtx instead of uniform spacing | Flags are not redistribution permission or a font sanitizer. Caller must hold rights. Name-only fonts still use explicit uniform spacing |
| Font/resource reader | Scoped font binary loading and immutable parsed-font cache; document/page overrides stay scoped | Raw unsupported font formats fail rather than synthesize metrics |
| Colors/styles | Gray/RGB channels, hex/decimal values, palettes, document DefaultCS, alpha and selected local→object Relative→layer Relative→default style cascade | ICC/patterns/gradients explicitly unsupported for conversion. Device CMYK needs explicit approximation; not print-accurate color management |
| Clips | Raw grouping/metadata preserved; Areas union within a Clip, Clips intersect; filled straight polygon coverage with Area/external transform policy | Text/stroked/curved/nested/DrawParam/Boundary-bearing clip evaluation explicitly unsupported; raw snapshots retained |
| Native preview | `PolygonRasterizer` and CLI produce a real RGB PNG for supported filled S/M/L/C polygon pages, including alpha, palette, Boundary and polygon clip effects | No text/image/stroke/curve/general OFD renderer, antialiasing, ICC or full Java Graphics2D adapter. Pixel/work/coordinate and XML nesting limits apply |
| Compatibility | Explicit non-zero-padded date parsing with strict option; exact legacy namespace opt-in; DTD prohibition unchanged | No arbitrary local-name/prefix fallback or culture-dependent date parsing; ISO date-times/PDF date strings still unsupported |

The font parser is an original managed implementation based on Microsoft's primary [SFNT](https://learn.microsoft.com/en-us/typography/opentype/spec/otff), [cmap](https://learn.microsoft.com/en-us/typography/opentype/spec/cmap) and [hmtx](https://learn.microsoft.com/en-us/typography/opentype/spec/hmtx) specifications, not a copy of the upstream Apache/iText font parser. Full source-specific notice obligations remain relevant to future adaptations.

TrueType cmap4 behavior was tested with the installed **unmodified Liberation Sans Regular**, whose SIL-OFL-1.1 notice was read and retained. Its embedded bytes and all Latin advances agree with independent FontTools. CJK/supplementary cmap12 coverage uses an original synthetic font with five rectangle glyphs and deterministic metrics. This proves mapping/spacing behavior, not realistic CJK glyph appearance. Real CJK fonts, real OTF/CFF output, shaping and glyph outlines remain unverified. No font binary is committed.

## Commands and supported failure behavior

```sh
# Font must be licensed for the intended use; input is bounded before allocation.
dotnet run --project samples/Ofdrw.Cli -- create-measured /path/to/licensed.ttf output.ofd "Hello OFDRW.NET"
dotnet run --project samples/Ofdrw.Cli -- inspect output.ofd

# Select only a page within the documented filled-polygon subset.
dotnet run --project samples/Ofdrw.Cli -- render-polygons polygons.ofd 1 256 256 preview.png

dotnet run --project samples/Ofdrw.Cli -- inspect legacy.ofd --legacy-namespace
dotnet run --project samples/Ofdrw.Cli -- inspect canonical.ofd --strict-dates
```

New files are protected from overwrite. Input errors, unsupported preview content, missing resources, oversized fonts and numeric overflow produce concise diagnostics and exit **1**. Usage errors exit **2**. `convert-pdf` exits **3** with an explicit Unsupported diagnostic and creates no PDF. Supported preview output is computed before opening its output file; unsupported content leaves no purported successful output.

The first clean-directory acceptance caught a real defect: malformed ZIP input aborted the CLI because `InvalidDataException` was not in its error filter. This was fixed and rechecked, along with overflow and missing-resource errors. The initial failure is preserved separately from the final pass in [resolved failure evidence](verification/increment-03-resolved-cli-failure.json). Passing compilation alone would not have caught that behavior.

## Actual acceptance, not just a round trip

| Gate | Observed result |
| --- | --- |
| Release solution build | Eight projects, 0 warnings/errors |
| .NET regression suite | **81/81 passed**, including previous ZIP/XML protections and new font/color/style/clip boundaries |
| Clean packaged CLI | **23 recorded steps passed**; local publish output ran from a fresh working directory with empty executable PATH, supplied only installed .NET runtime; no source/JVM on that PATH |
| Independent review | Separate `gpt-6.1-sol`: 81/81 tests, clean build, plus **11 independent apphost commands** covering success/Unsupported/error cases and exact pixels |
| Original Java reader | Exact pinned sources: 267 files from five modules compiled in `/tmp`; four generated OFDs opened; page counts, direct text, font descriptors and embedded red/green PNG pixels checked |
| FontTools/Pillow | cmap/metrics and identical embedding independently checked; PNG CRC, zlib scanlines, dimensions and exact decoded pixels checked |
| Licensed real font | Liberation Sans: actual CLI import/embedding succeeded and horizontal advances match FontTools |
| PDF baseline | Original two-page PDF fixture independently parsed/extracted/rendered by Poppler with controlled licensed font substitution; **reference input only**, not .NET PDF conversion |

Evidence: [native acceptance](verification/increment-03-acceptance.json), [.NET tests](verification/increment-03-tests.xml), [independent tests](verification/increment-03-independent-tests.xml), [independent CLI](verification/increment-03-independent-cli.json), [Java](verification/increment-03-java-reference.json), [licensed font](verification/increment-03-licensed-font.json), [PDF baseline](verification/increment-03-pdf-reference.json).

Runtime/platform: **Debian 13 linux-x64, SDK 10.0.403, .NET runtime 10.0.14**. The publish is framework-dependent. It needs a supported .NET 10 runtime; it is not a self-contained deployment. **Windows acceptance was not run**. The clean native app does not call Java; Java/FontTools/Pillow/Poppler are independent test tools only. The Java reference build had seven source-8/compiler warnings and a harmless missing SLF4J binding diagnostic; no complete upstream test-suite success is claimed.

The synthetic and simple/mixed/polygon OFDs are authored by this project. The generated PDF uses authored vector/image data and standard Helvetica references; controlled Poppler substitution selected licensed Liberation Sans. FontTools 4.61.1 (MIT plus retained external notices), Pillow 12.3.0 (MIT-CMU), public Java dependencies and Poppler/Liberation license evidence are retained under [test-tool notices](verification/increment-03-test-tool-notices/). No test tool, JAR or font binary becomes a product dependency. The prior upstream font/embedded-asset rights findings remain unresolved; those assets were not copied into the product or used as a font-rendering acceptance set.

## Two previously rejected upstream fixtures

| Fixture | Observed source/Java behavior | Current .NET policy |
| --- | --- | --- |
| `testImageOverridePage.ofd` | Root namespace is exactly `http://www.ofdspec.org`; referenced parts use canonical URI. Java's broad matching admits it | Default rejects; `--legacy-namespace` reads its one-page metadata/text. Exact allowlist rejects `.evil`, arbitrary and empty namespaces, and ambiguous mixed canonical/legacy elements within one part |
| `testPathFillOpacity.ofd` | CreationDate is `2023-7-12`. Java reader can avoid optional-date getter; calling pinned `CT_DocInfo.getCreationDate()` actually throws `DateTimeParseException` | Default explicitly accepts nonpadded calendar dates, retains original lexical form and emits canonical date; `--strict-dates` rejects. This is a documented compatibility improvement, not a claim of identical Java date parsing |

[Actual fixture runs](verification/increment-03-upstream-compatibility.json) and [isolated Java date getter result](verification/increment-03-java-date.txt) record both success and deliberate rejection. Investigation reads metadata/text only; it does not clear embedded third-party assets or establish visual rendering. DTD/external entities and package root escape protections remain mandatory in every mode.

The style cascade deliberately keeps absent properties until inheritance resolves. The pinned Java converters sometimes materialize defaults early and override layer properties. Missing BPC is deliberately 8 to match its documented default, rather than copying the Java implementation's accidental 1. Invalid channels/indexes are errors; they are not silently painted as a guessed color. These are selected corrected semantics, not bug-for-bug parity.

## Remaining gaps and recovery

Full OFD visual rendering, glyph outlines/shaping/kerning, real CJK/OTF/CFF coverage, image/stroke/curve drawing, complex clipping, ICC/gradients, general PDF/image/HTML/SVG conversion, layout, merge/rebasing, signatures/GM/encryption and archival work remain. PDF conversion has not run because it does not exist yet. No full schema/certification/cryptographic or Windows claim follows from this milestone.

Resume in `/workspace/OFDRW.NET` at the latest `git log -1`, check `git status`, then run `./scripts/test.sh`. For usability acceptance run `python3 scripts/acceptance.py --work-dir /tmp/new-directory` with the audited test-tool versions; see [reference tooling](../scripts/reference/README.md) for independent Java/PDF reconstruction. SDK setup remains in [DOTNET.md](DOTNET.md). The ignored `artifacts/OFDRW.NET.bundle` is refreshed after the local commit and preserves the entire independent history.

Next dependency is a bounded, licensed glyph-outline/shaping backend and complete style/clip drawing semantics, then general rendering/conversion and measured layout. Keep enlarging the owned/licensed fixture set and independent output checks as each feature becomes usable. GitHub upload remains pending an exact verified new private remote; none is configured. No existing business repository, credentials, database, NuGet publication or deployment is involved.
