<div align="center">

# OFDRW.NET

**A Pure Managed .NET SDK for China's National Fixed-Layout Document Standard OFD (GB/T 33190-2016) & Medical Record Standard OFD-H (GB/T 48666—2026)**

Zero Runtime Dependencies · Cross-Platform · Multi-TFM · GM Crypto & Signing · Ready to Use

[![CI](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml/badge.svg)](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet&logoColor=white)
![Dependencies](https://img.shields.io/badge/Dependencies-Zero-2EA44F)
![Standard](https://img.shields.io/badge/Standard-GB%2FT%2033190%20%7C%2048666-0969DA)
![License](https://img.shields.io/badge/License-MIT-blue)
![Upstream](https://img.shields.io/badge/Based%20on-ofdrw%2Fofdrw-orange)

[简体中文](README.md) | **English**

[Origin & Tribute](#origin--tribute-to-upstream) · [Highlights](#highlights) · [Feature Parity](#feature-parity-vs-java-ofdrw) · [Quick Start](#30-second-quick-start) · [Usage Guide (ZH)](docs/USAGE.md) · [Architecture](#module-architecture) · [Roadmap](#roadmap) · [Contributing](CONTRIBUTING.md) · [License](#license--acknowledgments)

</div>

---

## Origin & Tribute to Upstream

In the Java ecosystem, [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) is a widely acclaimed, pioneering open-source reference implementation for reading, writing, converting, and electronically signing **OFD (GB/T 33190-2016)** documents. In the .NET ecosystem, however, developers have long lacked a pure managed OFD solution free of JVM bridges or heavy native/third-party dependencies.

**OFDRW.NET** is built with the deepest respect for and gratitude to the authors and contributors of [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw). Starting from the pinned upstream baseline [`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`](https://github.com/ofdrw/ofdrw/tree/cfff87a210109080fbdf2bdf4025da5c3a70d3a3) (root Maven version `2.5.0`), we independently rewrote and incrementally ported its core document model, format converters, font/outline engine, layout pipeline, Chinese cryptographic primitives (GM), electronic signatures, and OFD-A archive diagnostics into pure C# / .NET — and added a cohesive, .NET-idiomatic umbrella facade **`Ofdrw.Net` (`OfdToolkit`)**.

> **Open-Source Provenance**: This project faithfully preserves the upstream **MIT License** (`Copyright (c) 2020 Quan guanyu`) and retains separate file-level notices (such as the Apache-2.0 header and FontBox provenance for the `TrueTypeCollection` adapter) as well as test font asset attributions. See [LICENSE](LICENSE), [NOTICE](NOTICE), and [docs/DEPENDENCIES.md](docs/DEPENDENCIES.md).

---

## Highlights

| Feature | Details |
| --- | --- |
| **Zero Runtime Dependencies** | 100% pure .NET Base Class Library (BCL). No Java/JVM, AWT, PDFBox, SkiaSharp, ImageSharp, or BouncyCastle required — ideal for slim containers and offline deployments |
| **Modern Multi-TFM Support** | All 16 library projects target `net8.0;net10.0`, seamlessly supporting **.NET 8 / 9 / 10 / 11** across Windows, Linux, and macOS |
| **One-Stop Facade SDK** | `Ofdrw.Net` (`OfdToolkit`) exposes clean static methods for reading, searching, exporting, importing, merging, watermarking, SM2/SES signing, GM/T 0099 encryption, and OFD-A repair |
| **PDF → OFD Font & Weight Fidelity** | Pure managed PDF engine supporting embedded `/FontFile2` extraction, GBK font name decoding, opt-in bitmap-table stripping (`EBDT`/`EBLC`/`EBSC`) for Windows SimSun (`simsun.ttc`), `PdfFontResolver` multi-font matching, standard `Weight`/`Italic` preservation, and **cross-page SHA-256 image deduplication** |
| **OFD-H Medical Records (GB/T 48666—2026)** | Dedicated `Ofdrw.Medical` module covering 3-tier resource normalization (`PublicRes`/`DocumentRes`/`PageRes`), double-layer scanned OCR, UTF-8 XML/JSON machine-readable payloads, ZIP linearization, SM2/SES signing + trusted timestamps (default 14-digit `yyyyMMddHHmmss` `SignatureDateTime` for WPS/Suwell/Foxit compatibility), post-sign annotations/search/`ContinueSign`, patient-level combine & de-identification, `Versions`/`DocInfo_N`/`OFDEntries.xml`, and a 20-clause compliance validator |
| **Hardened Crypto & Resource Budgets** | Constant-time SM2 Montgomery ladder scalar multiplication, constant-time SM4 PKCS#7 and C3/digest checks, `ZeroMemory` key clearing, and strict ZIP/XML/image/font work budgets — failing loudly instead of silently dropping content |

---

## Feature Parity vs. Java `ofdrw`

We maintain this project with transparency and verifiable honesty. The table below compares our implementation against upstream Java `ofdrw`, clearly separating implemented capabilities from known boundaries:

> Legend: `✅ Implemented` production-ready core · `🟡 Bounded` covers mainstream subsets; unsupported edge cases explicitly refuse · `⬜ Not yet`

| Domain | Upstream Module | Status | Implemented Capabilities | Differences / Known Boundaries |
| --- | --- | :---: | --- | --- |
| **Core Models & XML** | `ofdrw-core` | ✅ | Document/Page/Res/Layer/`PageBlock`/`Composite`/Path/Text/Image/DrawParam/ColorSpace, bookmarks/outlines/internal links (`Fit`/`XYZ`/`FitH`/`FitV`/`FitR`/object links), permissions, view preferences, metadata, annotations, attachments, `TextObject` `Weight`/`Italic`, Gouraud extended models | Uses **immutable snapshots + builders** rather than Java `dom4j` mutable DOM APIs; external executable actions/JS/complex forms refuse |
| **Container Packaging (ZIP)** | `ofdrw-pkg` | 🟡 | Deterministic ZIP read/write, path-traversal guards, case-sensitive lookup, legacy GBK ZIP entry names, live XML cache, `OfdDir`/`DocDir`/`PageDir`/`SignsDir` facade | Bounded in-memory package model; multi-GB streaming disk ZIP / ZIP64 virtual containers are not yet implemented |
| **Font & Outline Engine** | `ofdrw-font` | 🟡 | SFNT/TTF/OTF metrics & unhinted `glyf`/`CFF1` outlines, TTC/OTC extraction, **opt-in `EBDT`/`EBLC`/`EBSC` stripping for `simsun.ttc`**, WOFF 1.0 decoding, TTF/CFF subsetting & auto-subset embedding, `cmap` 4/6/12/13/14, simple `ccmp`/`liga`/`kern`/GSUB2 shaping | No variable fonts (`fvar`), CFF2, SVG/color bitmap glyphs (`CBDT`/`CBLC`/`sbix`/`COLR` rendering), complex scripts (Arabic/Indic), or full HarfBuzz shaping |
| **Image Codecs** | `ofdrw-imaging` | 🟡 | Pure managed PNG (1/2/4/8-bit, gray/indexed/RGBA/Adam7/ICC), JPEG, BMP (1/4/8 indexed, 24/32, RLE4/RLE8, Bitfields), single-frame GIF87a/89a, TIFF (raw/PackBits/LZW/Deflate/Gray16/GrayAlpha8/planar/Orientation 1..8) | No animated GIF, WebP, JPEG2000, 16-bit PNG/APNG, or CMYK/complex multipage TIFF |
| **Vector Graphics & Rasterizer** | `ofdrw-graphics` | ✅ | `S`/`M`/`L`/`Q`/`B`/`A`/`C` paths, caps/joins/dashes, Even-Odd/NonZero fills, axial/radial gradients, tiling patterns, clipping, alpha, `VectorCanvas`, `PageRasterizer` | Pure managed CPU renderer (no GPU/Skia); minor sub-pixel differences remain in a few strict zero-tolerance tests (see [docs/VISUAL-STATUS.md](docs/VISUAL-STATUS.md)) |
| **Reader & Search** | `ofdrw-reader` | ✅ | Multi-document/template/nested `PageBlock` text extraction & traversal, region text queries, keyword positions (`CrossTextCode` supported), `OfdVersionReader`, `OfdSealReader` | Coordinates reflect source baselines & font metrics (not OCR/pixel ink boxes); no arbitrary-prefix Java XPath compatibility |
| **Fixed-Coordinate Writer** | `ofdrw-writer` | ✅ | `FixedDocumentBuilder`, `FixedPageBuilder`, `AddStyledText` (`Weight`/`Italic`/stroke+fill), templates, composites, attachments, navigation, automatic TTF subsetting | Like upstream, fixed writer does not auto-wrap (use `Ofdrw.Layout` for flowing layout) |
| **Flowing Auto-Layout** | `ofdrw-layout` | 🟡 | `FlowDocument` auto-pagination, headers/footers/page numbers, paragraph boxes (margins/background/borders/orphan-widow control), rich spans/underlines/integrity/placeholders, tables (image/rich cells, `ColumnSpan`/`RowSpan`, multi-row repeated headers, oversized row splitting), simple shaped wrapping | No text justification, auto-hyphenation, BiDi, automatic vertical typesetting, or CSS engine |
| **GM Cryptography** | `ofdrw-gm` | ✅ | Zero-internal-dependency pure managed SM2 (sign/verify/encrypt/decrypt/key exchange, constant-time Montgomery ladder), SM3, SM4 (ECB/CBC, constant-time PKCS#7), DER/ASN.1, X.509 parsing, `ZeroMemory` key clearing | Pure managed software implementation; does not substitute for certified commercial hardware cryptographic modules (HSM) |
| **Document Encryption** | `ofdrw-crypto` | ✅ | GM/T 0099-2020 password (1.1.1) and SM2 certificate (1.1.2) encryption/decryption, KCV check, per-part random IV, mixed recipients, Java `ofdrw` interop options | No bundled vendor-specific cryptographic device SDKs |
| **Electronic Signatures** | `ofdrw-sign` | ✅ | GB/T 35275 SignedData, GM/T 0031 SES v1/v4/v5 creation & verification, PKCS#12 (SM3/PBMAC1/RC2-CBC), PEM, external HSM/UKey callback, `ContinueSign` chaining, riding/keyword stamp positioning, offline cert trust chains, pure BCL RSA/ECDSA verify, RFC 3161/GM/T 0033 timestamps, SVG/OFD seal rendering | No bundled vendor UKey/HSM drivers or online OCSP/CRL fetching (use the external signer callback to integrate hardware signers) |
| **Archive Preflight & Repair** | `ofdrw-archive` | ✅ | OFD-A 24-rule preflight (`OfdArchivePreflight`), basic & strict normalization `OfdAStrict` (metadata/permissions/actions/audio-video/attachments/resource placement/annotations/`PageBlock` flattening/image→PNG/TTF subsetting/orphan pruning) | Structural repair against public rules; not an official OFD-A certification; signed packages refuse mutation by default |
| **Document Tools** | `ofdrw-tool` | ✅ | Merge, extract, delete, rotate, page fit, watermarks, custom page overlays, attachment/metadata editing, navigation | Refuses structural edits on signed OFDs by default to protect digest integrity |
| **Format Converters** | `ofdrw-converter` | 🟡 | **OFD →** PDF (optional embedded TrueType searchable text), PNG/JPEG/BMP, SVG (outlines or optional `<text>`), HTML, text; **→ OFD:** images, plain text, **PDF → OFD** (multi-filter, CCITT G3/G4, standard decryption, clips/alpha/color spaces, inline images, `GBK-EUC-H`, `/FontFile2` extraction, GBK font name decoding, `PdfFontResolver`, `Weight`/`Italic` fidelity, `2 Tr` stroke-bold) | Pure managed bounded PDF→OFD engine (no PDFBox): no Type3 fonts, XFA forms, Mesh shadings, complex soft masks/blend modes, rotated/sheared text matrices, or heavily corrupted PDFs |
| **Unified Facade SDK** | `.NET` addition | ✅ | `Ofdrw.Net` (`OfdToolkit`, `OfdFontLoader`, `OfdStampPosition`, `OfdrwVersion`) | .NET-idiomatic one-stop facade and umbrella NuGet package |
| **OFD-H Medical Records** | `.NET` addition | ✅ | `Ofdrw.Medical` (`GB/T 48666—2026`: `OfdHPackager`, `OfdHValidator`, 3-tier `PublicRes`/`DocumentRes`/`PageRes` normalization, double-layer scanned OCR, UTF-8 XML/JSON machine-readable sections, ZIP linearization, post-sign annotations/search/`ContinueSign`, patient-level exchange combine & de-identification, SES timestamps & media links, internal/external attachments, `Versions`/`DocInfo_N`/`OFDEntries.xml`, 20-clause read-only validation) | Implemented against the published standard clauses; not an official conformity certification; no bundled online OCSP/CRL or vendor UKey drivers |

<details>
<summary><b>Verified Scope & Open Boundaries</b></summary>

- **Verified**:
  - Windows `.NET 10.0.16` and `.NET 8.0.34` full suite: **`2,205 / 2,205` passed** (`0` warnings / `0` errors)
  - OpenSSL 4.1.0 GM cryptographic cross-check: **`4 / 4` passed**
  - `scripts/pack-local.ps1` (all 16 `.nupkg` packages) and offline `ConsumerSmokeTest`: **passed**
  - Real-world complex PDF batch conversion (including unembedded GBK SimSun report PDFs and scanned medical records): font matching, `Weight="700"` fidelity, and zero right-edge clipping verified
  - **Real hospital OFD-H acceptance**: *Long-Term Orders* (1 page, 327.5 KB) and *Temporary Orders* (6 pages, shrinking from 1,199.4 KB to **702.8 KB / -41.7%** via cross-page image deduplication) both passed **`18 Pass / 0 Warning / 0 Fail`** (`2 NotApplicable`) with SES v4 + timestamp + 3-tier resources + post-sign annotations + `OFDEntries.xml`, and opened cleanly in WPS with readable signature metadata (`yyyyMMddHHmmss`)
- **OFD-H (GB/T 48666—2026) open boundaries**:
  - **§9.2 Viewer UI** (auto-locking edit controls on `OFD-H`, warning dialogs, launching external attachments) belongs in desktop/web reader applications; this SDK supplies the underlying rendering, verification, and 20-clause validator
  - **Streaming ZIP64 & medical transcoding**: uses deterministic bounded in-memory Classic ZIP (use external attachments per §7.4.c for multi-hundred-MB DICOM/video); includes GIF→PNG and `OfdHDicomImageInfo` traceability metadata, without bundled DICOM pixel decoders or FFmpeg
  - **Commercial crypto compliance & 3rd-party certification (§8.a / §9.2.e)**: production deployments should connect certified CA certificates, HSM/signature servers, and TSA endpoints via `OfdExternalSm2SignContainerOptions` and `TimestampTokenProvider`
- **Not yet re-run / historical**:
  - The current Windows validation host does not have Java 21 / Linux Poppler / RSVG / Cairo / HarfBuzz installed, so the full cross-implementation visual matrix has not been re-run on the latest commit; historical strict pixel comparisons remain tracked in [docs/VISUAL-STATUS.md](docs/VISUAL-STATUS.md) and [docs/inventory/migration-status.json](docs/inventory/migration-status.json).

</details>

---

## 30-Second Quick Start

### Reference the SDK

```xml
<!-- Option A: Project reference (recommended) -->
<ProjectReference Include="path\to\OFDRW.NET\src\Ofdrw.Net\Ofdrw.Net.csproj" />

<!-- Option B: Local or private NuGet package -->
<PackageReference Include="Ofdrw.Net" Version="0.1.0" />
```

### Example

```csharp
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Net;

// 1. Read text & keyword bounding boxes (mm)
string text = OfdToolkit.ReadText("sample.ofd");
var hits = OfdToolkit.FindKeywordPositions("sample.ofd", ["合计", "金额"]);

// 2. Export directly to PDF / PNG / SVG / HTML
OfdToolkit.ToPdf("sample.ofd", "sample.pdf", new OfdPdfOptions(FlattenSignatures: true));
OfdToolkit.ToPngFiles("sample.ofd", "out_png", new OfdImageOptions(Dpi: 150));

// 3. Convert PDF -> OFD with automatic font matching & bold/italic preservation
byte[] fallback = SfntFontCollection.Load(File.ReadAllBytes(@"C:\Windows\Fonts\simsun.ttc"))
    .ExtractFace(index: 0, stripBitmapTables: true);

OfdToolkit.FromPdf(
    inputPdfPath: "report.pdf",
    outputOfdPath: "report.ofd",
    fallbackFontBytes: fallback,
    fontResolver: PdfFontResolver.FromSystemFonts());

// 4. PDF -> OFD-H (GB/T 48666-2026) & 20-clause compliance check
using Ofdrw.Medical;
var meta = new OfdHMetadata("P-001", "Dr. Zhang", DateOnly.FromDateTime(DateTime.Now), ["Orders", "OFD-H"], "MedicalOrders");
byte[] ofdH = OfdToolkit.FromPdfToOfdHBytes(File.ReadAllBytes("orders.pdf"), fallback, new OfdHPackageOptions(meta)
{
    EnablePostSignAnnotations = true,
    IncludeEntryManifest = true
}, PdfFontResolver.FromSystemFonts());
OfdHValidationReport report = OfdToolkit.ValidateOfdH(ofdH);
Console.WriteLine($"OFD-H Passed={report.AllRequiredPassed} ({report.Clauses.Count} clauses)");
```

> For comprehensive examples (fonts, flowing layout, watermarks, SM2/SES signing, riding stamps, timestamps, GM/T 0099 encryption, OFD-A normalization, and Linux/Docker font deployment), see **[docs/USAGE.md](docs/USAGE.md)** (Chinese).

---

## Module Architecture

The solution consists of **16 `src/` projects** (all targeting `net8.0;net10.0`). Reference `Ofdrw.Net` for everything, or reference individual assemblies as needed.

<details>
<summary><b>Expand all 16 projects</b></summary>

| Project | C# Files | Responsibility |
| --- | ---: | --- |
| **`Ofdrw.Net`** | 11 | **Recommended entry point**: umbrella package & facade (`OfdToolkit`, `OfdFontLoader`, `OfdStampPosition`) |
| `Ofdrw.Core` | 54 | GB/T 33190 core models & depth-limited safe XML |
| `Ofdrw.Packaging` | 23 | Deterministic ZIP container, path security, GBK entry names, live XML cache, `OfdDir` facade |
| `Ofdrw.Font` | 20 | SFNT/TTC/WOFF reading, opt-in bitmap-table stripping, TTF/CFF subsetting, outlines & simple shaping |
| `Ofdrw.Imaging` | 26 | Pure managed PNG / JPEG / BMP / GIF / TIFF codecs |
| `Ofdrw.Graphics` | 14 | Vector paths, pens, gradients, patterns, `VectorCanvas`, `PageRasterizer` |
| `Ofdrw.Reader` | 36 | Document reading, text/keyword search, template/resource scoping, version history |
| `Ofdrw.Writer` | 11 | Fixed-coordinate writer, embedded fonts & auto-subsetting, `AddStyledText`, attachments & navigation |
| `Ofdrw.Layout` | 22 | `FlowDocument` auto-pagination, headers/footers, rich paragraphs & tables |
| `Ofdrw.Gm` | 25 | **Zero internal deps** pure managed GM crypto (SM2/SM3/SM4, ASN.1/DER, X.509) |
| `Ofdrw.Crypto` | 12 | GM/T 0099-2020 password & SM2 certificate encryption/decryption |
| `Ofdrw.Sign` | 9 | GB/T 35275 SignedData, GM/T 0031 SES v1/v4/v5, PKCS#12/PEM, timestamps, seal summary |
| `Ofdrw.Archive` | 10 | OFD-A 24-rule preflight & basic / `OfdAStrict` normalization |
| `Ofdrw.Tool` | 33 | Merge, extract, delete, rotate, page fit, watermarks & custom overlays |
| `Ofdrw.Converter` | 37 | OFD ↔ PDF / PNG / JPEG / BMP / SVG / HTML / Text / image conversion engine |
| `Ofdrw.Medical` | 3 | **GB/T 48666—2026 (OFD-H)** EMR packaging, 3-tier resource normalization, post-sign annotations/search, exchange combine & de-id, timestamps/media links, `Versions`/`DocInfo_N`/`OFDEntries.xml` & 20-clause validation |

</details>

---

## Build, Test & Pack

```powershell
# Build entire solution (net8.0 + net10.0)
dotnet build OFDRW.NET.sln -c Release

# Run standalone test suite (executable entry point, not `dotnet test`)
dotnet run --project tests/Ofdrw.Tests -f net10.0 -c Release -- artifacts/test-results-net10.xml
dotnet run --project tests/Ofdrw.Tests -f net8.0 -c Release -- artifacts/test-results-net8.xml

# Pack all 16 local NuGet packages into artifacts/nuget/
powershell -ExecutionPolicy Bypass -File scripts/pack-local.ps1

# Run consumer smoke test against local NuGet packages
dotnet run --project samples/ConsumerSmokeTest/ConsumerSmokeTest.csproj -c Release -f net10.0

# Optional: OpenSSL SM2/SM3/SM4 cross-check (requires OpenSSL with GM support)
powershell -ExecutionPolicy Bypass -File scripts/verify-openssl-interop.ps1
```

---

## Roadmap

- [x] Pure managed `net8.0;net10.0` core & unified `Ofdrw.Net` facade
- [x] Modular GM/crypto/sign/archive split & constant-time side-channel hardening
- [x] PDF → OFD multi-font matching (`PdfFontResolver`), `/FontFile2` extraction, `simsun.ttc` bitmap-table stripping & `Weight`/`Italic` fidelity
- [x] **GB/T 48666—2026 (OFD-H)** complete SDK (`Ofdrw.Medical`): 3-tier resources, cross-page image deduplication, double-layer OCR, machine-readable sections, linearization, post-sign annotations/`ContinueSign`, exchange combine & de-id, SES timestamps, media links, `Versions`/`DocInfo_N`/`OFDEntries.xml` & 20-clause validator
- [x] Bilingual documentation, community guidelines & dual-TFM CI workflow
- [ ] Publish official packages to **NuGet.org**
- [ ] Add Linux cross-implementation CI checks (Poppler / Cairo / HarfBuzz / Java `ofdrw` reference)
- [ ] Expand PDF → OFD coverage (additional encodings, complex shadings, soft masks) and streaming ZIP64 support

---

## Documentation Index

- **[README.md](README.md)** — 简体中文首页
- **[docs/USAGE.md](docs/USAGE.md)** — Complete SDK Usage Guide (Chinese)
- **[docs/RELEASE-NOTES-v0.2.0.md](docs/RELEASE-NOTES-v0.2.0.md)** — Draft GitHub Release Notes for `v0.2.0` (OFD-H / GB/T 48666—2026)
- **[docs/RELEASE-NOTES-v0.1.0.md](docs/RELEASE-NOTES-v0.1.0.md)** — Draft GitHub Release Notes for `v0.1.0`
- **[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)** — Architecture & layering
- **[docs/MIGRATION.md](docs/MIGRATION.md)** — Upstream Java `ofdrw` migration mapping
- **[docs/inventory/migration-status.json](docs/inventory/migration-status.json)** — Machine-readable inventory
- **[docs/DEPENDENCIES.md](docs/DEPENDENCIES.md)** — Dependency & third-party license audit
- **[docs/VISUAL-STATUS.md](docs/VISUAL-STATUS.md)** — Strict pixel comparison status
- **[CONTRIBUTING.md](CONTRIBUTING.md)** · **[SECURITY.md](SECURITY.md)**

---

## License & Acknowledgments

- Licensed under the **[MIT License](LICENSE)**, matching upstream [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) (`Copyright (c) 2020 Quan guanyu`).
- File-specific third-party notices and test font attributions are recorded in **[NOTICE](NOTICE)**. When embedding or redistributing system/third-party fonts in production, please verify the respective font licenses.
- Sincere gratitude to the authors and community of [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) for creating and maintaining the foundational open-source OFD implementation.
