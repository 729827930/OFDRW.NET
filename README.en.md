<div align="center">

# OFDRW.NET

**Pure Managed, Zero-Dependency .NET SDK for OFD (GB/T 33190) & Medical Records OFD-H (GB/T 48666)**

[![CI](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml/badge.svg)](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet&logoColor=white)
![Dependencies](https://img.shields.io/badge/Dependencies-Zero-2EA44F)
![License](https://img.shields.io/badge/License-MIT-blue)

[简体中文](README.md) | **English** · [Quick Start](#quick-start) · [Usage Guide (ZH)](docs/USAGE.md) · [Release Notes](docs/RELEASE-NOTES-v0.3.0.md) · [Contributing](CONTRIBUTING.md)

</div>

---

## Overview & Tribute

Built with deep respect for [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) (pinned baseline `2.5.0`, MIT License), **OFDRW.NET** is an independent, pure C# / .NET port (BCL only) extended with the unified **`Ofdrw.Net` (`OfdToolkit`)** facade and **`Ofdrw.Medical`** EMR library.

- **Zero runtime dependencies**: no JVM, PDFBox, SkiaSharp, ImageSharp, or BouncyCastle.
- **Modern multi-TFM**: all 16 library projects target `net8.0;net10.0` (compatible with **.NET 8 / 9 / 10 / 11**).
- **Security-hardened**: constant-time SM2/SM4, `ZeroMemory` key clearing, and strict resource budgets.
- **Ready to use**: single static facade `OfdToolkit` for reading, searching, conversion, editing, signing, archiving, and OFD-H validation.

---

## Capabilities at a Glance

| Domain | Highlights |
| --- | --- |
| **Read & Edit** | Text/keyword mm-coordinate search (`CrossTextCode`), safe mutable DOM, multi-document (`Doc_0`/`Doc_1`...) combine/append/split, attachments, outlines/bookmarks/links, `SplitPages`, extract, delete, rotate, watermarks, seals & version inspection, **streaming ZIP64 (>4 GB / >65,535 entries)** |
| **Converters** | **OFD →** PDF (optional embedded TrueType & interactive `/Annots`), PNG/JPEG/BMP, SVG (outlines or `<text>`), static HTML; **→ OFD:** PDF (`/FontFile2`, GBK names, `PdfFontResolver`, rotated text, cross-page image dedup, **lenient recovery / AcroForm / Type3 / SMask / `/JPXDecode` / `/JBIG2Decode`**), **Markdown / safe HTML**, multipage TIFF, images (**JP2/J2K, JB2**), plain text |
| **Layout & Render** | `FlowDocument` auto-pagination, indents/rounded boxes, `RowSpan` headers, **multi-column / floats / `ClearFloats` / two-pass TOC backfill**, `FlowAlignment.Justify`; `VectorCanvas`, offscreen **group opacity**, **Gouraud/LaGouraud shadings**, rich multi-object/image `Pattern`, `Ink`/`PolyLine`/`Polygon` annotations, managed `PageRasterizer` |
| **GM & Int'l Sign** | Managed SM2/SM3/SM4, GB/T 35275 SignedData, GM/T 0031 SES v1/v4/v5, **RSA PKCS#1 v1.5 / PSS & ECDSA CMS `SignedData`**, PKCS#12/PEM, HSM/UKey callback, hybrid chained `ContinueSign`, riding stamps, RFC 3161/GM/T 0033 timestamps, GM/T 0099 encryption |
| **Archive (OFD-A)** | 24-rule preflight (`OfdArchivePreflight`) and `OfdAStrict` normalization/repair |
| **Medical (OFD-H)** | **GB/T 48666—2026**: 3-tier resources, double-layer OCR, UTF-8 XML/JSON machine-readable payloads & **pluggable medical schema validator (4 profiles + WS/T 500 hooks)**, **byte-level media codec inspection**, **keyword auto-positioned collision-free stamp signing**, ZIP linearization & streaming large-archive packaging, post-sign annotations/search/`ContinueSign`, patient-level combine & de-identification, media links, `Versions`/`DocInfo_N`/`OFDEntries.xml`, **20-clause validator** |

---

## Quick Start

```xml
<!-- Recommended: project reference -->
<ProjectReference Include="path\to\OFDRW.NET\src\Ofdrw.Net\Ofdrw.Net.csproj" />

<!-- Or local / private NuGet package -->
<PackageReference Include="Ofdrw.Net" Version="0.3.0" />
```

```csharp
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Medical;
using Ofdrw.Net;

// 1. Read text, keyword boxes, and seal/version summaries
string text = OfdToolkit.ReadText("sample.ofd");
var hits = OfdToolkit.FindKeywordPositions("sample.ofd", ["合计", "金额"]);
var seals = OfdToolkit.GetSeals("sample.ofd");

// 2. Export PDF / PNG / SVG / HTML
OfdToolkit.ToPdf("sample.ofd", "out.pdf", new OfdPdfOptions(FlattenSignatures: true, EmbedTrueTypeFonts: true));
OfdToolkit.ToPngFiles("sample.ofd", "out_png", new OfdImageOptions(Dpi: 150, FlattenSignatures: true));

// 3. PDF -> OFD (font matching, weight fidelity, cross-page image dedup, rotated text)
byte[] simsun = SfntFontCollection.Load(File.ReadAllBytes(@"C:\Windows\Fonts\simsun.ttc"))
    .ExtractFace(index: 0, stripBitmapTables: true);
OfdToolkit.FromPdf("report.pdf", "report.ofd", simsun, PdfFontResolver.FromSystemFonts());

// 4. PDF -> OFD-H (GB/T 48666-2026) & 20-clause validation
var meta = new OfdHMetadata("P-001", "Dr. Zhang", DateOnly.FromDateTime(DateTime.Now), ["Orders", "OFD-H"], "MedicalOrders");
byte[] ofdH = OfdToolkit.FromPdfToOfdHBytes(File.ReadAllBytes("orders.pdf"), simsun, new OfdHPackageOptions(meta)
{
    EnablePostSignAnnotations = true,
    IncludeEntryManifest = true
}, PdfFontResolver.FromSystemFonts());
OfdHValidationReport report = OfdToolkit.ValidateOfdH(ofdH);
Console.WriteLine($"AllRequiredPassed={report.AllRequiredPassed} ({report.Clauses.Count} clauses)");
```

---

## Details (Click to Expand)

<details>
<summary><b>Verified Scope & Open Boundaries</b></summary>

- **Verified locally**:
  - Windows `.NET 10.0.16` & `.NET 8.0.34` full standalone suite: **`2,253 / 2,253` passed** (0 warnings / 0 errors)
  - OpenSSL 4.1.0 GM cross-check: **`4 / 4` passed**
  - `scripts/pack-local.ps1` (**16 `.nupkg` packages**, version `0.3.0`) and offline `ConsumerSmokeTest` passed
  - **All 10 roadmap modules (`M01`–`M10`) complete**: see [docs/ROADMAP.md](docs/ROADMAP.md) and [docs/RELEASE-NOTES-v0.3.0.md](docs/RELEASE-NOTES-v0.3.0.md)
  - Real hospital OFD-H acceptance: *Long-Term Orders* (1 page, 327.5 KB) and *Temporary Orders* (6 pages, **702.8 KB / -41.7%** after dedup) both achieved **`18 Pass / 0 Warning / 0 Fail`** with SES v4 + timestamp + 3-tier resources + post-sign annotations + `OFDEntries.xml`, verified in WPS
- **Open boundaries**:
  - **OFD-H §9.2 Viewer UI** belongs in reader applications (SDK provides rendering, verification & 20-clause checks)
  - **Medical/media transcoding**: no bundled DICOM pixel decoders or FFmpeg (use external attachments per §7.4.c for huge media; use `PackageLargeArchiveStreaming` for streaming ZIP64 archives)
  - **Font/form edges**: no variable fonts, CFF2, color bitmap glyphs, complex BiDi/Arabic shaping, or XFA forms
  - **Commercial crypto compliance (§8.a / §9.2.e)**: connect certified CA/HSM/TSA services via `OfdExternalSm2SignContainerOptions` / `TimestampTokenProvider`
  - See [docs/MIGRATION.md](docs/MIGRATION.md) and [docs/inventory/migration-status.json](docs/inventory/migration-status.json) for full inventory details

</details>

<details>
<summary><b>Architecture (16 Projects, <code>net8.0;net10.0</code>)</b></summary>

| Project | Responsibility |
| --- | --- |
| **`Ofdrw.Net`** | **Recommended entry**: umbrella package & `OfdToolkit` facade (incl. `FromMarkdown*` / `FromHtml*`) |
| **`Ofdrw.Medical`** | **GB/T 48666—2026 (OFD-H)** packaging, double-layer OCR, keyword stamp signing, media codec inspection, pluggable medical schema, annotations, combine/de-id & 20-clause validator |
| `Ofdrw.Core` | GB/T 33190 core models, safe XML, mutable DOM, Gouraud/extended gradients & extended annotations |
| `Ofdrw.Packaging` | Deterministic Classic ZIP & opt-in streaming ZIP64, path guards, GBK names & linearization |
| `Ofdrw.Font` | SFNT/TTC/WOFF reading, bitmap-table stripping, TTF/CFF subsetting & simple shaping |
| `Ofdrw.Imaging` | Managed PNG / JPEG / BMP / GIF / TIFF / **JP2 / J2K** / **JB2 (JBIG2)** codecs & shared MQ coder |
| `Ofdrw.Graphics` | Vector paths, group opacity, Gouraud/extended gradients, rich `Pattern`, `VectorCanvas`, `PageRasterizer` |
| `Ofdrw.Reader` | Reader, text/keyword search, templates & versions |
| `Ofdrw.Writer` | Fixed writer, auto-subsetting & `AddStyledText` |
| `Ofdrw.Layout` | `FlowDocument`, spanning tables, multi-column/floats/TOC backfill & `FlowAlignment.Justify` |
| `Ofdrw.Gm` | Zero-internal-dep SM2/SM3/SM4, ASN.1/DER & X.509 |
| `Ofdrw.Crypto` | GM/T 0099-2020 password & SM2 certificate encryption |
| `Ofdrw.Sign` | GB/T 35275 SignedData, GM/T 0031 SES v1/v4/v5, **RSA/ECDSA CMS `SignedData`**, timestamps & seals |
| `Ofdrw.Archive` | OFD-A 24-rule preflight & `OfdAStrict` repair |
| `Ofdrw.Tool` | Merge, extract, delete, rotate, watermarks, overlays & multi-doc (`Doc_0`/`Doc_1`...) split/combine |
| `Ofdrw.Converter` | OFD ↔ PDF (lenient/AcroForm/Type3/SMask/`/JPXDecode`/`/JBIG2Decode`/interactive `/Annots`) / PNG / JPEG / BMP / SVG / HTML / Markdown / Text / TIFF / image converters |

</details>

<details>
<summary><b>Build, Test & Local Pack</b></summary>

```powershell
dotnet build OFDRW.NET.sln -c Release
dotnet run --project tests/Ofdrw.Tests -f net10.0 -c Release -- artifacts/test-results-net10.xml
dotnet run --project tests/Ofdrw.Tests -f net8.0 -c Release -- artifacts/test-results-net8.xml
powershell -ExecutionPolicy Bypass -File scripts/pack-local.ps1
dotnet run --project samples/ConsumerSmokeTest/ConsumerSmokeTest.csproj -c Release -f net10.0
```

</details>

---

## Documentation

- **[docs/USAGE.md](docs/USAGE.md)** — Complete usage guide (Chinese)
- **[docs/RELEASE-NOTES-v0.3.0.md](docs/RELEASE-NOTES-v0.3.0.md)** — `v0.3.0` Release Notes (`M01`–`M10` complete)
- **[docs/ROADMAP.md](docs/ROADMAP.md)** — Modular Completion Roadmap (`M01`–`M10` all done, ZH)
- [docs/RELEASE-NOTES-v0.2.0.md](docs/RELEASE-NOTES-v0.2.0.md) · [README.md](README.md) · [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) · [docs/MIGRATION.md](docs/MIGRATION.md) · [docs/DEPENDENCIES.md](docs/DEPENDENCIES.md) · [CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md)

---

## License & Acknowledgments

Licensed under the **[MIT License](LICENSE)**, matching upstream [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) (`Copyright (c) 2020 Quan guanyu`). File-level notices and font attributions are recorded in **[NOTICE](NOTICE)**. Sincere thanks to the `ofdrw/ofdrw` authors and contributors!
