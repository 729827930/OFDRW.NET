<div align="center">

# OFDRW.NET

**面向现代 .NET 生态的纯托管国产版式文档 OFD（GB/T 33190-2016）与电子病历 OFD-H（GB/T 48666—2026）开发套件**

零第三方运行时依赖 · 跨平台 · 多框架支持 · 国密签章与加密 · 开箱即用

[![CI](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml/badge.svg)](https://github.com/ofdrw-net/OFDRW.NET/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet&logoColor=white)
![Dependencies](https://img.shields.io/badge/Dependencies-Zero-2EA44F)
![Standard](https://img.shields.io/badge/Standard-GB%2FT%2033190%20%7C%2048666-0969DA)
![License](https://img.shields.io/badge/License-MIT-blue)
![Upstream](https://img.shields.io/badge/Based%20on-ofdrw%2Fofdrw-orange)

**简体中文** | [English](README.en.md)

[项目缘起](#项目缘起与致敬) · [核心亮点](#核心亮点) · [功能对比](#与原版-java-ofdrw-功能对比) · [快速开始](#30-秒快速开始) · [调用文档](docs/USAGE.md) · [模块架构](#模块架构) · [路线图](#维护路线图) · [参与贡献](CONTRIBUTING.md) · [开源协议](#开源协议与致谢)

</div>

---

## 项目缘起与致敬

在 Java 生态中，[**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) 为国产版式文档 **OFD（GB/T 33190-2016）** 的读写、转换与电子签章提供了一套广受好评的开源参考实现。然而在 .NET 生态里，开发者长期缺乏一个无需 JVM 桥接、无庞杂第三方原生依赖的纯托管 OFD 解决方案。

**OFDRW.NET** 正是在此背景下诞生的开源项目：我们以 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw)（固定上游基线 [`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`](https://github.com/ofdrw/ofdrw/tree/cfff87a210109080fbdf2bdf4025da5c3a70d3a3)，Maven `2.5.0`）为设计蓝本，对其核心模型、格式转换、字体轮廓、排版渲染、国密原语、电子签章与归档校验进行了**独立的纯 C# / .NET 重写与增量移植**，并在原版基础上新增了面向 .NET 开发者的统一门面 SDK **`Ofdrw.Net`（`OfdToolkit`）**。

> **开源传承声明**：本项目完整沿用上游 [ofdrw/ofdrw](https://github.com/ofdrw/ofdrw) 的 **MIT License**（保留原著作权声明 `Copyright (c) 2020 Quan guanyu`），并对局部适配的第三方文件（如 `TrueTypeCollection` 的 Apache-2.0 头与 FontBox 溯源）及测试字体资产保留独立说明，详见 [LICENSE](LICENSE)、[NOTICE](NOTICE) 与 [docs/DEPENDENCIES.md](docs/DEPENDENCIES.md)。

---

## 核心亮点

| 特性 | 说明 |
| --- | --- |
| **零运行时依赖** | 完全基于 .NET 基础类库（BCL）纯托管实现，无需安装 Java/JDK、AWT、PDFBox、SkiaSharp、ImageSharp 或 BouncyCastle，Docker 部署干净轻量 |
| **现代多框架覆盖** | 全部 16 个库项目默认编译 `net8.0;net10.0`，无缝支持 **.NET 8 / 9 / 10 / 11**（Windows / Linux / macOS） |
| **一站式高层门面** | 通过 `Ofdrw.Net` 中的 `OfdToolkit` 静态门面，几行代码即可完成读/写/搜/转/合/签/加密/归档全流程 |
| **PDF → OFD 字体与字重保真** | 内置纯托管 PDF 解析引擎，支持内嵌 `/FontFile2` 提取、GBK 字体名解码、按需剥离 Windows 宋体（`simsun.ttc`）屏幕点阵表、`PdfFontResolver` 多字体自动匹配、标准 `Weight`/`Italic` 保真与**跨页图片 SHA-256 去重复用** |
| **电子病历 OFD-H（GB/T 48666—2026）** | 内置 `Ofdrw.Medical` 模块，覆盖三层资源规范化（`PublicRes`/`DocumentRes`/`PageRes`）、双层扫描 OCR、UTF-8 XML/JSON 机读段、ZIP 线性化、SM2/SES 签章 + 时间戳（默认 `yyyyMMddHHmmss` 兼容 WPS/数科/福昕）、签后加注与检索/`ContinueSign`、患者维度组合脱敏、`Versions`/`DocInfo_N`/`OFDEntries.xml` 及 20 项条款合规校验 |
| **安全与防 DoS 加固** | SM2 蒙哥马利阶梯常量时间标量乘、SM4 PKCS#7 与 C3/摘要常量时间校验、`ZeroMemory` 私钥内存清零；ZIP/XML/图像/字体全链路实施严格预算限额，不静默吞错 |

---

## 与原版 Java `ofdrw` 功能对比

我们坚持**透明、诚实、可验证**的维护原则。下表逐项列出相对上游 Java `ofdrw` 的实现状态、已具备能力以及尚未实现或有意收窄的边界：

> 图例：`✅ 已实现` 完整可用 · `🟡 有界实现` 覆盖主流子集，边缘复杂特性显式拒绝 · `⬜ 暂未支持`

| 功能领域 | 对应上游模块 | 状态 | 已实现能力 | 与原版差异 / 尚未实现边界 |
| --- | --- | :---: | --- | --- |
| **核心模型与 XML** | `ofdrw-core` | ✅ | 文档/页面/资源/图层/`PageBlock`/`Composite`/路径/文字/图片/画笔/色彩空间、书签/大纲/内部跳转（`Fit`/`XYZ`/`FitH`/`FitV`/`FitR`/对象链接）、权限、初始视图、元数据、批注、附件、`TextObject` 的 `Weight`/`Italic`、Gouraud 扩展模型 | 采用**不可变快照 + Builder** 模式，未复制 Java `dom4j` 可变 DOM API；外部可执行动作/JS/复杂表单拒绝执行 |
| **容器打包（ZIP）** | `ofdrw-pkg` | 🟡 | 确定性 ZIP 读写、路径穿越防护、大小写敏感查找、传统 GBK 文件名兼容、实时 XML 缓存、`OfdDir`/`DocDir`/`PageDir`/`SignsDir` 门面 | 基于有界内存容器实现，暂未支持多 GB 级流式磁盘 ZIP / ZIP64 虚拟容器 |
| **字体与轮廓引擎** | `ofdrw-font` | 🟡 | SFNT/TTF/OTF 指标与无提示 `glyf`/`CFF1` 轮廓、TTC/OTC 集合提取、**按需剥离点阵表（`EBDT`/`EBLC`/`EBSC`）支持 `simsun.ttc`**、WOFF 1.0 解码、TTF/CFF 子集化与自动子集嵌入、`cmap` 4/6/12/13/14、简单 `ccmp`/`liga`/`kern`/GSUB2 整形 | 暂不支持可变字体（`fvar`）、CFF2、SVG/彩色位图字形（`CBDT`/`CBLC`/`sbix`/`COLR` 渲染）、阿拉伯语/印度语系复杂脚本与完整 HarfBuzz 整形 |
| **图像编解码** | `ofdrw-imaging` | 🟡 | 纯托管 PNG（1/2/4/8 位、灰度/索引/RGBA/Adam7/ICC）、JPEG、BMP（1/4/8 索引、24/32、RLE4/RLE8、Bitfields）、单帧 GIF87a/89a、TIFF（无压缩/PackBits/LZW/Deflate/Gray16/GrayAlpha8/分平面/Orientation 1..8） | 暂不支持动态 GIF、WebP、JPEG2000、16 位 PNG/APNG、CMYK/复杂多页 TIFF |
| **矢量绘制与光栅化** | `ofdrw-graphics` | ✅ | `S`/`M`/`L`/`Q`/`B`/`A`/`C` 路径、端帽/连接/虚线、Even-Odd/NonZero 填充、轴向/径向渐变、平铺 Pattern、裁剪、透明度、`VectorCanvas`、`PageRasterizer` | 纯托管 CPU 绘制（无 GPU/Skia 依赖）；极少数严格零容差像素对比存在亚像素差异，详见 [docs/VISUAL-STATUS.md](docs/VISUAL-STATUS.md) |
| **读取与检索** | `ofdrw-reader` | ✅ | 多文档/模板/嵌套 `PageBlock` 文本提取与遍历、矩形区域源文字、多关键词坐标（支持跨 `TextCode` 的 `CrossTextCode`）、版本历史 `OfdVersionReader`、印章摘要 `OfdSealReader` | 坐标基于源基线与字形度量，非 OCR/可见像素包围盒；未模拟任意命名空间前缀的 Java XPath 查询 |
| **固定坐标写入** | `ofdrw-writer` | ✅ | `FixedDocumentBuilder`、`FixedPageBuilder`、`AddStyledText`（`Weight`/`Italic`/描边填充）、模板、Composite、附件、导航、自动 TTF 子集化 | 与原版定位一致：固定写入层不自动换行（自动排版请使用 `Ofdrw.Layout`） |
| **流式自动排版** | `ofdrw-layout` | 🟡 | `FlowDocument` 自动分页、页眉页脚与页码、段落框（边距/背景/边框/孤寡行）、富文本 Span/下划线/不可拆片段/占位符、自动表格（图文单元格、`ColumnSpan`/`RowSpan`、多行重复表头、超高行拆分）、简单整形换行 | 暂不支持两端对齐（Justify）、自动连字符、BiDi 双向排版、自动竖排与 CSS 样式引擎 |
| **国密密码原语** | `ofdrw-gm` | ✅ | 零内部依赖的纯托管 SM2（签名/验签/加解密/密钥交换、常量时间标量乘）、SM3、SM4（ECB/CBC、常量时间 PKCS#7 校验）、DER/ASN.1、X.509 解析、私钥清零 | 软件纯托管实现，不替代商用密码产品合规认证或硬件加密卡 |
| **文档加密与解密** | `ofdrw-crypto` | ✅ | GM/T 0099-2020 口令（1.1.1）与 SM2 证书（1.1.2）加解密、KCV 校验、分片随机 IV、混合多接收者、Java `ofdrw` 互操作选项 | 暂未内置供应商专有密码设备 SDK（可通过接口自行扩展） |
| **电子签章与验签** | `ofdrw-sign` | ✅ | GB/T 35275 SignedData、GM/T 0031 SES v1/v4/v5 构造与验签、PKCS#12（SM3/PBMAC1/RC2-CBC）、PEM、外部 HSM/UKey 回调、续签 `ContinueSign`、骑缝章/关键词盖章、离线证书信任链、纯 BCL RSA/ECDSA 验签、RFC 3161/GM/T 0033 时间戳、矢量 SVG/OFD 印章渲染 | 无内置厂商私有 UKey/HSM 驱动与在线 OCSP/CRL 网络拉取（推荐通过外部签名回调对接硬件密码设备） |
| **归档预检与修复** | `ofdrw-archive` | ✅ | OFD-A 24 项规则预检（`OfdArchivePreflight`）、普通与严格规范化修复 `OfdAStrict`（元数据/权限/动作/音视频/附件/资源迁移/批注/`PageBlock` 展平/图片转 PNG/TTF 子集化/孤儿清理） | 按公开规则集执行结构修复，不等同于权威机构 OFD-A 认证；默认拒绝修改已签章包 |
| **文档编辑工具** | `ofdrw-tool` | ✅ | 合并、提取、删除、旋转、纸幅适配、水印与页面叠加、附件与元数据编辑、文档导航 | 为保护数字摘要完整性，默认拒绝修改已签章文档 |
| **格式互转引擎** | `ofdrw-converter` | 🟡 | **OFD →** PDF（含可选内嵌 TrueType 可搜索）、PNG/JPEG/BMP、SVG（轮廓或可选 `<text>`）、HTML、纯文本；**→ OFD：** 图片、纯文本、**PDF → OFD**（多过滤器、CCITT G3/G4、标准加密解密、裁剪/透明/色彩空间、内联图、`GBK-EUC-H`、内嵌 `/FontFile2` 提取、GBK 字体名解码、`PdfFontResolver` 多字体与 `Weight`/`Italic` 保真、`2 Tr` 伪粗体） | PDF → OFD 为纯托管有界引擎（无 PDFBox）：暂不支持 Type3 字体、XFA 表单、Mesh 渐变、复杂软蒙版/混合模式、旋转/倾斜文字矩阵与任意重度损坏 PDF |
| **统一门面 SDK** | `.NET` 新增 | ✅ | `Ofdrw.Net`（`OfdToolkit`、`OfdFontLoader`、`OfdStampPosition`、`OfdrwVersion`） | 在上游基础上新增的 .NET 风格一站式门面与聚合 NuGet 包 |
| **电子病历 OFD-H** | `.NET` 新增 | ✅ | `Ofdrw.Medical`（`GB/T 48666—2026`：`OfdHPackager`、`OfdHValidator`、三层资源分层 `PublicRes`/`DocumentRes`/`PageRes`、双层扫描病历 OCR、UTF-8 XML/JSON 机读段、ZIP 线性化、签后加注与检索/`ContinueSign`、患者维度组合与脱敏、SES 时间戳与多媒体链接、内外附件、`Versions`/`DocInfo_N`/`OFDEntries.xml`、20 项条款只读校验） | 基于公开标准条款实现；不等同于权威机构认证，暂不内置在线 OCSP/CRL 与厂商私有 UKey 驱动 |

<details>
<summary><b>展开查看当前已验证范围与诚实边界</b></summary>

- **已在本机实测通过**：
  - Windows `.NET 10.0.16` 与 `.NET 8.0.34` 全量测试：**`2,205 / 2,205` 通过**（`0` 警告 / `0` 错误）
  - OpenSSL 4.1.0 国密原语交叉校验：**`4 / 4` 通过**
  - `scripts/pack-local.ps1` 全套 16 个 NuGet 包打包与 `ConsumerSmokeTest` 离线端到端冒烟：**通过**
  - 真实复杂业务 PDF（含未内嵌字体的 GBK 宋体报表与扫描件）批量转换：字体匹配、`Weight="700"` 粗细保真与宽度度量零截断验证通过
  - **真实医院电子病历 OFD-H 验收**：《长期医嘱单》（1 页，327.5 KB）与《临时医嘱单》（6 页，跨页图片去重后从 1,199.4 KB 降至 **702.8 KB / -41.7%**）在 SES v4 + 可信时间戳 + 三层资源 + 签后加注就绪 + `OFDEntries.xml` 配置下均达到 **`18 Pass / 0 Warning / 0 Fail`**（2 项非双层/单版本 `NotApplicable`），并经 WPS 实测正常打开与验签识别（默认 `SignatureDateTime` 为 14 位 `yyyyMMddHHmmss` 兼容格式）
- **OFD-H（GB/T 48666—2026）诚实边界**：
  - **§9.2 客户端阅读器 UI**（打开 `OFD-H` 自动禁用编辑、弹窗提示违规项、拉起外部附件）属于桌面/Web 阅读软件前端范畴，不在纯 SDK 库内（底层渲染、验签与 20 项校验引擎已完备）
  - **超大流式 ZIP64 与专业医学转码**：当前采用确定性有界内存 Classic ZIP，数百 MB 以上超大影像/视频建议按 §7.4.c 走外部附件；已支持 GIF→PNG 与 `OfdHDicomImageInfo` 诊疗溯源字段，不内置 DICOM 像素解码或 FFmpeg 音视频转码
  - **商密资质与第三方认证（§8.a / §9.2.e）**：生产环境需接入经国家密码主管部门认可的商用密码设备/权威 CA 证书与 TSA 服务（SDK 已提供 `OfdExternalSm2SignContainerOptions` 与 `TimestampTokenProvider` 标准回调），如需权威测评报告请将业务系统送检
- **尚未重跑 / 历史保留**：
  - 当前验证机未安装 Java 21 / Linux Poppler / RSVG / Cairo / HarfBuzz 工具链，最新提交尚未重跑完整的跨实现视觉对照矩阵；历史严格零容差像素比对记录详见 [docs/VISUAL-STATUS.md](docs/VISUAL-STATUS.md) 与 [docs/inventory/migration-status.json](docs/inventory/migration-status.json)。

</details>

---

## 30 秒快速开始

### 安装引用

```xml
<!-- 方式 A：直接引用聚合入口项目（推荐） -->
<ProjectReference Include="path\to\OFDRW.NET\src\Ofdrw.Net\Ofdrw.Net.csproj" />

<!-- 方式 B：引用本地打包或私有源的 NuGet 包 -->
<PackageReference Include="Ofdrw.Net" Version="0.1.0" />
```

### 代码示例

```csharp
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Net;

// 1. 读取文本与关键词毫米坐标
string text = OfdToolkit.ReadText("sample.ofd");
var hits = OfdToolkit.FindKeywordPositions("sample.ofd", ["合计", "金额"]);

// 2. 导出 PDF / PNG / SVG / HTML
OfdToolkit.ToPdf("sample.ofd", "sample.pdf", new OfdPdfOptions(FlattenSignatures: true));
OfdToolkit.ToPngFiles("sample.ofd", "out_png", new OfdImageOptions(Dpi: 150));

// 3. PDF → OFD（自动匹配宋体/黑体/楷体等字体并保留粗体/斜体字重）
byte[] fallback = SfntFontCollection.Load(File.ReadAllBytes(@"C:\Windows\Fonts\simsun.ttc"))
    .ExtractFace(index: 0, stripBitmapTables: true);

OfdToolkit.FromPdf(
    inputPdfPath: "report.pdf",
    outputOfdPath: "report.ofd",
    fallbackFontBytes: fallback,
    fontResolver: PdfFontResolver.FromSystemFonts());

// 4. PDF → OFD-H（GB/T 48666—2026）与 20 项条款合规校验
using Ofdrw.Medical;
var meta = new OfdHMetadata("P-001", "张医生", DateOnly.FromDateTime(DateTime.Now), ["医嘱", "OFD-H"], "临时医嘱单");
byte[] ofdH = OfdToolkit.FromPdfToOfdHBytes(File.ReadAllBytes("orders.pdf"), fallback, new OfdHPackageOptions(meta)
{
    EnablePostSignAnnotations = true,
    IncludeEntryManifest = true
}, PdfFontResolver.FromSystemFonts());
OfdHValidationReport report = OfdToolkit.ValidateOfdH(ofdH);
Console.WriteLine($"OFD-H Passed={report.AllRequiredPassed} ({report.Clauses.Count} clauses)");
```

> **完整教程**：字体准备、流式排版、水印、SM2/SES 签章、骑缝章、时间戳、GM/T 0099 加解密、OFD-A 归档修复及 Linux/Docker 部署指南，请阅读 **[docs/USAGE.md](docs/USAGE.md)**。

---

## 模块架构

解决方案由 **16 个独立的 `src/` 项目**组成（全部目标框架 `net8.0;net10.0`），既可以通过 `Ofdrw.Net` 一键引入，也可以按需单独引用：

<details>
<summary><b>展开查看全部 16 个项目清单与依赖职责</b></summary>

| 项目 | C# 文件数 | 职责定位 |
| --- | ---: | --- |
| **`Ofdrw.Net`** | 11 | **推荐入口**：统一聚合包与高层门面（`OfdToolkit`、`OfdFontLoader`、`OfdStampPosition`） |
| `Ofdrw.Core` | 54 | GB/T 33190 核心模型（页面/资源/图形/导航/批注/权限/扩展）与安全 XML |
| `Ofdrw.Packaging` | 23 | 确定性 ZIP 容器、路径安全、GBK 条目名、实时 XML 缓存、`OfdDir` 门面 |
| `Ofdrw.Font` | 20 | SFNT/TTC/WOFF 读取、点阵表按需剥离、TTF/CFF 子集化、轮廓与简单整形 |
| `Ofdrw.Imaging` | 26 | 纯托管 PNG / JPEG / BMP / GIF / TIFF 解码与编码 |
| `Ofdrw.Graphics` | 14 | 矢量路径、画笔、渐变、Pattern、`VectorCanvas`、`PageRasterizer` |
| `Ofdrw.Reader` | 36 | 文档读取、文本与关键词检索、模板/资源作用域解析、版本历史 |
| `Ofdrw.Writer` | 11 | 固定坐标写入、嵌入字体与自动子集化、`AddStyledText`、附件与导航 |
| `Ofdrw.Layout` | 22 | `FlowDocument` 流式自动排版、分页、页眉页脚、富文本段落与自动表格 |
| `Ofdrw.Gm` | 25 | **零内部依赖**纯托管国密原语（SM2/SM3/SM4、ASN.1/DER、X.509） |
| `Ofdrw.Crypto` | 12 | GM/T 0099-2020 口令与 SM2 证书文档加解密 |
| `Ofdrw.Sign` | 9 | GB/T 35275 SignedData、GM/T 0031 SES v1/v4/v5、PKCS#12/PEM、时间戳、印章读取 |
| `Ofdrw.Archive` | 10 | OFD-A 24 项规则预检与普通 / `OfdAStrict` 规范化修复 |
| `Ofdrw.Tool` | 33 | 合并、提取、删除、旋转、适配、水印与自定义页面叠加 |
| `Ofdrw.Converter` | 37 | OFD ↔ PDF / PNG / JPEG / BMP / SVG / HTML / Text / 图片互转引擎 |
| `Ofdrw.Medical` | 3 | **GB/T 48666—2026（OFD-H）** 电子病历打包、三层资源规范化、签后加注/检索、组合脱敏、时间戳/多媒体链接、`Versions`/`DocInfo_N`/`OFDEntries.xml` 与 20 项条款合规校验 |

</details>

---

## 构建、测试与本地打包

```powershell
# 编译全解决方案（net8.0 + net10.0）
dotnet build OFDRW.NET.sln -c Release

# 运行独立测试套件（注意：入口为 exe，不是 dotnet test）
dotnet run --project tests/Ofdrw.Tests -f net10.0 -c Release -- artifacts/test-results-net10.xml
dotnet run --project tests/Ofdrw.Tests -f net8.0 -c Release -- artifacts/test-results-net8.xml

# 打包全套 16 个本地 NuGet 包（输出至 artifacts/nuget/）
powershell -ExecutionPolicy Bypass -File scripts/pack-local.ps1

# 运行独立消费端冒烟测试
dotnet run --project samples/ConsumerSmokeTest/ConsumerSmokeTest.csproj -c Release -f net10.0

# （可选）OpenSSL 国密交叉校验（需本机安装支持 SM2/SM3/SM4 的 OpenSSL）
powershell -ExecutionPolicy Bypass -File scripts/verify-openssl-interop.ps1
```

Linux / macOS 或隔离环境请先参考 [scripts/dev-env.sh](scripts/dev-env.sh) 配置离线 `.NET CLI` 环境变量。

---

## 维护路线图

- [x] `net8.0;net10.0` 双框架纯托管核心与 `Ofdrw.Net` 统一门面
- [x] 国密原语独立拆分（`Ofdrw.Gm` / `Ofdrw.Crypto` / `Ofdrw.Sign` / `Ofdrw.Archive` / `Ofdrw.Tool`）及常量时间抗侧信道加固
- [x] PDF → OFD 多字体自动匹配（`PdfFontResolver`）、内嵌 `/FontFile2` 提取、Windows 宋体 `simsun.ttc` 点阵表按需剥离与 `Weight`/`Italic` 保真
- [x] **GB/T 48666—2026（OFD-H）** 电子病历完整 SDK（`Ofdrw.Medical`）：三层资源分层、跨页图片去重、双层扫描 OCR、机读段、线性化、签后加注/`ContinueSign`、患者维度组合脱敏、SES 时间戳、多媒体链接、`Versions`/`DocInfo_N`/`OFDEntries.xml` 与 20 项条款校验
- [x] 开源说明、功能对比、调用文档、贡献指南与双框架 CI 就绪
- [ ] 发布首个正式版本至 **NuGet.org**（`Ofdrw.Net` 及子模块）
- [ ] 在 Linux CI 中接入跨实现回归验证（Poppler / Cairo / HarfBuzz / 参考 Java `ofdrw`）
- [ ] 持续扩展 PDF → OFD 复杂特性支持（更多字体编码、复杂渐变与软蒙版）与流式大文件 ZIP 读写

---

## 文档索引

| 文档 | 内容 |
| --- | --- |
| **[docs/USAGE.md](docs/USAGE.md)** | 完整 SDK 调用说明文档（推荐新手首选） |
| [README.en.md](README.en.md) | English README |
| [docs/RELEASE-NOTES-v0.2.0.md](docs/RELEASE-NOTES-v0.2.0.md) | `v0.2.0` GitHub Release 发布说明草稿（OFD-H / GB/T 48666—2026） |
| [docs/RELEASE-NOTES-v0.1.0.md](docs/RELEASE-NOTES-v0.1.0.md) | `v0.1.0` GitHub Release 发布说明草稿 |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | 架构设计与模块分层 |
| [docs/MIGRATION.md](docs/MIGRATION.md) | 上游 Java `ofdrw` 迁移映射与差异说明 |
| [docs/inventory/migration-status.json](docs/inventory/migration-status.json) | 机器可读的模块与文件级迁移清单 |
| [docs/DEPENDENCIES.md](docs/DEPENDENCIES.md) | 依赖与第三方许可证审计 |
| [docs/VISUAL-STATUS.md](docs/VISUAL-STATUS.md) | 跨后端严格像素比对历史状态 |
| [CONTRIBUTING.md](CONTRIBUTING.md) | 参与贡献指南 |
| [SECURITY.md](SECURITY.md) | 安全策略与漏洞反馈 |

---

## 开源协议与致谢

- 本项目遵循与上游 Java `ofdrw/ofdrw` 一致的 **[MIT License](LICENSE)**（`Copyright (c) 2020 Quan guanyu`），可自由用于商业与非商业项目，保留版权与许可声明即可。
- 局部适配文件的独立许可说明与测试字体资产溯源请查阅 **[NOTICE](NOTICE)**。使用者在生产环境中嵌入或随软件分发系统字体或第三方字体时，需自行确认相应字体授权。
- 特别致谢 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) 作者及全体贡献者为国产 OFD 开源生态打下的坚实基础。
- 欢迎通过 Issue 反馈问题与真实样张，或提交 Pull Request 共同完善 .NET OFD 生态！
