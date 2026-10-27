# Increment 04: real CJK outlines, selected shaping and native drawing

Continues from `0f134a2cd301f8153a1dbdea9ce4630455c6b1ce` in the same independent repository. Upstream stays pinned to `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, with its MIT copyright/license unchanged. The full pure .NET, 14-module goal remains. Inventory is **65 Partial / 505 Pending / 0 Complete**, across **5 Partial / 9 Pending modules**. These are scoped mappings, not a completion percentage.

## Usable slice

| Capability | Implemented behavior | Explicit limits |
| --- | --- | --- |
| TrueType outlines | Simple on/off-curve points and implied midpoints; composite affine transforms, XY or point attachment, recursion/expansion limits; empty glyphs and top-level hmtx LSB−xMin origin correction | Unhinted design units. hmtx controls advances; composite USE_MY_METRICS does not override hmtx. No variation instance, TTC/WOFF/Type1 or hint interpreter |
| CFF1 outlines | On-demand Type2 charstrings, line/cubic/flex operators, hint-mask skipping, local/global biased subroutines and CID FDSelect 0/3 with per-FD Private/Subrs | No CFF2/variations, seac, nonstandard/per-FD FontMatrix, random/transient-array and remaining escaped operators. Unknown operations throw |
| Simple horizontal shaping | Opt-in `ShapeSimpleHorizontal`/`AddShapedText`: Latin/Han cmap, selected default-LangSys GSUB `liga` single/ligature substitutions and GPOS `kern` pair formats 1/2, including extensions; glyph positions and original clusters retained | **Only liga+kern**, no normalization, ccmp/locl, combining marks, BiDi, script itemization, contextual/complex shaping or fallback. Unsupported input/active lookup flags/types throw. Han regional appearance comes from the caller's selected SC font, not a complete CJK language engine |
| OFD cluster output | Original text split into explicit-origin TextCodes; sibling CGTransforms map clusters to one actual glyph. Positions/counts use zero-based **UTF-16 code units**, including supplementary text before a later cluster | Renderer refuses mappings that split scalars, overlap, reference missing positions or request multiple glyphs per cluster. General many-to-many mapping remains pending |
| Managed page drawing | CLI `render` / `PageRasterizer`: ordered templates/layers, filled S/M/L/Q/B/C paths, embedded glyf/CFF text, selected PNG images, CTM then Boundary translation, colors/alpha and existing polygon clips. 4× supersampling | Strokes, arcs, JPEG/TIFF/JBIG2, complex clips, gradients/patterns/ICC, unsupported graphic/page properties and system-font fallback fail explicitly. RGB preview, not print color management or exact Java raster parity |
| PNG decoding | CRC/extent checks; filters 0–4; noninterlaced 8-bit RGB/RGBA/gray/gray-alpha/indexed, palette/tRNS; exact decompressed byte cap | Animated/color-managed/interlaced/other-bit-depth PNGs unsupported; nearest-neighbor image sampling |

`AddText` remains the measured fixed-coordinate API. Shaping is explicit opt-in so existing caller-supplied spacing is retained. Literal text extraction still returns original TextCodes, not geometric reading order or a reconstruction from glyph IDs. Default nonpadded-date compatibility, strict date option, exact opt-in legacy namespace and DTD/path/ZIP protections remain covered by the regression suite.

The outline and shaping parsers are original C# implementations from primary [glyf](https://learn.microsoft.com/en-us/typography/opentype/spec/glyf), [hmtx](https://learn.microsoft.com/en-us/typography/opentype/spec/hmtx), [GSUB](https://learn.microsoft.com/en-us/typography/opentype/spec/gsub), [GPOS](https://learn.microsoft.com/en-us/typography/opentype/spec/gpos), [CFF](https://learn.microsoft.com/en-us/typography/opentype/spec/cff) and [Adobe Type2](https://adobe-type-tools.github.io/font-tech-notes/pdfs/5177.Type2.pdf) format specifications. No third-party runtime/NuGet/native dependency was introduced. Java and native rendering libraries are test references only.

## Licensed realistic assets

The official **Noto Sans CJK SC Regular** asset is fixed to noto-cjk commit `f8d157532fbfaeda587e826d4cd5b21a49186f7c`: 16,437,364 bytes, 65,535 glyphs, SHA-256 `2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b`. Its Adobe copyright, name-table SIL OFL declaration, fsType=0 and exact `Sans/LICENSE` were checked. fsType alone is not permission.

A **64,216-byte / 492-glyph** test derivative is included under [Fixtures/LicensedFonts](../tests/Ofdrw.Tests/Fixtures/LicensedFonts/), separately licensed SIL OFL 1.1. It is renamed **Ofdrw Test CJK**, including name table/CFF/FD names, retains Adobe copyright and complete OFL, and includes selected Chinese, ASCII and é plus retained layout closure. [Provenance](../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json) records exact source/derivative/license hashes and the reproducible FontTools 4.61.1 command. Regeneration in a separate directory reproduced the identical derivative hash. This is actual Chinese CFF geometry, not synthetic rectangles. The **full original font** was also imported, embedded unchanged and rendered; its native preview exactly matched the subset preview for the sample.

Unmodified installed Liberation Sans remains an independent SIL-OFL TrueType test asset. The project's synthetic font is still useful for malformed-data/metrics regression, but is not evidence of Chinese visual usability. Upstream OFD/PDF embedded fonts whose rights remain unknown were not adopted.

## Run it

```sh
dotnet build OFDRW.NET.sln -c Release
dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/test-results.xml

dotnet run --project samples/Ofdrw.Cli -- create-drawing \
  tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf artifacts/drawing.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect artifacts/drawing.ofd
dotnet run --project samples/Ofdrw.Cli -- render artifacts/drawing.ofd 1 960 640 artifacts/drawing.png
```

Create `artifacts` first and use fresh output names. The example draws `中文绘制测试`, `AV office` with actual ffi ligature/kerning, a cubic/quadratic blue fill and red/green PNG. `font-probe <font> <text> [--shape]` exposes selected glyph outlines/metrics for diagnostics and independent tests. All commands require the installed .NET 10 runtime only when run from a local framework-dependent publish directory.

Input/Unsupported errors exit **1** with a concise diagnostic; usage exits **2**; unimplemented PDF conversion exits **3** with Unsupported and no PDF. Supported render output is computed before creating the target; existing files are protected. No Java/native tool is needed by the product.

## Actual acceptance and limitations

The final evidence is recorded in [VALIDATION.md](VALIDATION.md), [.NET JUnit](verification/increment-04-tests.xml), [clean publish acceptance](verification/increment-04-acceptance.json), [drawing acceptance](verification/increment-04-drawing-acceptance.json) and [independent review](REVIEW.md).

- **99/99 .NET tests passed**; eight-project Release build had zero warnings/errors. Regression includes previous strict-date/legacy-namespace boundaries, malformed glyf/CFF/PNG/mappings/deltas, integer overflow, pair-position advancement and hostile layout-array work limits.
- **23 existing packaged steps + 16 new drawing commands passed** from clean directories using published apphost files with an empty executable PATH and only a supplied .NET runtime. Java reference is a separate test process.
- FontTools independently matched all CFF command operators and coordinates for **26 fixture glyph occurrences and 330 full-font glyph occurrences**. Real TrueType bounds matched for **13 occurrences**. This is sampling, not a scan of all 65,535 outlines.
- HarfBuzz independently matched selected `liga`/`kern` glyph IDs, clusters, advances and offsets, including both PairPos formats with a nonempty second ValueRecord. It forces `latn` and disables other default features; it does not validate a complete Han-language shaper.
- FreeType via Pillow/RAQM rendered the text separately. Chinese/Latin threshold-mask IoU was **0.97054 / 0.97886** (gate ≥0.95), no thresholded pixel fell outside the other mask's one-pixel expansion; text bounding boxes differed by at most one pixel. These are preview tolerances, not exact pixel identity. Curve/image colors, page size, original text, object boundaries and unchanged embedded bytes were checked independently.
- The pinned Java OFDReader opened the generated real-CJK OFD and confirmed text, one page, font descriptors and red/green PNG ImageIO pixels. **Java full-page visual rendering was not run.**

The first 2× raster run failed the predeclared pixel threshold (IoU 0.92999). The renderer was improved to 4×; the threshold was unchanged. [Resolved gate failure](verification/increment-04-resolved-aa-failure.json) and [fix evidence](verification/increment-04-resolved-findings.json) are preserved. A malformed-font test generator initially recursed while FontTools recalculated deliberately recursive glyph bounds; it now builds that negative test without evaluating it. The native CLI rejects that CFF cycle cleanly. No known final supported-gate failure remains.

Local platform: **Debian 13 linux-x64, SDK 10.0.403, .NET 10.0.14**. Windows/macOS, full upstream tests, full OFD schema/visual fidelity, arbitrary fonts/complex shaping, general image codecs, PDF conversion, signatures/encryption/archival interoperability remain unrun or unsupported. The earlier authored Poppler PDF baseline remains reference input only; there is no native PDF output yet.

## Bounded work and next dependencies

Limits include 32 MiB/font, 262,144 cumulatively materialized CFF INDEX entries with canonical-index caching, one-million CFF DICT bytes and shaping work units, 250,000 Type2 instructions/glyph, depth32/components256/points65,536 and 65,536 outline commands. Page drawing uses 1M output pixels at 4× sampling, 64M charged work units including outline decoding and PNG CRC work, 2M scan intersections, 200k flattened/cached commands, 4,096 objects/layers/unique glyphs, preflighted expanded reader scenes capped at4,096 sources/layers and100k objects before array materialization, 64 MiB font bytes and 8M cached image pixels. These limits can reject unusually complex valid inputs. Unsupported or over-budget data does not produce a success artifact.

Next dependencies remain full shaping/CGTransform, strokes/arcs/general clips/codecs and fonts, then a reviewed pure .NET PDF backend with embedded-font/ToUnicode and independent Poppler text/layout/render checks. Layout, conversion, merge, signing and verification remain in the full target. No PDF package was selected or installed; future runtime/transitive/platform/license decisions must be recorded before adoption. No NuGet publication or deployment occurred.

The independent repository is `/workspace/OFDRW.NET`. The verified recovery bundle is `artifacts/OFDRW.NET.bundle`; `git clone artifacts/OFDRW.NET.bundle /tmp/ofdrw-net-restored` restores committed history. No verified new GitHub remote was supplied, so GitHub creation/upload is **pending**, no remote push was attempted, and unrelated repositories/services/credentials were untouched.
