<div align="center">

# OFDRW.NET

**纯托管、零依赖的 .NET 国产版式文档 OFD（GB/T 33190）与电子病历 OFD-H（GB/T 48666）开发套件**

[![CI](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml/badge.svg)](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet&logoColor=white)
![Dependencies](https://img.shields.io/badge/Dependencies-Zero-2EA44F)
![License](https://img.shields.io/badge/License-MIT-blue)

**简体中文** | [English](README.en.md) · [快速开始](#快速开始) · [完整调用文档](docs/USAGE.md) · [发布说明](docs/RELEASE-NOTES-v0.3.0.md) · [参与贡献](CONTRIBUTING.md)

</div>

---

## 简介与致敬

本项目以 Java 生态广受好评的开源参考实现 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw)（基线 `2.5.0` / MIT License）为蓝本，使用纯 C# / .NET（仅依赖 BCL）独立重写与扩展，并新增统一门面 **`Ofdrw.Net`（`OfdToolkit`）** 与电子病历模块 **`Ofdrw.Medical`**。

- **零第三方运行时依赖**：无需 JVM、PDFBox、SkiaSharp、ImageSharp 或 BouncyCastle，容器部署轻量干净。
- **现代多框架**：全部 16 个库项目默认编译 `net8.0;net10.0`，无缝支持 **.NET 8 / 9 / 10 / 11**。
- **安全可信**：常量时间 SM2/SM4、`ZeroMemory` 私钥清零、严格防 DoS 资源预算，拒绝静默丢弃内容。
- **开箱即用**：`OfdToolkit` 一站式覆盖读取、检索、互转、合并拆分、签章加密、归档与 OFD-H 合规自检。

---

## 核心能力一览

| 领域 | 核心功能 |
| --- | --- |
| **读写与编辑** | 文本/关键词毫米坐标检索（跨 `TextCode`）、安全可变 DOM 局部修改、多文档（`Doc_0`/`Doc_1`...）合并追加与拆分、附件、书签/大纲/链接、`SplitPages`、提取、删除、旋转、水印、版本与印章摘要、**流式 ZIP64（>4GB / >65,535 条目）** |
| **格式互转** | **OFD →** PDF（可选内嵌 TrueType 与交互式 `/Annots`）、PNG/JPEG/BMP、SVG（轮廓或 `<text>`）、静态 HTML；**→ OFD：** PDF（内嵌字体提取、GBK 解码、`PdfFontResolver`、旋转文字矩阵、跨页图片去重、**畸形容错 / AcroForm 扁平化 / Type3 / SMask 诊断 / `/JPXDecode` / `/JBIG2Decode`**）、**Markdown / 安全 HTML**、多页 TIFF、常规图片（含 **JP2/J2K、JB2**）、纯文本 |
| **排版与渲染** | `FlowDocument` 自动分页、缩进/圆角框、多行表头 `RowSpan`、**多栏/浮动/`ClearFloats`/双遍目录回填**、`Justify` 两端对齐；`VectorCanvas`、离屏**群组透明**、**Gouraud/LaGouraud 渐变**、多对象/位图平铺 `Pattern`、`Ink`/`PolyLine`/`Polygon` 批注与纯托管 `PageRasterizer` |
| **国密与国际签章** | 纯托管 SM2/SM3/SM4、GB/T 35275 SignedData、GM/T 0031 SES v1/v4/v5、**RSA PKCS#1 v1.5 / PSS & ECDSA CMS `SignedData`**、PKCS#12/PEM、外部 HSM/UKey 回调、续签 `ContinueSign`（支持混合链式签章）、骑缝章、RFC 3161 / GM/T 0033 时间戳、GM/T 0099 口令/证书加解密 |
| **归档 OFD-A** | 24 项规则预检（`OfdArchivePreflight`）与 `OfdAStrict` 严格规范化修复（资源迁移、转 PNG、字体子集化、孤儿清理等） |
| **电子病历 OFD-H** | **GB/T 48666—2026**：三层资源规范化、双层扫描 OCR、UTF-8 XML/JSON 机读段与**可插拔医疗 Schema 校验（内置 4 类病历 + WS/T 500 钩子）**、**音视频字节级编解码深检**、**关键词自动定位防重叠签章**、ZIP 线性化与流式大归档封装、签后加注与检索/`ContinueSign`、患者维度组合脱敏、多媒体链接、`Versions`/`DocInfo_N`/`OFDEntries.xml`、**20 项条款只读校验** |

---

## 快速开始

```xml
<!-- 推荐：直接引用聚合项目 -->
<ProjectReference Include="path\to\OFDRW.NET\src\Ofdrw.Net\Ofdrw.Net.csproj" />

<!-- 或引用本地 / 私有源 NuGet 包 -->
<PackageReference Include="Ofdrw.Net" Version="0.3.0" />
```

```csharp
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Medical;
using Ofdrw.Net;

// 1. 读取文本、关键词坐标与印章/版本摘要
string text = OfdToolkit.ReadText("sample.ofd");
var hits = OfdToolkit.FindKeywordPositions("sample.ofd", ["合计", "金额"]);
var seals = OfdToolkit.GetSeals("sample.ofd");

// 2. 导出 PDF / PNG / SVG / HTML
OfdToolkit.ToPdf("sample.ofd", "out.pdf", new OfdPdfOptions(FlattenSignatures: true, EmbedTrueTypeFonts: true));
OfdToolkit.ToPngFiles("sample.ofd", "out_png", new OfdImageOptions(Dpi: 150, FlattenSignatures: true));

// 3. PDF → OFD（自动匹配字体、保留字重、跨页图片去重、支持旋转文字）
byte[] simsun = SfntFontCollection.Load(File.ReadAllBytes(@"C:\Windows\Fonts\simsun.ttc"))
    .ExtractFace(index: 0, stripBitmapTables: true);
OfdToolkit.FromPdf("report.pdf", "report.ofd", simsun, PdfFontResolver.FromSystemFonts());

// 4. PDF → OFD-H（GB/T 48666—2026）并执行 20 项条款合规校验
var meta = new OfdHMetadata("P-001", "张医生", DateOnly.FromDateTime(DateTime.Now), ["医嘱", "OFD-H"], "临时医嘱单");
byte[] ofdH = OfdToolkit.FromPdfToOfdHBytes(File.ReadAllBytes("orders.pdf"), simsun, new OfdHPackageOptions(meta)
{
    EnablePostSignAnnotations = true,
    IncludeEntryManifest = true
}, PdfFontResolver.FromSystemFonts());
OfdHValidationReport report = OfdToolkit.ValidateOfdH(ofdH);
Console.WriteLine($"AllRequiredPassed={report.AllRequiredPassed} ({report.Clauses.Count} clauses)");
```

> 更多示例（流式排版、水印、骑缝章、时间戳、加解密、OFD-A 修复、Linux/Docker 部署）见 **[docs/USAGE.md](docs/USAGE.md)**。

---

## 详细说明（点击展开）

<details>
<summary><b>与原版 Java <code>ofdrw</code> 对比、实测结果与边界</b></summary>

- **已在本机实测通过**：
  - Windows `.NET 10.0.16` 与 `.NET 8.0.34` 全量独立测试：**`2,253 / 2,253` 通过**（0 警告 / 0 错误）
  - OpenSSL 4.1.0 国密原语交叉校验：**`4 / 4` 通过**
  - `scripts/pack-local.ps1` 全套 **16 个 `.nupkg`**（`0.3.0`）与 `ConsumerSmokeTest` 离线冒烟通过
  - **`M01`–`M10` 全部 10 个模块补齐**：详见 [docs/ROADMAP.md](docs/ROADMAP.md) 与 [docs/RELEASE-NOTES-v0.3.0.md](docs/RELEASE-NOTES-v0.3.0.md)
  - 真实医院电子病历验收：《长期医嘱单》（1 页，327.5 KB）与《临时医嘱单》（6 页，去重后 **702.8 KB / -41.7%**）在 SES v4 + 时间戳 + 三层资源 + 签后加注 + `OFDEntries.xml` 下均达成 **`18 Pass / 0 Warning / 0 Fail`**，并经 WPS 实测验证
- **当前明确边界**：
  - **OFD-H §9.2 客户端阅读器 UI**（打开自动禁编辑、弹窗提示、外部附件拉起）属于阅读器前端范畴，不在纯 SDK 库内
  - **专业医学影像与音视频转码**：不内置 DICOM 像素解码或 FFmpeg 音视频转码（大媒体建议按 §7.4.c 走外部附件；大包归档可用 `PackageLargeArchiveStreaming` 流式 ZIP64）
  - **字体与表单边缘特性**：暂不支持可变字体、CFF2、彩色位图字形、BiDi/阿拉伯语等复杂整形及 XFA 表单
  - **商密资质与第三方认证（§8.a / §9.2.e）**：生产环境请通过 `OfdExternalSm2SignContainerOptions` / `TimestampTokenProvider` 接入合规 CA/HSM/TSA 服务
  - 详细模块级迁移状态见 [docs/MIGRATION.md](docs/MIGRATION.md) 与 [docs/inventory/migration-status.json](docs/inventory/migration-status.json)

</details>

<details>
<summary><b>模块架构（16 个项目，<code>net8.0;net10.0</code>）</b></summary>

| 项目 | 职责 |
| --- | --- |
| **`Ofdrw.Net`** | **推荐入口**：统一聚合包与高层门面 `OfdToolkit`（含 `FromMarkdown*` / `FromHtml*` 等） |
| **`Ofdrw.Medical`** | **GB/T 48666—2026（OFD-H）** 电子病历打包、双层 OCR、关键词防重叠签章、音视频深检、可插拔医疗 Schema、加注、组合脱敏与 20 项校验 |
| `Ofdrw.Core` | GB/T 33190 核心模型、安全 XML、可变 DOM 包装、Gouraud/扩展渐变与扩展批注 |
| `Ofdrw.Packaging` | 确定性 Classic ZIP 与按需流式 ZIP64 容器、路径防护、GBK 文件名兼容与线性化排序 |
| `Ofdrw.Font` | SFNT/TTC/WOFF 解析、点阵表剥离、TTF/CFF 子集化与简单整形 |
| `Ofdrw.Imaging` | 纯托管 PNG / JPEG / BMP / GIF / TIFF / **JP2 / J2K** / **JB2 (JBIG2)** 编解码与共享 MQ 算术 coder |
| `Ofdrw.Graphics` | 矢量路径、群组透明、Gouraud/扩展渐变、多对象 `Pattern`、`VectorCanvas`、`PageRasterizer` |
| `Ofdrw.Reader` | 读取、文本/关键词检索、模板作用域、版本历史 |
| `Ofdrw.Writer` | 固定坐标写入、自动字体子集化、`AddStyledText` |
| `Ofdrw.Layout` | `FlowDocument` 自动排版、表格/多行表头、多栏/浮动/目录回填、`Justify` 两端对齐 |
| `Ofdrw.Gm` | 零内部依赖国密原语（SM2/SM3/SM4、ASN.1/DER、X.509） |
| `Ofdrw.Crypto` | GM/T 0099-2020 口令与证书加解密 |
| `Ofdrw.Sign` | GB/T 35275 SignedData、GM/T 0031 SES v1/v4/v5、**RSA/ECDSA CMS `SignedData`**、时间戳、印章读取 |
| `Ofdrw.Archive` | OFD-A 24 项预检与 `OfdAStrict` 修复 |
| `Ofdrw.Tool` | 合并、提取、删除、旋转、水印、叠加、多文档（`Doc_0`/`Doc_1`...）拆分合并 |
| `Ofdrw.Converter` | OFD ↔ PDF（容错/AcroForm/Type3/SMask/`/JPXDecode`/`/JBIG2Decode`/交互 `/Annots`） / PNG / JPEG / BMP / SVG / HTML / Markdown / Text / TIFF / 图片互转 |

</details>

<details>
<summary><b>构建、测试与本地打包命令</b></summary>

```powershell
# 编译（net8.0 + net10.0）
dotnet build OFDRW.NET.sln -c Release

# 运行独立测试套件（入口为 exe，非 dotnet test）
dotnet run --project tests/Ofdrw.Tests -f net10.0 -c Release -- artifacts/test-results-net10.xml
dotnet run --project tests/Ofdrw.Tests -f net8.0 -c Release -- artifacts/test-results-net8.xml

# 打包 16 个本地 NuGet 包（artifacts/nuget/）并运行冒烟测试
powershell -ExecutionPolicy Bypass -File scripts/pack-local.ps1
dotnet run --project samples/ConsumerSmokeTest/ConsumerSmokeTest.csproj -c Release -f net10.0
```

Linux / macOS 隔离环境可参考 [scripts/dev-env.sh](scripts/dev-env.sh)。

</details>

---

## 文档索引

- **[docs/USAGE.md](docs/USAGE.md)** — 完整中文调用教程
- **[docs/RELEASE-NOTES-v0.3.0.md](docs/RELEASE-NOTES-v0.3.0.md)** — `v0.3.0` 发布说明（`M01`–`M10` 全完成）
- **[docs/ROADMAP.md](docs/ROADMAP.md)** — 分模块补齐路线图（`M01`–`M10` 已全部勾选）
- [docs/RELEASE-NOTES-v0.2.0.md](docs/RELEASE-NOTES-v0.2.0.md) · [README.en.md](README.en.md) · [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) · [docs/MIGRATION.md](docs/MIGRATION.md) · [docs/DEPENDENCIES.md](docs/DEPENDENCIES.md) · [CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md)

---

## 开源协议与致谢

本项目沿用与上游 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) 一致的 **[MIT License](LICENSE)**（`Copyright (c) 2020 Quan guanyu`），第三方文件与字体资产说明详见 **[NOTICE](NOTICE)**。衷心感谢 `ofdrw/ofdrw` 作者及全体贡献者！
