# Ofdrw.Net

Pure .NET (zero external runtime dependencies) SDK for Chinese national fixed-layout document format **OFD (GB/T 33190-2016)**.

Supported target frameworks: **`net8.0`** and **`net10.0`** (compatible with .NET 8, 9, 10, and 11).

## Quick Reference

```xml
<!-- Project reference -->
<ProjectReference Include="path\to\src\Ofdrw.Net\Ofdrw.Net.csproj" />

<!-- Or local NuGet package (built via scripts/pack-local.ps1) -->
<PackageReference Include="Ofdrw.Net" Version="0.1.0" />
```

## Common Usage (`OfdToolkit`)

```csharp
using Ofdrw.Net;
using Ofdrw.Tool;

// 1. Read text, metadata, keyword positions, attachments
string text = OfdToolkit.ReadText("invoice.ofd");
int pages = OfdToolkit.GetPageCount("invoice.ofd");
var hits = OfdToolkit.FindKeywordPositions("invoice.ofd", ["合计", "金额"]);

// 2. Export directly to PDF, PNG, JPEG, BMP, SVG, HTML (no forced ZIP wrapper)
OfdToolkit.ToPdf("invoice.ofd", "invoice.pdf", new OfdPdfOptions(FlattenSignatures: true));
var pngFiles = OfdToolkit.ToPngFiles("invoice.ofd", "out_png", new OfdImageOptions(Dpi: 150, FlattenSignatures: true));

// 3. Import Images / Text / PDF -> OFD
using Ofdrw.Converter;
var font = OfdFontLoader.FromFile("NotoSansSC-Regular.ttf");
OfdToolkit.FromImages(["scan1.png", "scan2.jpg"], "scans.ofd");
OfdToolkit.FromPdf("input.pdf", "from_pdf.ofd", font.Bytes, PdfFontResolver.FromSystemFonts());
OfdToolkit.FromText("你好，OFD！", font.Bytes, "hello.ofd", title: "示例文档");

// 4. Merge / extract / delete / rotate
OfdToolkit.Merge(["a.ofd", "b.ofd"], "merged.ofd");
byte[] rotated = OfdToolkit.RotatePages(File.ReadAllBytes("merged.ofd"), 90);

// 5. Sign with PKCS#12, PEM, or external HSM/UKey signer (zero private key exposure)
var externalSigner = new OfdExternalSm2SignContainerOptions(
    certDer,
    attachedDigest => MyHsmSign(attachedDigest));
var signed = OfdToolkit.SignWithExternalSigner(File.ReadAllBytes("doc.ofd"), externalSigner);
var report = OfdToolkit.ValidateSignatures(signed.PackageBytes, trustOptions);

// 6. Riding (骑缝章) & keyword stamp positioning
using var reader = Ofdrw.Reader.OfdReader.Open(new MemoryStream(File.ReadAllBytes("contract.ofd")));
var ridingSpecs = OfdStampPosition.Riding(reader, widthMm: 40, heightMm: 40, yMm: 100);
var kwSpecs = OfdStampPosition.FromKeyword(reader, "盖章处", widthMm: 40, heightMm: 40);

// 7. Encrypt / decrypt (GM/T 0099-2020) and OFD-A preflight / normalize
byte[] enc = OfdToolkit.EncryptWithPassword(File.ReadAllBytes("doc.ofd"), "secret");
byte[] dec = OfdToolkit.DecryptWithPassword(enc, "secret");
var preflight = OfdToolkit.CheckArchive(dec);
var normalized = OfdToolkit.NormalizeArchive(dec, new ArchiveNormalizationOptions(PruneOrphans: true));
var strictArchive = OfdToolkit.NormalizeArchiveStrict(dec);

// 8. Watermark / overlay on existing unsigned OFDs & RFC 3161 / GM/T 0033 timestamps
byte[] watermarked = OfdToolkit.AddWatermark(dec, new OfdWatermarkOptions("内部资料", font.Bytes, Tiled: true));
byte[] tsaReq = OfdToolkit.CreateTimestampRequest(watermarked);
```

## Additional Capabilities

- **PDF → OFD Deep Engine**: multi-filter pipeline (`ASCIIHex`/`ASCII85`/`RunLength`/`LZW`/`Flate` + PNG/TIFF predictors, `CCITTFaxDecode` Group 3/4), Standard Security Handler decryption (`RC4-40/128`, `AES-128-CBC`, optional `password`), `W`/`W*` clipping → `<ofd:Clips>`, `/ExtGState`, `DeviceCMYK`/`Indexed`/`ICCBased`/`CalRGB`/`CalGray`, `ImageMask`, inline `BI..ID..EI` images, `WinAnsi`/`MacRoman`/`Differences` + Type0 `/GBK-EUC-H` encodings, GBK font-name decoding, embedded `/FontFile2` extraction, `PdfFontResolver` multi-font matching, `Weight`/`Italic` preservation, `2 Tr` stroke-bold support, and opt-in TTC bitmap-table stripping (`EBDT`/`EBLC`/`EBSC`).
- **GM / CMS / Signing / Crypto Interop**: detached CMS with PKCS#9 `authenticatedAttributes`, pure BCL RSA/ECDSA verification alongside SM2, RFC 3161 / GM/T 0033 timestamps & `TimestampTokenProvider`, `OfdSignMode.ContinueSign`, vector SVG & embedded OFD seal rendering, PKCS#12 `hmacWithSM3`/`PBMAC1`/`RC2-CBC`, KCV verification, per-part random IV, and mixed password+certificate recipients.
- **Fonts, Vector, Export & Facades**: WOFF 1.0 decoder (`WoffFontDecoder` / `OfdFontLoader`), `FixedDocumentBuilder.AutoSubsetEmbeddedFonts`, `VectorCanvas` `Arc`/linear/radial gradients, `SvgPageOptions.EmitTextElements`, `PdfExportOptions.EmbedTrueTypeFonts` (`/CIDFontType2` + `/FontFile2` + `/ToUnicode`), `KeywordPositionLimits.CrossTextCode` (enabled by default in `OfdToolkit.FindKeywordPositions`), `OfdVersionReader`, `OfdSealReader`, and `OfdDir`/`DocDir`/`PageDir`/`SignsDir`.
- **OFD-A Archive Repair**: `ArchiveNormalizationOptions.OfdAStrict` / `OfdToolkit.NormalizeArchiveStrict` repairs single-doc, permissions, extensions, non-Goto document/outline actions, audio/video, non-TXT/XML attachments, image extensions, `PublicRes`→`DocumentRes` placement, annotation flags/appearance, `ImageObject/@Interpolate`, `PageBlock` depth ≥ 4, missing `TextObject/@Size`, horizontal-scale `CTM`→`HScale`, zero-area clips, BMP/GIF/TIFF→PNG conversion, embedded TTF subsetting, `ColorSpace/@Type` casing, and orphan pruning.
- **OFD-H Electronic Medical Records (`Ofdrw.Medical`, GB/T 48666—2026)**: `OfdToolkit.FromPdfToOfdH` / `FromPdfToOfdHBytes`, `PackageAsOfdH`, `CreateDoubleLayerOfdH` (`Background` scan image + invisible `Body` OCR text layer), `AddOfdHAnnotation` / `ReadOfdHAnnotations` / `SearchOfdHAnnotations`, `CombineOfdHForExchange` (strip prior sigs, optional de-id & machine-readable removal, re-sign), `AppendOfdHVersionSnapshot`, `AttachOfdHEntryManifest`, `ReadOfdHInfo`, `ValidateOfdH` (20-clause read-only evaluator covering `DocType="OFD-H"`, single `Doc_0`, Deflate & ZIP linearization, decryption check, 3-tier `PublicRes`/`DocumentRes`/`PageRes` normalization, font embedding, image/media whitelist, required metadata, permissions, UTF-8 XML/JSON machine-readable sections, reference closure with external `http(s)` attachment allowance, SM2/SES signature coverage, double-layer check, history versions, trusted timestamps, and `OFDEntries.xml` anti-smuggling manifest).

Full Chinese usage guide: see `docs/USAGE.md` in the repository (<https://github.com/ofdrw-net/OFDRW.NET/blob/main/docs/USAGE.md>).

Licensed under MIT. See `LICENSE` and `NOTICE`.
