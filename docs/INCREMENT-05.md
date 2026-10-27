# Increment05: searchable vector OFD→PDF

Historical milestone. Actual JPEG decoding, HScale and selected inside page hints were subsequently added in [INCREMENT-06.md](INCREMENT-06.md); structural-only JPEG and missing-feature statements below describe increment05, not the current implementation.

Continues from `e65aeaa2e7ca5ff23c52f7fcf4943afcac29e514` in the same independent project. Upstream remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`; its MIT license/copyright is unchanged. The complete pure .NET goal still covers layout, converters, merge and signatures. Inventory is **68 Partial / 502 Pending / 0 Complete**,5 Partial/9 Pending modules. Counts are scoped mappings, not a completion percentage.

## Actual usable path

```sh
mkdir -p artifacts
dotnet build OFDRW.NET.sln -c Release
dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/test-results.xml

# Export an OFD whose content falls within the supported slice.
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf input.ofd artifacts/output.pdf

# Reproduce the licensed realistic CJK/stroke/arc/clip/image sample.
dotnet run --project samples/Ofdrw.Cli -c Release -- create-pdf-sample \
  tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf artifacts/sample.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/sample.ofd artifacts/sample.pdf
```

`create-pdf-sample` accepts an optional caller-owned baseline/progressive JPEG as its fourth argument. It produces two physical pages, Chinese text, `AV office` with ffi mapping/kerning, full ellipse arcs, stroked/dashed/round-cap paths, opposite-winding clip-Area union then Clip intersection, a Chinese Text clip, RGB PNG and RGBA×object-opacity×clip. The second page has a nonzero physical origin. `convert-pdf` exports all document bodies/pages in order; the library API can explicitly select one document.

The output is a real **PDF1.7 with searchable Type3 vector glyph programs and ToUnicode**, vector paths/strokes, and separate small image objects. It is **not a full-page bitmap**. It does **not embed the original TTF/OTF binary program**; only used outline programs are stored. This first backend does not claim binary-font round trips, PDF/A, PDF/UA, document editability or full OFD fidelity.

| Area | Implemented | Unimplemented / deliberate refusal |
| --- | --- | --- |
| PDF writer | Original BCL object/stream/classic-xref/trailer writer; protected atomic file output; caller stream retained and untouched on semantic failure; metadata escaped as UTF16 hex | No PDF import, incremental update, signing/encryption, compression object streams or archival conformance |
| Text/fonts | Embedded plain glyf/CFF1 outlines, existing Unicode/CGTransform positions, Type3 groups of255 codes, ToUnicode ligatures/supplementary strings, reused CharProcs, current fill color/opacity | Requires permitted outline/subsetting OS/2 flags and caller rights. No system fallback, variable/CFF2/color/SVG/bitmap fonts, many-glyph clusters, stroked/invisible text modes, HScale/vertical/complex text attrs or new shaping |
| Paths | S/M/L/Q/B/C and endpoint elliptical A; quadratic→cubic; arcs in ≤45-degree cubic segments; fill rules, line width, caps/joins, dash phase/pattern, miter ratio, alpha and CTM | Arcs approximate conics; independent normalized radial sample error≈4.2453e-6. No exact conic operator. Invalid/unsupported style values fail |
| Clips | Filled Path/Text Areas, lines/quadratics/cubics/arcs, per-Area/path CTM, TransFlag, Areas union/Clip intersection through vector alpha transparency forms | No stroked, Area-DrawParam, Boundary-bearing or nested clip geometry. Native polygon evaluator remains narrower |
| Images | Selected PNG decoded to RGB+optional grayscale softmask; isolated Form preserves intrinsic alpha × object Alpha × clip. Baseline/progressive8-bit gray/RGB JPEG bytes pass through DCTDecode with validated metadata | PNG interlace/other bit depth/ICC/gamma/animation and JPEG CMYK/ICC/nontrivial Exif orientation/color space unsupported. JPEG marker/DQT/DHT/reference/nonempty-scan validation is **not full entropy/IDCT decoding or sanitization**. TIFF/JP2/JBIG2/general codecs pending |
| Page/package | Ordered templates/layers/resources, physical MediaBox/nonzero origin, selected inherited ApplicationBox display clipping; all document bodies by default | ContentBox/BleedBox print semantics explicitly unsupported. Actions, annotations, signatures, versions/extensions, unknown active object/DrawParam fields refuse export rather than disappear |

Text export consumes the OFD's existing positions/glyph mappings; it does not secretly re-shape or lay out the source. The opt-in Latin/Han liga+kern writer remains the previously stated limited shaper. Missing glyphs/fonts produce Unsupported. Reader compatibility stays explicit: optional exact legacy namespace and default nonpadded dates with strict option, mandatory DTD/depth/path/ZIP bounds. CLI conversion accepts `--legacy-namespace` and `--strict-dates` as well as inspect.

## Acceptance that actually ran

Platform: **Debian13 linux-x64; SDK10.0.403 / .NET10.0.14**. Nine-project Release build: zero warnings/errors. **117/117 regressions passed**. The locally published, framework-dependent apphost ran from a new directory with an empty executable PATH and only the supplied .NET runtime; Java/Python/Poppler are separate test processes, never product runtime dependencies.

| Evidence | Observed result |
| --- | --- |
| [Native suite](verification/increment-05-tests.xml) / [packaged gate](verification/increment-05-acceptance.json) |117 tests;23 packaged steps, including older ZIP/XML/font/date/namespace errors and real new PDF Unsupported behavior |
| [PDF acceptance](verification/increment-05-pdf-acceptance.json) |51 recorded CLI/tool checks; strict pypdf and Poppler parse/search/render real two-page CJK source, including exact text, page sizes, image bytes/colors, font programs and layout |
| Search/text | Both independent parsers return `中文绘制测试`, `AV office`, `你好世界`;260 Unicode mappings cross2 Type3 groups sharing1 vector CharProc without a spurious character. An independent300-code probe also passes |
| Font/layout pixels | PDF vs separate FreeType/Pillow Chinese/Latin mask IoU **.984773/.964947** at unchanged≥.95 gate; zero pixels beyond the one-pixel tolerance; boxes differ≤1px. Colored Text-clip IoU **.966287**; it is geometry, not extra searchable body text |
| Images/clips/strokes | Exact red/green/blue pixels; JPEG decoded colors agree within2 channel levels; opposite winding overlaps union correctly; clip groups intersect; RGBA128×objectAlpha128 produces(255,191,191) over white with excluded halfwhite; round-dash phase and arc circle checked |
| Full/TrueType fonts | Same pinned16MiB Noto CJK original also generates/searches/renders identically to the renamed test subset. Liberation Sans2048-UPM case extracts correctly and renders; source font binaries are not embedded in the PDF |
| Multiple documents/areas | Two document bodies export all4 pages and both text sequences. ApplicationBox clips display while physical dimensions remain; an entirely outside ApplicationBox yields a blank physical page |
| [Historical drawing regression](verification/increment-05-drawing-regression.json) |16 prior real-CJK outline/shaping/native-preview checks passed during this increment; converter-only final guards do not change that native renderer's narrower scope |
| Java reference | Pinned original OFDReader opens the generated2-page OFD, validates literal cluster text/page/font resources and JDKImageIO PNG/JPEG pixels. **No Java PDF/full-page renderer used** |
| Independent sol review | Separate source/asset/evidence review, own published apphost and additional pixel/text/malformed/unsupported probes; [review record](REVIEW.md) |

`pypdf6.10.0` is a test-only BSD-3-Clause parser; [exact notice](verification/increment-05-test-tool-notices/pypdf-LICENSE). The already audited Poppler, Pillow/FreeType/RAQM, FontTools, HarfBuzz and Java artifacts keep prior notices. The product introduces **zero third-party NuGet/native/PDF dependencies**. Format facts come from the primary [Adobe PDF font reference](https://opensource.adobe.com/dc-acrobat-sdk-docs/pdflsdk/apireference/PD_Layer/PDFont.html), [W3C arc geometry](https://www.w3.org/TR/SVG/implnote.html#ArcImplementationNotes) and [OpenType name table](https://learn.microsoft.com/en-us/typography/opentype/spec/name). This is original C# code, not a copy of PDFBox/iText/Apache font-parser source.

Font usage rights were separately checked for the fixed official Noto asset and its renamed OFL test derivative, plus installed Liberation Sans. Source Unicode copyright/license/name notices are retained in PDF custom metadata; for a source declaration of SIL OFL1.1, the bundled full OFL text is included as well. This preserves notices; **name declarations and OS/2 flags do not establish rights clearance** for arbitrary caller fonts. The root MIT code license does not replace font licenses.

## Failures found, corrected and retained

[Resolved findings](verification/increment-05-resolved-findings.json) and individual reports preserve the failures, rather than counting the first compilation as completion:

- Fixed-decimal formatting could silently zero tiny values: lossless lexical formatting and explicit magnitude/page-size limits now apply.
- Repeated Unicode encodings could rebuild the same large CharProc: glyph programs are deduplicated and work charged.
- JPEG missing tables/empty scans were accepted: table structures/references and nonempty scans now validate; the documented entropy-decoder gap remains.
- PNG intrinsic SMask overrode an outer clip SMask: isolated image transparency Forms preserve mask and opacity composition. [Initial failure](verification/increment-05-resolved-mask-failure.json), [passing independent pixels](verification/increment-05-independent-mask-pixels.json).
- Font-group switches introduced an extraction space: keeping BT/cursor across Tf changes fixes both independent parsers. [Initial failure](verification/increment-05-resolved-font-shard-failure.json), [pass](verification/increment-05-independent-font-shards.json).
- The initial cached `d1` glyph mode failed the pixel gate: `d0` vector programs gave the recorded improvement without lowering thresholds. This is an **observed Poppler rendering/cache-mode difference**, not a proven specification/renderer root cause. [Initial gate](verification/increment-05-resolved-glyph-cache-failure.json). Reused glyphs independently retain different colors/opacity.
- One Text-clip oracle incorrectly compared blue output against black reference pixels. The reference now uses matching blue before thresholding; this was a test correction, distinct from product fixes.

No known final supported-gate failure remains. **Windows/macOS, Acrobat/other viewers, full upstream tests/schema/visual conformance, arbitrary-font/codec sanitization and cryptographic/archival interoperability were not accepted.**

## Bounds, next dependencies and recovery

PDF limits:128 OFD documents by default,1000 pages,100k object/glyph instances,32 fonts/64MiB font bytes,4096 outline glyphs/500k cached commands,8192 Unicode encodings/255 codes per Type3 group,256 UTF16 units per Unicode cluster,128MiB charged work/output/object bytes,32MiB per stream/encoded image,16M total image pixels,16MiB page/CharProc content,128 Clip groups/128 Areas. Existing reader scene/ZIP/XML/font budgets also apply. PDF numbers must be finite,≤1e9 in magnitude, and nonzero values≥1e-37; physical page dimensions are0.01..5000mm. Limits may refuse unusually large valid sources.

Input/Unsupported errors exit **1** without a new PDF; usage exits **2**. Existing targets remain protected. Output streams/files are written only after the entire selected export succeeds. No PDF success placeholder or bitmap fallback exists.

Next work remains full font/text/CGTransform and binary SFNT embedding, stroked/general clip/image codecs, ContentBox/BleedBox/print semantics, broader real-OFD compatibility, then other conversion directions, layout, merge and signing. Native `render` still has its older filled-path/text/PNG limits; the new PDF backend handles strokes/arcs. Full pure .NET scope has not been reduced.

Repository `/workspace/OFDRW.NET`; complete-history recovery bundle `artifacts/OFDRW.NET.bundle`. Restore with `git clone artifacts/OFDRW.NET.bundle /tmp/ofdrw-net-restored`. No verified new GitHub remote was supplied: creation/upload remain **pending**, no push was attempted. No NuGet publication/deployment, unrelated repository access, credential access or business-service connection occurred.
