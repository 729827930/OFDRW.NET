# Increment06: actual JPEG decoding, page areas and horizontal font scaling

Historical milestone. [INCREMENT-07.md](INCREMENT-07.md) adds actual append merge, selected JPEG RGB ICC and stroked Path/Text clip handling; older unsupported statements below describe increment06.

Continues from `e337b7583b005ec65700bab315f9541f73eaab57`. The immutable OFDRW source remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` (Maven2.5.0). Ten C# projects target supported .NET10 and have no third-party NuGet/runtime codec/PDF dependency. Root MIT copyright/license is unchanged; fonts retain separate OFL notices.

This is a usable extension of the supported OFD→PDF path. It is not a full port, universal JPEG validator, complete printing implementation, binary font embedding, or full font/shaping compatibility. Inventory remains **68 Partial / 502 Pending / 0 Complete**, **5 Partial / 9 Pending modules**.

## Implemented behavior and upstream comparison

| Area | Actual implementation | Remaining boundary |
| --- | --- | --- |
| ImageIO dependency adaptation | Original `Ofdrw.Imaging` managed8-bit Huffman sequential/progressive decoder: DC/AC first/refinement, EOB runs, restart sequence, quantization, inverse DCT, gray/RGB/YCbCr and selected chroma reconstruction. PDF export actually decodes before retaining original DCT bytes; native preview uses decoded pixels. `decode-jpeg` emits a real PNG. | Arithmetic/lossless/hierarchical, CMYK/YCCK, ICC, orientation other than1,16-bit quantization and partial progressive spectral coverage explicitly reject. Not every bit corruption can be distinguished from another valid image. `JpegImageInfo.Read` remains an explicitly structural metadata API. |
| Text `HScale` | Pinned `ofdrw-core/.../text/text/CT_Text.java` documents width ratio, default1. `OfdPage`, fixed writer, native drawing, PDF text and text clips preserve the selected semantics. Glyph X coordinates scale; explicit physical TextCode origins/Delta do not scale twice. Writer measured/shaped default advances and offsets scale. PDF `Tz` and `TJ` cursor corrections preserve Unicode search. | Rendering/writer scale range1e-6..100. General font fallback, complex scripts/attributes and full layout remain pending. Type3 vector programs plus ToUnicode are used; original TTF/OTF binaries are not embedded in PDF. |
| Page areas | Pinned `CT_PageArea` retains Physical/Application/Content/Bleed boxes and physical fallback semantics. Writer `SetArea` emits all selected boxes. Native preview now clips against ApplicationBox. PDF preserves physical dimensions, maps inside ContentBox→ArtBox and BleedBox→BleedBox with Y-axis conversion/nonzero physical origins, and retains selected source values as `/OfdPageArea` metadata. | Extended print areas outside PhysicalBox are explicit Unsupported. Only tiny rounding overshoot is clamped; empty representable intersections reject. This selected mapping is not proof of full upstream print/PDF semantics or printing certification. |

No upstream codec source or third-party decoder code was copied. Format facts were checked against [ITU-T81](https://www.w3.org/Graphics/JPEG/itu-t81.pdf) and [JFIF1.02](https://www.w3.org/Graphics/JPEG/jfif3.pdf). Original C# implements those selected algorithms. No Java/native decoder is invoked by product binaries. The Java OFDReader remains an isolated metadata/text/ImageIO test reference, never a product dependency or claimed Java PDF-rendering oracle.

## Resource and failure behavior

JPEG defaults bound input32MiB, output16M pixels, coefficient arrays96MiB,256 scans, coefficient magnitude and128M work units. Byte-copy, headers, entropy bits, MCU traversal, coefficient storage, inverse DCT and output reconstruction are charged/pre-reserved. Native preview additionally uses its4M decoded-pixel and64M work budget; PDF charges decoder work to its existing shared128M conversion budget. Limits are conservative operation policies, not an exact process-memory or wall-time guarantee; a nominally valid larger/expensive image can exceed them.

Markers/tables alone cannot prove compressed content is decodable. Known bad Huffman data, padding, restart order, missing DC, excess/truncated entropy and selected unsupported profiles fail without producing PDF/PNG. Protected outputs retain original bytes. Partial progressive DC-only previews are explicit Unsupported rather than incorrectly labeled universally invalid. Unsupported content is rejected before semantic output success; no image/text is silently dropped.

The fixed writer's `AddEncodedImage` remains a bounded header/opaque-byte packaging API, not an image validator. `create-image-sample` can package those bytes; actual `decode-jpeg`, `render` and `convert-pdf` must decode and reject corrupt content. Tests deliberately use that distinction to exercise bad resources through real OFD pipelines.

## Actual validation

Actual platform: **Debian13 linux-x64**, SDK10.0.403 / runtime10.0.14, framework-dependent published apphost. Fresh CWD with empty executable PATH exercises the published application; only `DOTNET_ROOT` supplies .NET. There are no source/JVM/native-tool runtime requirements.

| Gate | Result and evidence |
| --- | --- |
| Release build and standalone regressions | **129/129**, zero build warnings/errors; [JUnit](verification/increment-06-tests.xml) |
| Clean published output | **23/23 steps**, [report](verification/increment-06-acceptance.json) |
| New independent image/area/font acceptance | **98 CLI/tool checks**, [report](verification/increment-06-images-acceptance.json):72 authored JPEG variants, two pages, two documents/four pages, CJK/Latin search, nonzero origins/hints, image clipping/alpha, malformed entropy and protected targets |
| Existing real PDF regressions | **51 checks**, [report](verification/increment-06-pdf-regression.json): full original licensed CJK and renamed derivative, TrueType, vector curves/strokes/arcs, compound clips, PNG/JPEG, Unicode/font groups, notices and failure policies |
| Existing drawing regressions | **16 checks**, [report](verification/increment-06-drawing-regression.json): FontTools/HarfBuzz/FreeType, full CJK outlines/metrics, malformed input and Java reader reference |

Pillow independently decodes72 owned JPEGs across1×1 through47×35, grayscale/RGB-direct/YCbCr4:4:4/4:2:2/4:2:0, progressive and restart variants. Maximum channel difference **3/255**, worst mean **0.390625/255**, below unchanged gates4 and0.6. Baseline/progressive/restart variants reconstruct identically when encoding the same quantized data. This corpus is meaningful coverage, not exhaustive JPEG conformance.

pypdf(strict) and Poppler independently recover exact Chinese/Latin strings and all ordered pages. PDF image objects remain actual small JPEG/PNG objects, not full-page rasterization. At960×640, independently scaled FreeType/Pillow Chinese/Latin mask IoUs are **0.982780/0.976947**, exact recorded bounds and no ink beyond1px; native/PDF IoUs **0.961112/0.984345**, bounds within1px. Gates remain≥0.95, outside1px fraction<0.005. App clipping, local clip×image alpha, ArtBox/BleedBox and physical dimensions have independent assertions.

[Resolved findings](verification/increment-06-resolved-findings.json) and the [original narrow-chroma failure](verification/increment-06-resolved-narrow-chroma-failure.json) preserve failed evidence. The decoder changed to match the observed narrow chroma policy; the pixel threshold was not relaxed. Separate same-model review and its final evidence are recorded in [REVIEW.md](REVIEW.md).

Windows/macOS, other PDF viewers, broad real-world/hostile image corpora, full schema/visual/print compliance, all upstream Java tests, complex shaping, PDF/A/UA, signing/verification and cryptographic/archive interoperability **have not been accepted**. No known unresolved failure remains in the supported final gates.

## Reproduce and obtain the samples

```sh
python3 scripts/acceptance.py --dotnet /path/to/dotnet --work-dir /tmp/ofdrw-base-new
python3 scripts/acceptance_images.py --published /tmp/ofdrw-base-new/published \
  --dotnet-root /path/to/dotnet-root --test-assets /tmp/ofdrw-base-new/assets \
  --work-dir /tmp/ofdrw-images-new
python3 scripts/acceptance_pdf.py --published /tmp/ofdrw-base-new/published \
  --dotnet-root /path/to/dotnet-root --test-assets /tmp/ofdrw-base-new/assets \
  --work-dir /tmp/ofdrw-pdf-new
python3 scripts/preserve_samples.py --pdf-work /tmp/ofdrw-pdf-new --images-work /tmp/ofdrw-images-new
```

Audited installed test tools are required, with their recorded exact versions/licenses; these scripts install nothing. Optional full-CJK/TrueType/Java flags used for this run appear in the recorded evidence and fifth/fourth increment reproduction.

The preserved local samples are in `artifacts/samples/increment-06/`: `image-sample.ofd`, `image-sample.pdf`, `image-sample-1.png`, `image-sample-2.png`, native previews, FreeType reference, `multi.ofd/pdf`, and the prior scenario/drawing PDFs/PNGs. Prior increment05 samples are preserved in `artifacts/samples/increment-05/`. These are this project's generated content with licensed font assets; no business/user-private input was copied. SHA256 manifests, code MIT and font copyright/OFL/provenance accompany them. `artifacts/OFDRW.NET.samples.zip` is the portable sample archive. The artifacts directory is intentionally Git-ignored: **the Git bundle alone does not contain sample binaries**.

Full local history is preserved as `artifacts/OFDRW.NET.bundle`. Recovery: `git clone /path/OFDRW.NET.bundle OFDRW.NET-restored`; unpack the separate sample ZIP under restored `artifacts/samples`. The combined `artifacts/OFDRW.NET.recovery.tar.gz` carries the bundle and sample ZIP. Verification/hashes are recorded in local `artifacts/recovery-manifest.json` after commit. No GitHub remote has been verified; no push, NuGet publication or deployment occurred.

Next dependencies: extend the managed image/ICC and PDF font/complex-text capability table with real-world licensed fixtures; add full path/text/transform clipping and native strokes/arcs; then actual pagination/tables and safe merge/rebase. Signing requires its separate ASN.1/SES/GM/provider and tamper/interoperability gates. None is represented by a placeholder success.
