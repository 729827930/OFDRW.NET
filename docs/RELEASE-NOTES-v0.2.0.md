# OFDRW.NET v0.2.0（发布说明草稿 / Draft Release Notes）

> **致敬上游**：本项目基于 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw)（MIT License，`Copyright (c) 2020 Quan guanyu`）独立移植与扩展，保持 100% 纯 .NET 托管、零第三方运行时依赖。
>
> **Upstream Tribute**: Built with deep respect on the foundations of [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) (MIT License, `Copyright (c) 2020 Quan guanyu`), 100% pure managed .NET with zero external runtime dependencies.

---

## 简体中文

### 核心新增：`Ofdrw.Medical` — GB/T 48666—2026（OFD-H）电子病历完整 SDK

新增独立零依赖项目 **`Ofdrw.Medical`**（已聚合至 `Ofdrw.Net` / `OfdToolkit`，全解决方案共 16 个库项目，`net8.0;net10.0`），打通 GB/T 48666—2026《电子病历版式文档技术要求》后端生成、转换、签章、组合与合规校验全链路：

- **OFD-H 封装与转换**：`OfdToolkit.FromPdfToOfdH` / `FromPdfToOfdHBytes`、`PackageAsOfdH`、`ReadOfdHInfo`，默认写入 `DocType="OFD-H"`、单文档 `Doc_0`、Deflate 压缩与 ZIP 线性化顺序。
- **三层资源规范化（§7.2.a）**：双向迁移字型/色彩空间至 `Doc_0/PublicRes.xml`、多页共享资源至 `Doc_0/DocumentRes.xml`，并将仅单页使用的多媒体自动下沉至 `Doc_0/Pages/Page_N/PageRes.xml`。
- **双层扫描病历 OCR（§3.11 / §7.3.e）**：`CreateDoubleLayerOfdH` 生成 `Background` 扫描影像层 + `Body` 不可见 `Stroke=false Fill=false` OCR 文本层。
- **机读结构化信息（§7.5）**：UTF-8 XML（`CustomTags`）与 JSON 附件序列化及 `Header / Metadata / Identity` 三组必填段校验。
- **签后加注、检索与续签（§3.12 / §5.3.3 / §6.3.f/g）**：支持 `EnablePostSignAnnotations = true`、`AddOfdHAnnotation`、`ReadOfdHAnnotations`、`SearchOfdHAnnotations`，不破坏原签章并支持 `ContinueSign` 追签。
- **患者维度跨病历组合与脱敏（§3.10 / §5.3.2）**：`CombineOfdHForExchange` 自动剥离原签、可选剥离机读数据与患者身份脱敏、重新线性化并重新签章。
- **SES 时间戳、多媒体跳转与高级归档（§6.3 / §7.2.d / §7.3.f / §7.6 / 表 1）**：支持 `TimestampTokenProvider`、`OfdHMediaLinkSpec`（外部 `URI` / `Goto` / `GotoA`）、`OfdHDicomImageInfo` 溯源元数据、`AppendOfdHVersionSnapshot`（`Versions`）、`WriteDocInfoRevision`（`DocInfo_N.xml`）、`AttachOfdHEntryManifest`（`OFDEntries.xml` 防夹带清单）。
- **20 项条款只读合规校验**：`OfdToolkit.ValidateOfdH` 逐条核验并输出 `Pass / Fail / Warning / NotApplicable` 报告及 `BaseArchiveReport`。

### 重要修复与性能优化

- **跨页图片 SHA-256 去重**：`PdfOfdConverter` 改为按全局内容哈希复用图片 `ResourceID`。真实 6 页医院病历《临时医嘱单》内嵌图片从 **42 → 21 张**，OFD-H 体积从 **1,199.4 KB → 702.8 KB（约 -41.7%）**。
- **签名时间阅读器兼容修复**：`OfdDocumentSigning` 默认 `<ofd:SignatureDateTime>` 改为 14 位紧凑本地时间格式 `yyyyMMddHHmmss`（解决 WPS 等阅读器将带 `T`/`-` 的 ISO-8601 字符串显示为 `0000/00/00 00:00:00` 的问题），同时在 `OfdHPackageOptions` 中支持显式覆盖。
- **按需兼容开关**：`ArchiveCheckLimits.AllowSignedInput`（默认 `false`）、`OfdPackageBuilder.LinearizeEntries`、`FixedDocumentBuilder.DocType`/`LinearizePackage`，导出器支持 `AllowExtendedDocTypes`/`OmitCustomTags`（均默认严格）。

### v0.2.0 追加补齐的常用能力

- **流式排版两端对齐（`FlowAlignment.Justify`）**：`FlowDocument` 自动将行内余量均匀分配至各字形 `DeltaX`（末行硬换行保持左对齐）。
- **PDF 旋转/倾斜文字矩阵支持**：`PdfTextLimits` / `PdfOfdConversionOptions` 新增 `AllowTransformedTextMatrix`（默认 `false`；`OfdToolkit.FromPdfToBytes` 与 `OfdHPackager.ConvertPdfToOfdH` 默认启用），自动输出 `TextObject/@CTM` 并扩展安全包围盒。
- **`OfdToolkit` 门面与导出器全对齐**：
  - 新增 `SplitPages` / `SplitPagesToDirectory`（一键拆页）、`FromTiffToBytes` / `FromTiff` / `FromTiffToOfdHBytes`（单/多页 TIFF 直转）、`GetSeals`（印章/签名摘要）、`GetVersions`（历史版本列表）；
  - `OfdPdfOptions` 新增 `EmbedTrueTypeFonts`、`OfdSvgOptions` 新增 `EmitTextElements`；
  - `HtmlExporter` 新增 `AllowExtendedDocTypes` / `OmitCustomTags` / `OmitAttachments`，`OfdToolkit.ToHtmlBytes` 无缝支持已签章 OFD-H。
- **Windows CI 修复**：修正 `.gitattributes` SVG 夹具换行规则，解决 `windows-latest` 下 `SvgPatternTests.Legacy()` 字节比对失败问题。
- **README 精简重构**：主视图清爽直观，详细对比、16 项目架构与构建命令折叠收起。

### 验证摘要

- `OFDRW.NET.sln -c Release`（`net8.0;net10.0`）：**0 警告 / 0 错误**
- 独立测试套件：`net10.0` 与 `net8.0` 均为 **`2,208 / 2,208` 通过**
- 真实医院病历（《长期医嘱单》《临时医嘱单》）OFD-H 验收：**`18 Pass / 0 Warning / 0 Fail`**（2 项 `NotApplicable`），并经 WPS 实测验证
- 本地打包：`scripts/pack-local.ps1` 成功产出 **16 个 `0.2.0` `.nupkg`**（含 `Ofdrw.Medical.0.2.0.nupkg`）；`ConsumerSmokeTest` 通过（`trust=VERIFIED`）

---

## English

### Highlights: `Ofdrw.Medical` — Complete Backend SDK for GB/T 48666—2026 (OFD-H)

Added the zero-dependency **`Ofdrw.Medical`** library (aggregated into `Ofdrw.Net` / `OfdToolkit`, bringing the solution to 16 `src/` projects targeting `net8.0;net10.0`):

- **Packaging & conversion**: `FromPdfToOfdH`, `FromPdfToOfdHBytes`, `PackageAsOfdH`, `ReadOfdHInfo` (`DocType="OFD-H"`, single `Doc_0`, Deflate & ZIP linearization).
- **3-tier resource normalization (§7.2.a)**: `Fonts`/`ColorSpaces` in `PublicRes.xml`, shared media/params in `DocumentRes.xml`, and single-page-only `MultiMedia` moved to `Page_N/PageRes.xml`.
- **Double-layer scanned OCR EMR (§3.11 / §7.3.e)**: `CreateDoubleLayerOfdH` (`Background` scan image + invisible `Body` OCR text with `Stroke=false Fill=false`).
- **Machine-readable sections (§7.5)**: UTF-8 XML (`CustomTags`) and JSON attachments with `Header / Metadata / Identity` validation.
- **Post-sign annotations, search & `ContinueSign` (§3.12 / §5.3.3 / §6.3.f/g)**: `EnablePostSignAnnotations`, `AddOfdHAnnotation`, `ReadOfdHAnnotations`, `SearchOfdHAnnotations`.
- **Patient-level combination & de-identification (§3.10 / §5.3.2)**: `CombineOfdHForExchange` strips prior signatures, optionally removes machine-readable payloads & de-identifies patient metadata, linearizes, and re-signs.
- **SES timestamps, media links & Table 1 archive extensions**: `TimestampTokenProvider`, `OfdHMediaLinkSpec` (`URI` / `Goto` / `GotoA`), `OfdHDicomImageInfo`, `AppendOfdHVersionSnapshot`, `WriteDocInfoRevision`, and `AttachOfdHEntryManifest` (`OFDEntries.xml`).
- **20-clause compliance validator**: `ValidateOfdH` returns per-clause `Pass / Fail / Warning / NotApplicable` results plus `BaseArchiveReport`.

### Fixes & Performance

- **Cross-page SHA-256 image deduplication** in `PdfOfdConverter` (6-page real hospital *Temporary Orders*: 42 → 21 images, **1,199.4 KB → 702.8 KB / -41.7%**).
- **Compact `SignatureDateTime` default (`yyyyMMddHHmmss`)** in `OfdDocumentSigning` for WPS / Suwell / Foxit compatibility (explicit override still honored).
- **Additional SDK features**: `FlowAlignment.Justify`, opt-in rotated PDF text matrices (`AllowTransformedTextMatrix`), `OfdToolkit.SplitPages` / `SplitPagesToDirectory` / `FromTiff` / `FromTiffToOfdHBytes` / `GetSeals` / `GetVersions`, `OfdPdfOptions.EmbedTrueTypeFonts`, `OfdSvgOptions.EmitTextElements`, and `HtmlExporter` OFD-H support.
- **Windows CI fix**: updated `.gitattributes` for relocated SVG test fixtures (`tests/Ofdrw.Tests/Fixtures/**/*.svg -text`).
- **Streamlined README**: clean scannable landing page with collapsible details.

### Verification

- `OFDRW.NET.sln -c Release` (`net8.0;net10.0`): **0 warnings / 0 errors**
- Full standalone suite: **`2,208 / 2,208` passed** on both `net10.0` and `net8.0`
- Real hospital OFD-H acceptance: **`18 Pass / 0 Warning / 0 Fail`** (`2 NotApplicable`) on both sample records
- Local NuGet pack: **16 `0.2.0` `.nupkg` packages** + `ConsumerSmokeTest` passed (`trust=VERIFIED`)

### Open Boundaries (GB/T 48666—2026)

- **§9.2 Viewer UI** (auto-locking edit controls, warning dialogs, launching external attachments) belongs in reader apps.
- **Streaming ZIP64 & medical transcoding**: bounded in-memory Classic ZIP (use external attachments per §7.4.c for huge media); no bundled DICOM pixel decoders or FFmpeg.
- **Commercial crypto compliance (§8.a / §9.2.e)**: integrate certified CA/HSM/TSA services via `OfdExternalSm2SignContainerOptions` and `TimestampTokenProvider`.
