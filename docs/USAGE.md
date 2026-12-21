# OFDRW.NET 调用说明文档

本文档面向直接在 .NET 项目中集成 `OFDRW.NET` 的开发者，涵盖引用安装、字体准备、读取检索、PDF/图片/文本互转、固定与流式创建、合并水印、国密 SM2/SES 签章、GM/T 0099 加解密、OFD-A 归档修复以及生产部署注意事项。

---

## 目录

1. [环境要求与引用方式](#1-环境要求与引用方式)
2. [字体加载与中文字体准备](#2-字体加载与中文字体准备)
3. [读取文本、元数据、关键词坐标与附件](#3-读取文本元数据关键词坐标与附件)
4. [PDF 转 OFD（含多字体匹配与字重保真）](#4-pdf-转-ofd含多字体匹配与字重保真)
5. [图片 / 纯文本 / 固定坐标 / 流式排版创建 OFD](#5-图片--纯文本--固定坐标--流式排版创建-ofd)
6. [OFD 导出为 PDF / 图片 / SVG / HTML](#6-ofd-导出为-pdf--图片--svg--html)
7. [合并、提取、删除、旋转、水印与叠加](#7-合并提取删除旋转水印与叠加)
8. [国密 SM2 / SES 电子签章、验签与时间戳](#8-国密-sm2--ses-电子签章验签与时间戳)
9. [OFD 加密与解密（GM/T 0099-2020）](#9-ofd-加密与解密gmt-0099-2020)
10. [OFD-A 归档预检与规范化修复](#10-ofd-a-归档预检与规范化修复)
11. [OFD-H 电子病历版式文档（GB/T 48666—2026）](#11-ofd-h-电子病历版式文档gbt-486662026)
12. [生产部署与常见问题](#12-生产部署与常见问题)

---

## 1. 环境要求与引用方式

- **目标框架**：`net8.0;net10.0`（支持 **.NET 8 / 9 / 10 / 11**；旧版 `.NET Core 2.2` / `.NET Framework` 不支持）。
- **外部运行时依赖**：**零**（纯 .NET BCL）。

### 方式 A：项目源码引用（推荐）

```xml
<ItemGroup>
  <ProjectReference Include="path\to\OFDRW.NET\src\Ofdrw.Net\Ofdrw.Net.csproj" />
</ItemGroup>
```

### 方式 B：本地 NuGet 包引用

1. 在仓库根目录执行：
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/pack-local.ps1
   ```
   全套 16 个 `.nupkg` 会输出到 `artifacts/nuget/`。
2. 在你的业务项目根目录 `NuGet.Config` 中加入本地包源（或复制到公司私有 NuGet 源），然后引用：
   ```xml
   <ItemGroup>
     <PackageReference Include="Ofdrw.Net" Version="0.2.0" />
   </ItemGroup>
   ```

### 方式 C：按需引用子模块

如果只需轻量功能，也可单独引用：
- 仅纯托管国密算法（SM2/SM3/SM4/ASN.1/X.509）：`Ofdrw.Gm`（零其他 `Ofdrw.*` 依赖）
- 仅读取/检索：`Ofdrw.Reader`
- 仅 PDF/图片/SVG/HTML 转换：`Ofdrw.Converter`
- 仅归档预检与修复：`Ofdrw.Archive`
- 仅电子病历 OFD-H（GB/T 48666—2026）：`Ofdrw.Medical`

---

## 2. 字体加载与中文字体准备

OFD 版式文档建议嵌入合法授权的 TrueType/OpenType（`.ttf` / `.otf`）字体以保证跨平台显示一致。

```csharp
using Ofdrw.Font;
using Ofdrw.Net;

// 1. 加载独立 .ttf / .otf / .woff（WOFF 1.0 会自动解码）
OfdFontAsset regular = OfdFontLoader.FromFile("NotoSansSC-Regular.ttf");

// 2. 从无点阵表的 .ttc / .otc 提取指定字面（faceIndex 从 0 开始）
OfdFontAsset face0 = OfdFontLoader.FromCollectionFile(@"C:\Windows\Fonts\msyh.ttc", faceIndex: 0);

// 3. 提取含小字号屏幕点阵表（EBDT/EBLC/EBSC）的 Windows 宋体 simsun.ttc
byte[] simsunRaw = File.ReadAllBytes(@"C:\Windows\Fonts\simsun.ttc");
byte[] simsunTtf = SfntFontCollection.Load(simsunRaw).ExtractFace(index: 0, stripBitmapTables: true);
// 说明：index=0 为「宋体 (SimSun)」，index=1 为「新宋体 (NSimSun)」
// 对独立 TTF 若包含可选点阵表，也可调用：
byte[] cleaned = SfntFontCollection.StripOptionalBitmapTables(simsunTtf);
```

> **提示**：`SfntFontCollection.ExtractFace(index)` 默认仍严格拒绝点阵/可变字体表；只有显式传入 `stripBitmapTables: true` 且存在完整 `glyf`/`CFF ` 矢量轮廓时，才会剥离可选的 `EBDT`/`EBLC`/`EBSC` 表。

---

## 3. 读取文本、元数据、关键词坐标与附件

```csharp
using Ofdrw.Net;
using Ofdrw.Reader;

// 1. 读取全部文本（支持 byte[] / Stream / 文件路径）
string fullText = OfdToolkit.ReadText("invoice.ofd", includeTemplates: true);

// 2. 按页读取文本与总页数
IReadOnlyList<string> pageTexts = OfdToolkit.ReadPageTexts("invoice.ofd");
int pageCount = OfdToolkit.GetPageCount("invoice.ofd");

// 3. 读取文档元数据
var info = OfdToolkit.GetDocumentInfo("invoice.ofd");
Console.WriteLine($"标题={info.Title}, 创建者={info.Creator}");

// 4. 关键词坐标检索（单位：毫米 mm，默认启用跨 TextCode 拼接 CrossTextCode=true）
var hits = OfdToolkit.FindKeywordPositions("invoice.ofd", ["合计", "金额"], includeTemplates: true);
foreach (var hit in hits)
{
    Console.WriteLine($"P{hit.PageNumber} {hit.Keyword}: ({hit.Box.X:F2}, {hit.Box.Y:F2}, {hit.Box.Width:F2}x{hit.Box.Height:F2}) mm");
}

// 5. 提取附件
var attachments = OfdToolkit.ExtractAttachments("invoice.ofd");
foreach (var att in attachments)
{
    if (att.Bytes is not null)
        File.WriteAllBytes(att.Name, att.Bytes);
}
```

### 进阶：按区域读取文本 / 查看版本历史 / 摘要印章信息

```csharp
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

byte[] bytes = File.ReadAllBytes("doc.ofd");
using var reader = OfdReader.Open(new MemoryStream(bytes, writable: false));

// 按矩形区域（mm）读取源基线文字
var regionHits = reader.GetPageTextInRegion(pageNumber: 1, new Box(0, 0, 210, 80));

// 读取 DocVersion 版本历史
var versions = OfdVersionReader.ListVersions(reader);

// 查看包内 SES v4 印章摘要（非密码学验签）
var seals = OfdSealReader.ReadSeals(bytes);
```

---

## 4. PDF 转 OFD（含多字体匹配与字重保真）

### 4.1 推荐用法：多字体自动匹配 + 保留粗体/斜体

```csharp
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Net;

// 准备兜底字体（当 PDF 既无内嵌字体、系统也未命中别名时使用）
byte[] fallback = SfntFontCollection.Load(File.ReadAllBytes(@"C:\Windows\Fonts\simsun.ttc"))
    .ExtractFace(0, stripBitmapTables: true);

// 方式 1：自动扫描系统字体目录（Windows Fonts / Linux /usr/share/fonts）
var systemResolver = PdfFontResolver.FromSystemFonts();

OfdToolkit.FromPdf(
    inputPdfPath: "report.pdf",
    outputOfdPath: "report.ofd",
    fallbackFontBytes: fallback,
    fontResolver: systemResolver,
    includeGraphics: true,
    includeImages: true,
    overwrite: true,
    password: null); // 若为加密 PDF，传入打开口令

// 方式 2：指定自定义字体目录（推荐用于 Linux / Docker 部署）
var dirResolver = PdfFontResolver.FromDirectory("/app/fonts");
byte[] ofdBytes = OfdToolkit.FromPdfToBytes(File.ReadAllBytes("report.pdf"), fallback, dirResolver);
```

`PdfFontResolver` 内置常见中英文别名匹配（自动处理 GBK 转义的 `/#CB#CE#CC#E5` 等字体名及 `,Bold`/`-Bold`/`Italic` 后缀）：
- `宋体` / `SimSun` / `STSong` / `新宋体` / `NSimSun`
- `黑体` / `SimHei` / `STHeiti`
- `楷体` / `KaiTi` / `STKaiti`
- `仿宋` / `FangSong` / `STFangsong`
- `微软雅黑` / `Microsoft YaHei`（粗体优先 `msyhbd.ttc`）
- `等线` / `DengXian`（粗体优先 `Dengb.ttf`）
- `Arial` / `Helvetica`、`Times New Roman`、`Courier New`

### 4.2 进阶控制：`PdfOfdConverter.Convert` 与 `PdfOfdConversionOptions`

```csharp
using Ofdrw.Converter;

var options = new PdfOfdConversionOptions(IncludeGraphics: true, IncludeImages: true)
{
    AllowClipOperators = true,
    OmitUnusedFont = true,         // 纯扫描件 PDF 不写入多余空字体（大幅减小体积）
    AutoSubsetFont = true,         // 自动子集化嵌入的 TTF 字体
    PreferEmbeddedPdfFonts = true, // 优先提取原 PDF 的 /FontFile2 内嵌字体
    FontResolver = PdfFontResolver.FromSystemFonts(),
    SynthesizeBoldStroke = false,  // 默认 false：只输出标准 Weight="700"，避免 WPS 等阅读器双重加粗
    SyntheticBoldStrokeRatio = 0.012, // 仅当显式开启 SynthesizeBoldStroke 或 PDF 使用 2 Tr 时生效
    InputLimits = new PdfInputLimits
    {
        AllowXRefStreams = true,
        AllowCropBoxAndRotate = true,
        AllowStandardEncryption = true,
        AllowOffsetStartXRef = true,
        Password = null
    }
};

var result = PdfOfdConverter.Convert(File.ReadAllBytes("report.pdf"), fallback, options);
result.Package.Write("report.ofd", overwrite: true);
```

> **提示**：对于只有 `宋体` 常规字库的 PDF（例如报表工具导出的 `/#CB#CE#CC#E5,Bold`），默认 `SynthesizeBoldStroke = false` 会输出标准 `<ofd:TextObject Weight="700">` 纯填充，在 WPS 等 OFD 阅读器中效果最接近原 PDF。若你的目标阅读器完全忽略 `Weight` 属性，可将 `SynthesizeBoldStroke = true` 按需开启。

### 4.2.1 宽容恢复模式（畸形 xref / AcroForm / Type3 / 软遮罩与混合模式诊断）

```csharp
using Ofdrw.Converter;
using Ofdrw.Net;

var lenient = PdfOfdConversionOptions.CreateLenient(
    includeGraphics: true,
    includeImages: true,
    password: null);

var result = OfdToolkit.ConvertPdf(File.ReadAllBytes("legacy_form.pdf"), fallback, lenient);
foreach (var diag in result.Diagnostics)
    Console.WriteLine($"[PDF 诊断] {diag}");

File.WriteAllBytes("legacy_form.ofd", result.Package.ToBytes());
```

> 默认 `new PdfOfdConversionOptions()` 保持严格模式（拒绝损坏 xref、跳过 AcroForm 表单域、拒绝 Type3 字体与非 Normal 混合模式）。显式使用 `CreateLenient` 可按需开启 `InputLimits.LenientRecovery`、`FlattenAcroFormFields`、`AllowType3Fonts` 与 `AllowSoftMaskAndBlendDegradation`。

### 4.3 自定义字体映射回调

```csharp
Func<PdfFontReference, PdfResolvedFont?> customResolver = fontRef =>
{
    if (fontRef.FamilyName.Contains("黑体", StringComparison.Ordinal))
        return new PdfResolvedFont(File.ReadAllBytes("fonts/simhei.ttf"), "黑体", "SimHei");
    return null; // 返回 null 时回退到 fallbackFontBytes
};
```

---

## 5. 图片 / 纯文本 / 固定坐标 / 流式排版创建 OFD

### 5.1 多图转 OFD / 纯文本转 OFD

```csharp
using Ofdrw.Net;

// 支持 PNG / JPEG / BMP / GIF / TIFF（亦支持纯托管解码 JP2 / J2K / JB2）
OfdToolkit.FromImages(["scan1.png", "scan2.jpg"], "scans.ofd");

// 纯文本自动分页
var font = OfdFontLoader.FromFile("NotoSansSC-Regular.ttf");
OfdToolkit.FromText("你好，OFDRW.NET！\n第二行内容", font.Bytes, "hello.ofd", title: "示例文档", fontSizeMm: 3.8);
```

### 5.2 固定坐标精准写入（`FixedDocumentBuilder`）

```csharp
using Ofdrw.Core;
using Ofdrw.Writer;

var doc = new FixedDocumentBuilder(
    new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "固定坐标示例"),
    Box.A4)
{
    AutoSubsetEmbeddedFonts = true
};

var fontId = doc.AddEmbeddedFont("NotoSansSC", font.Bytes, "Noto Sans SC");
var page = doc.AddPage();

// 普通文字
page.AddText("普通标题", new Box(20, 20, 100, 10), fontId, size: 5);

// 带标准 Weight / Italic 的样式文字
page.AddStyledText(
    "加粗斜体标题",
    new Box(20, 35, 120, 12),
    fontId,
    size: 6,
    stroke: false,
    fill: true,
    weight: 700,
    italic: true);

doc.Write("fixed.ofd", overwrite: true);
```

### 5.3 流式自动排版（`FlowDocument`）

```csharp
using Ofdrw.Core;
using Ofdrw.Layout;

var flow = new FlowDocument(
    page: new FlowPage(Width: 210, Height: 297, Left: 20, Top: 20, Right: 20, Bottom: 20),
    info: new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "自动排版示例"));

int fontIndex = flow.AddFont("NotoSansSC", font.Bytes);
var bodyStyle = new ParagraphStyle(fontIndex, Size: 4.0, LineSpacing: 1.4, After: 3);

flow.AddParagraph("这是一段会自动换行并跨页的中文正文。", bodyStyle);
flow.AddTable(
    rows: [
        ["项目", "数量", "金额"],
        ["示例商品 A", "2", "100.00"],
        ["示例商品 B", "1", "50.00"]
    ],
    columnWeights: [3, 1, 1.5],
    style: new TableTextStyle(fontIndex, Size: 3.6, Alignment: FlowAlignment.Left),
    padding: 1.8,
    repeatHeader: true);

var result = flow.Build();
result.Package.Write("flow.ofd", overwrite: true);
```

### 5.4 高级排版与 Markdown / 安全 HTML → OFD

```csharp
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Net;

// 多栏、左右浮动图文环绕、圆角边框与双遍目录回填
var adv = new FlowDocument(new FlowPage());
int fi = adv.AddFont("NotoSansSC", font.Bytes);
var st = new ParagraphStyle(fi, Size: 3.8, LineSpacing: 1.35) { LeftIndent = 4, RightIndent = 4 };
adv.AddDeferredParagraph((anchors, total) => $"第一章见第 {anchors["ch1"]} 页，共 {total} 页", st);
adv.AddBoxedParagraph("圆角提示框", st with { KeepTogether = true },
    new FlowParagraphBox(Padding: new FlowPadding(3, 4, 3, 4), BorderWidth: 0.3,
        Background: new Rgba(235, 244, 255), BorderColor: new Rgba(60, 110, 180)) { BorderRadius = 2.0 });
adv.SetColumns(2, columnGapMm: 6);
adv.AddAnchor("ch1");
adv.AddParagraph("双栏正文示例……", st);
adv.Build().Package.Write("advanced_flow.ofd", overwrite: true);

// 纯托管 Markdown / 安全 HTML 子集直转 OFD（默认禁用外网请求与脚本执行）
OfdToolkit.FromMarkdown("# 标题\n\n支持 **加粗**、列表、表格与受限本地图片。", font.Bytes, "md.ofd",
    new MarkdownOfdOptions(AllowedImageDirectory: "assets"));
OfdToolkit.FromHtml("<h1>报告</h1><p>受限安全 <b>HTML</b> 子集。</p>", font.Bytes, "html.ofd");
```

---

## 6. OFD 导出为 PDF / 图片 / SVG / HTML

```csharp
using Ofdrw.Net;

// 1. 导出 PDF（可选扁平化批注、嵌入附件、渲染签章外观）
OfdToolkit.ToPdf("doc.ofd", "doc.pdf", new OfdPdfOptions(
    FlattenAnnotations: true,
    EmbedAttachments: true,
    FlattenSignatures: true));

// 2. 导出 PNG / JPEG / BMP（直接返回文件或 byte[]，不强制打包 ZIP）
var pngFiles = OfdToolkit.ToPngFiles("doc.ofd", "out_png", new OfdImageOptions(Dpi: 150, FlattenSignatures: true));
var jpgPages = OfdToolkit.ToJpegPages(File.ReadAllBytes("doc.ofd"), new OfdImageOptions(Dpi: 150, Quality: 90));
var bmpFiles = OfdToolkit.ToBmpFiles("doc.ofd", "out_bmp", new OfdImageOptions(Dpi: 120));

// 3. 导出 SVG / 自包含静态 HTML
var svgFiles = OfdToolkit.ToSvgFiles("doc.ofd", "out_svg", new OfdSvgOptions(Dpi: 150, FlattenAnnotations: true));
OfdToolkit.ToHtml("doc.ofd", "preview.html", new OfdHtmlOptions(WidthPixels: 1000, FlattenSignatures: true));
```

如需导出**含内嵌 TrueType 字体可搜索 PDF** 或**含可选 `<text>` 元素的 SVG**，请直接调用底层 `PdfExporter.BuildWithOptions`（`PdfExportOptions.EmbedTrueTypeFonts = true`）或 `SvgPageExporter.Build`（`SvgPageOptions.EmitTextElements = true`）。

### 6.1 高级图形、群组透明、Gouraud 渐变与交互式 PDF 批注

```csharp
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Reader;

using var reader = OfdReader.Open("advanced.ofd");

// 1. 开启离屏群组透明、逐色标 Alpha 渐变、非同心焦点径向渐变、Gouraud 网格与多对象/位图 Pattern 渲染
byte[] rgb = PageRasterizer.RenderWithOptions(reader, 1, 800, 800, new PageRasterOptions
{
    EnableAdvancedGraphics = true
});

// 2. 导出含 ShadingType 3/4/5 与交互式 /Annots（/Ink /PolyLine /Polygon）的 PDF
byte[] pdf = PdfExporter.BuildWithOptions(reader, new PdfExportOptions
{
    EnableAdvancedGraphics = true,
    ExportInteractiveAnnotations = true
});

// 3. 导出含 <g opacity>、stop-opacity、fx/fy 与 <pattern> 的 SVG
string svg = SvgAdvancedGraphicsExporter.BuildPageSvg(reader, 1);
```

---

## 7. 合并、提取、删除、旋转、水印与叠加

```csharp
using Ofdrw.Core;
using Ofdrw.Net;
using Ofdrw.Tool;

// 合并多个无签章 OFD
OfdToolkit.Merge(["a.ofd", "b.ofd"], "merged.ofd");

// 多文档容器（Doc_0 / Doc_1 ...）组合、追加、计数与拆分（保持各文档 ID 与资源隔离；OFD-H 仍严格拒绝多文档）
byte[] multi = OfdToolkit.CombineAsMultiDocument([File.ReadAllBytes("a.ofd"), File.ReadAllBytes("b.ofd")]);
int docCount = OfdToolkit.GetDocumentCount(multi); // 2
byte[] multi3 = OfdToolkit.AppendDocument(multi, File.ReadAllBytes("c.ofd"));
IReadOnlyList<byte[]> singles = OfdToolkit.SplitDocuments(multi3);

// 可变安全 DOM 编辑（保留未知扩展节点，拒绝已签章文档、DTD 与超深 XML，仅重序列化脏部件）
using (var session = OfdMutablePackageSession.Open(File.ReadAllBytes("a.ofd")))
{
    var ofdDom = session.GetPartDom("OFD.xml");
    ofdDom.Root.Element("DocBody")!.Element("DocInfo")!.Element("Title")!.SetText("新标题");
    File.WriteAllBytes("a_updated.ofd", session.ToBytes());
}

// 流式 ZIP64 大文件容器读写（>4 GB / >65,535 条目，默认 Classic OfdPackage.Open 仍严格拒绝 ZIP64）
using (var outFs = File.Create("large.ofd"))
using (var z64w = new StreamingZip64Writer(outFs, new Zip64WriteOptions(ForceZip64Headers: true)))
{
    z64w.WriteEntry("OFD.xml", "<OFD/>"u8);
    z64w.Finish();
}
var advisories = OfdHPackager.PackageLargeArchiveStreaming("large.ofd", "large_repacked.ofd");

byte[] merged = File.ReadAllBytes("merged.ofd");

// 提取页 / 删除页 / 顺时针旋转（0 / 90 / 180 / 270）
byte[] subset = OfdToolkit.ExtractPages(merged, [1, 3]);
byte[] trimmed = OfdToolkit.DeletePages(merged, [2]);
byte[] rotated = OfdToolkit.RotatePages(merged, clockwiseDegrees: 90, oneBasedPages: [1]);

// 添加居中或平铺旋转水印
byte[] watermarked = OfdToolkit.AddWatermark(merged, new OfdWatermarkOptions(
    Text: "内部资料 严禁外传",
    EmbeddedFontBytes: font.Bytes,
    FontSizeMm: 12,
    Color: new RgbColor(160, 160, 160),
    Alpha: 64,
    RotationDegrees: -35,
    Tiled: true));

// 在现有无签章 OFD 页面上叠加自定义内容
byte[] overlaid = OfdToolkit.OverlayPages(merged, (pageNo, box, page) =>
{
    var fid = page.RegisterEmbeddedFont("overlay", font.Bytes);
    page.AddText($"第 {pageNo} 页", new Box(box.Width - 30, box.Height - 12, 25, 8), fid, 3.2);
});
```

---

## 8. 国密 SM2 / SES 电子签章、验签与时间戳

### 8.1 使用 PKCS#12 / PEM / 外部 HSM·UKey 签章

```csharp
using Ofdrw.Net;
using Ofdrw.Reader;
using Ofdrw.Tool;

byte[] docBytes = File.ReadAllBytes("contract.ofd");

// 1. 计算骑缝章 / 关键词盖章位置
using var reader = OfdReader.Open(new MemoryStream(docBytes, writable: false));
var ridingStamps = OfdStampPosition.Riding(reader, widthMm: 40, heightMm: 40, yMm: 100, rightEdge: true);
var kwStamps = OfdStampPosition.FromKeyword(reader, "盖章处", widthMm: 40, heightMm: 40);

// 2. PKCS#12（.p12/.pfx）签章（传入 sealDer 则为 SES 电子印章，否则为纯数字签名）
var signed1 = OfdToolkit.SignWithPkcs12(docBytes, File.ReadAllBytes("id.p12"), "p12pass", sealDer: null, stampAnnots: kwStamps);

// 3. PEM 签章
var signed2 = OfdToolkit.SignWithPem(docBytes, File.ReadAllText("key.pem"), File.ReadAllText("cert.pem"));

// 4. 外部 HSM / UKey 回调签章（私钥永不进入本进程内存）
var externalContainer = new OfdExternalSm2SignContainerOptions(
    certDer,
    attachedDigest => MyHsmSign(attachedDigest));
var signed3 = OfdToolkit.SignWithExternalSigner(
    docBytes,
    externalContainer,
    stampAnnots: ridingStamps,
    signMode: OfdSignMode.ContinueSign); // 续签不破坏前序签章

// 5. 验签与证书信任链校验
var trust = new OfdTrustVerificationOptions([rootCaCertDer], ValidationTimeUtc: DateTimeOffset.UtcNow);
var report = OfdToolkit.ValidateSignatures(signed3.PackageBytes, trust);
Console.WriteLine($"AllValid={report.AllValid}, Trust={report.CertificateTrustStatus}");
```

### 8.2 RFC 3161 / GM/T 0033 时间戳

```csharp
byte[] tsReq = OfdToolkit.CreateTimestampRequest(signed3.PackageBytes);
// 将 tsReq 发送给 TSA 服务器取得 tokenDer，然后校验：
var tsInfo = OfdToolkit.VerifyTimestampToken(tokenDer, signed3.PackageBytes, trust);
```

### 8.3 国际算法签章（RSA PKCS#1 / PSS 与 ECDSA CMS，M03）

纯 .NET BCL 封装，无需第三方依赖；与现有国密 SM2 / SES 默认路径完全独立，且支持 `ContinueSign` 国密与国际算法混签：

```csharp
using Ofdrw.Net;
using Ofdrw.Tool;

// 1. RSA（PKCS#1 v1.5 或 PSS）+ SHA-256/384/512
var rsaSigned = OfdToolkit.SignWithRsa(
    docBytes, rsaPrivateKey, rsaCertDer,
    OfdCmsHashAlgorithm.Sha256, OfdRsaSignaturePaddingMode.Pss);

// 2. ECDSA（P-256 / P-384 / P-521）+ SHA-256/384/512
var ecSigned = OfdToolkit.SignWithEcdsa(
    docBytes, ecdsaPrivateKey, ecCertDer,
    OfdCmsHashAlgorithm.Sha256);

// 3. PKCS#12（.pfx）或 PEM（支持加密 PKCS#8 私钥）直接签署
var pfxSigned = OfdToolkit.SignWithInternationalPkcs12(docBytes, File.ReadAllBytes("id.pfx"), "pfxpass", rsaPadding: OfdRsaSignaturePaddingMode.Pss);
var pemSigned = OfdToolkit.SignWithInternationalPem(docBytes, File.ReadAllText("key.pem"), File.ReadAllText("cert.pem"), privateKeyPassword: "optional");

// 4. 验签与印章摘要读取（自动识别 CMS-RSA / CMS-RSA-PSS / CMS-ECDSA / GBT35275）
var report = OfdToolkit.ValidateSignatures(pfxSigned.PackageBytes, trust);
var seals = OfdToolkit.GetSeals(pfxSigned.PackageBytes);
```

---

## 9. OFD 加密与解密（GM/T 0099-2020）

```csharp
using Ofdrw.Net;

byte[] plain = File.ReadAllBytes("doc.ofd");

// 口令加密 / 解密（case 1.1.1）
byte[] encPwd = OfdToolkit.EncryptWithPassword(plain, password: "StrongPassword!", userName: "User");
byte[] decPwd = OfdToolkit.DecryptWithPassword(encPwd, password: "StrongPassword!");

// SM2 证书加密 / 私钥解密（case 1.1.2）
byte[] encCert = OfdToolkit.EncryptWithCertificate(plain, recipientCertDer, userName: "Alice");
byte[] decCert = OfdToolkit.DecryptWithPrivateKey(encCert, recipientPrivateKey32Bytes);
```

---

## 10. OFD-A 归档预检与规范化修复

```csharp
using Ofdrw.Net;
using Ofdrw.Tool;

byte[] doc = File.ReadAllBytes("archive_input.ofd");

// 1. 预检（24 项规则）
var preflight = OfdToolkit.CheckArchive(doc);
foreach (var finding in preflight.Findings)
    Console.WriteLine($"{finding.RuleId} [{finding.Status}]: {finding.Message}");

// 2. 基础规范化
var norm = OfdToolkit.NormalizeArchive(doc, new ArchiveNormalizationOptions(
    EnsureDocTypeOfdA: true,
    PruneOrphans: true,
    RemovePermissions: true));

// 3. 严格 OFD-A 修复（自动处理资源迁移、PageBlock 展平、BMP/GIF/TIFF->PNG、TTF 子集化等）
var strict = OfdToolkit.NormalizeArchiveStrict(doc);
File.WriteAllBytes("archive_ready.ofd", strict.PackageBytes);
```

> **注意**：对已签章的 OFD 执行结构性修复会破坏签名摘要，因此默认会抛出 `NotSupportedException`。

---

## 11. OFD-H 电子病历版式文档（GB/T 48666—2026）

`Ofdrw.Medical`（已聚合进 `Ofdrw.Net`）提供面向 **GB/T 48666—2026《电子病历版式文档技术要求》** 的打包、双层 OCR 构建、历史版本附件追加与 20 项条款只读合规校验：

```csharp
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Medical;
using Ofdrw.Net;
using Ofdrw.Tool;

// 1. 准备必填电子病历元数据（§7.3.a / §7.3.b）
var meta = new OfdHMetadata(
    PatientId: "P-20261221-001",
    Author: "张医生",
    CreationDate: new DateOnly(2026, 12, 21),
    Keywords: ["临时医嘱", "电子病历", "OFD-H"],
    RecordType: "临时医嘱单",
    SecurityLevel: "普通")
{
    PatientName = "测试患者",
    OrganizationName = "示范医院",
    Department = "妇五病区",
    Title = "临时医嘱记录单"
};

// 2. 可选：构造 UTF-8 结构化机读数据（§7.5：Header / Metadata / Identity）
var xmlMr = new OfdHMachineReadableDocument(
    OfdHMachineReadableFormat.Xml,
    new("1.0", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow),
    new("电子病历", "OFDRW.NET", ["临时医嘱", "OFD-H"]),
    new("临时医嘱单", "普通", "UID-20261221-0001"),
    PayloadContent: "<Order><Name>血常规</Name></Order>",
    TagTypeId: "EMR",
    StoreAsCustomTag: true);

// 3. PDF -> OFD-H（自动线性化、资源规范化、字体匹配及可选 SM2/SES 签章）
byte[] fallbackFont = SfntFontCollection.Load(File.ReadAllBytes(@"C:\Windows\Fonts\simsun.ttc"))
    .ExtractFace(0, stripBitmapTables: true);

var options = new OfdHPackageOptions(meta)
{
    MachineReadable = xmlMr,
    SignContainer = new OfdDigitalSignContainerOptions(privateKey32Bytes, certDer),
    Linearize = true
};

OfdToolkit.FromPdfToOfdH(
    inputPdfPath: "orders.pdf",
    outputOfdPath: "orders_OFD-H.ofd",
    fallbackFontBytes: fallbackFont,
    options: options,
    fontResolver: PdfFontResolver.FromSystemFonts());

// 4. 构造双层扫描电子病历 OFD-H（Background 扫描图 + Body 不可见 OCR 文本层，§3.11 / §7.3.e）
byte[] doubleLayer = OfdToolkit.CreateDoubleLayerOfdH(
    [new OfdHDoubleLayerPage(scanPngBytes, "PNG", 210, 297, [new OfdHOcrWord("出院小结", 20, 30, 40, 8)])],
    fallbackFont,
    new OfdHPackageOptions(meta));

// 5. 读取摘要与执行 20 项条款合规检查（只读）
byte[] ofdHBytes = File.ReadAllBytes("orders_OFD-H.ofd");
OfdHDocumentInfo info = OfdToolkit.ReadOfdHInfo(ofdHBytes);
OfdHValidationReport report = OfdToolkit.ValidateOfdH(ofdHBytes, trust);
Console.WriteLine($"DocType={info.DocType}, Linearized={info.IsLinearized}, AllRequiredPassed={report.AllRequiredPassed}");
foreach (var clause in report.Clauses)
    Console.WriteLine($"[{clause.Status}] {clause.RuleId} (§{clause.Clause}): {clause.Summary}");
```

> **说明**：
> - `OfdToolkit.PackageAsOfdH(sourceOfdBytes, options)` 可将已有的未签名、未加密单文档 OFD 直接封装为 OFD-H；
> - 签后加注与追签：`EnablePostSignAnnotations = true` + `OfdToolkit.AddOfdHAnnotation(...)` / `SearchOfdHAnnotations(...)`（不破坏原签，可选 `ContinueSign` 续签）；
> - 患者维度跨病历组合与交换脱敏：`OfdToolkit.CombineOfdHForExchange(packages, new OfdHCombineOptions(...) { StripMachineReadable = true, DeIdentifyMetadata = true, ReSignContainer = ... })`；
> - 高级归档与防夹带：`OfdToolkit.AppendOfdHVersionSnapshot(...)`（`Versions`）、`OfdHPackager.AppendHistoryAttachment(...)`（历史附件）、`OfdHPackager.WriteDocInfoRevision(...)`（`DocInfo_N.xml`）、`OfdToolkit.AttachOfdHEntryManifest(...)`（`OFDEntries.xml`）。
> - `OfdToolkit.ValidateOfdH` 现覆盖 **20 项 GB/T 48666—2026 条款**（含 `OFDH_TIMESTAMP` 与 `OFDH_ENTRY_MANIFEST`）。

### 11.1 关键词自动定位与防重叠签章（M01）

适用于医嘱单、病历文书、合同等多方连续签署场景：自动查找关键词位置（支持 >32 页分片检索）、读取既有印章可见包围盒（骑缝章自动按 `Clip` 计算），在页面边距内按方向偏移并避让重叠，同时支持首次签章与追签（保留 OFD-H 线性化顺序与签后注释排除策略）：

```csharp
using Ofdrw.Medical;
using Ofdrw.Net;
using Ofdrw.Tool;

// 1. 仅预览定位计划（不修改原文件）
var stampOptions = new OfdKeywordStampOptions(["医师签名："], StampWidthMm: 24, StampHeightMm: 12)
{
    Direction = OfdStampDirection.Right,
    GapXMm = 2.0,
    CollisionPolicy = OfdStampCollisionPolicy.ShiftHorizontalThenVertical,
    CollisionGapMm = 1.5,
    MatchSelection = OfdStampMatchSelection.All
};
OfdKeywordStampPlan plan = OfdToolkit.PlanKeywordStamps("orders_OFD-H.ofd", stampOptions);

// 2. 自动定位并签章（首次签署；再次针对同一关键词调用会自动向右/向下避让无重叠）
var ses = new OfdSesSignContainerOptions(sealDer, privateKey32Bytes, certDer);
OfdKeywordSignResult sign1 = OfdToolkit.SignByKeyword(
    "orders_OFD-H.ofd",
    "orders_signed_1.ofd",
    new OfdKeywordSignOptions(ses, stampOptions));

// 3. 如需追签模式（不覆盖 OFD.xml），可显式指定 SignMode = OfdSignMode.ContinueSign
OfdKeywordSignResult sign2 = OfdToolkit.SignByKeyword(
    "orders_signed_1.ofd",
    "orders_signed_2.ofd",
    new OfdKeywordSignOptions(ses, stampOptions) { SignMode = OfdSignMode.ContinueSign });
```

### 11.2 音视频字节级深检与可插拔医疗 Schema 校验（M02）

默认 `OfdToolkit.ValidateOfdH` 已开启音视频容器字节级编解码核验（拦截伪装后缀与 `vp09` / `av01` 等非白名单编码），也可独立调用 `InspectOfdHMedia` 或注入内置/自定义医疗文书 Schema 规则：

```csharp
using Ofdrw.Medical;
using Ofdrw.Net;

// 1. 独立检测音视频真实容器与编码（MP4/WAV/MP3/FLAC/OGG）
OfdHMediaInspectionResult media = OfdToolkit.InspectOfdHMedia(File.ReadAllBytes("study.mp4"), "Video", "study.mp4");
Console.WriteLine($"Valid={media.IsValid}, Container={media.DetectedContainer}, Codecs={string.Join(",", media.Codecs)}");

// 2. 启用内置 4 类病历文书 Profile（医嘱单/病程记录/入院记录/出院小结）+ WS/T 500 扩展校验
var validationOptions = OfdHValidationOptions.WithBuiltInMedicalSchemas(
    trust: trust,
    profile: OfdHMedicalRecordProfile.Auto,
    includeWst500: true);
OfdHValidationReport schemaReport = OfdToolkit.ValidateOfdH(File.ReadAllBytes("orders_OFD-H.ofd"), validationOptions);
```

---

## 12. 生产部署与常见问题

1. **Linux / Docker 没有 `C:\Windows\Fonts` 怎么办？**
   将合法授权的中文字体（如开源的 Noto Sans/Serif CJK、思源宋体/黑体等）打包进镜像目录（如 `/app/fonts`），并在 PDF→OFD 时显式使用 `PdfFontResolver.FromDirectory("/app/fonts")`；同时请自行确认所用字体的商业分发授权。
2. **为什么某些大尺寸扫描件 PDF 导出预览 PNG 时报 `JPEG decode work limit exceeded` 或 `Page drawing work limit exceeded`？**
   这是引擎内置的防 DoS 内存/算力保护阈值；OFD 转换文件本身是完整合法的，若确需在离线工具中渲染超大扫描图，可直接调用底层 `CanvasPngExporter` / `PageRasterizer` 并按需调整预算参数。
3. **为什么已签章文档调用合并/删页/水印/归档修复会报错？**
   为了避免静默破坏原有数字签名摘要，结构性编辑默认拒绝已签章包。如需追加签章，请使用 `OfdSignMode.ContinueSign`。
4. **如何确认自己转出的 PDF→OFD 没有文字截断？**
   当前版本已基于实际选中字体的 `Measure(text, sizeMm).Advance` 计算 `TextObject` 的 `Boundary` 宽度，并默认输出纯填充 `Weight="700"` 避免阅读器双重加粗；如目标阅读器渲染仍有偏差，可通过 `PdfOfdConversionOptions` 按需微调 `SynthesizeBoldStroke` 与 `SyntheticBoldStrokeRatio`。
5. **需要更底层的 API 细节？**
   请查阅 [docs/ARCHITECTURE.md](ARCHITECTURE.md)、[docs/MIGRATION.md](MIGRATION.md) 及各专项说明文档。
