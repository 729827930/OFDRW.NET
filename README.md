# OFDRW.NET

将 [ofdrw/ofdrw](https://github.com/ofdrw/ofdrw) 逐步移植为纯 .NET 的独立项目。当前为 **0.1.0 基础阶段，已完成第三批字体/绘制与打包验收增量**，不是完整移植或全兼容实现。运行时仅使用 .NET 基础类库，不调用 Java、不包装 Java 服务。

上游基线：[`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`](https://github.com/ofdrw/ofdrw/tree/cfff87a210109080fbdf2bdf4025da5c3a70d3a3)，根 Maven 版本 2.5.0。根许可证为 MIT，保留 `Copyright (c) 2020 Quan guanyu` 和完整许可文本；第三方代码、字体和依赖另见 [许可证审计](docs/DEPENDENCIES.md)。

## 当前可运行的功能

| 项目 | 已实现的范围 |
| --- | --- |
| `Ofdrw.Core` | OFD 命名空间、受限 XML 解析、`ST_Box` / ID、文档元数据、页树、四类页面区域、模板、文字/路径/图片快照、仿射矩阵和选定资源描述 |
| `Ofdrw.Packaging` | ZIP 包读写、区分大小写的包内路径、相对/绝对资源路径、输入大小/数量限制、拒绝危险或重复条目；读取时不落地解压 |
| `Ofdrw.Font` | 受限 SFNT 字体读取、Unicode cmap 4/12、横向宽度/边距、按 Unicode 标量度量；内嵌字体驱动文字间距 |
| `Ofdrw.Reader` | 多文档选择、一开始的页码、模板尺寸继承、文档/页面资源目录、字体/图片原始字节、绘制参数继承、混合对象顺序和字面文本抽取 |
| `Ofdrw.Writer` | 新建多页 OFD、模板、固定坐标文字、路径、内嵌 RGB PNG、继承绘制参数、字体名称引用、唯一 ID 和保护已有文件 |
| `Ofdrw.Graphics` | 有界的纯色直线多边形页面预览，支持选定样式、透明度和多边形裁剪；其余对象明确 Unsupported |
| `Ofdrw.Cli` | `create` 生成两页文字样例，`create-graphics` 生成模板/文字/路径/图片样例，`inspect` 读取元数据与直接文字 |

写入的坐标、页面尺寸、字号和字符间距单位均为毫米。字体可按名称引用，或通过 `AddEmbeddedFont` 注册已获使用权的 SFNT 字体。内嵌字体按 cmap/hmtx 生成间距；名称引用仍使用统一一个字号的间距，不冒充字体度量。复杂文字整形、自动换行/布局和自动分页尚未实现。

## 构建、测试与运行

安装受支持的 **.NET 10 SDK**。选择理由和本次工具链见 [DOTNET.md](docs/DOTNET.md)。项目没有第三方 NuGet 依赖，`NuGet.Config` 清空源；不需要用户凭据或数据库。

```sh
dotnet build OFDRW.NET.sln --configuration Release
dotnet run --project tests/Ofdrw.Tests --configuration Release -- artifacts/test-results.xml

# 先创建输出目录；create 默认保护已有文件，不覆盖。
mkdir -p artifacts
dotnet run --project samples/Ofdrw.Cli -- create artifacts/sample.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect artifacts/sample.ofd
dotnet run --project samples/Ofdrw.Cli -- create-graphics artifacts/graphics.ofd
# 字体文件应已核对使用权；示例文字须在字体字形覆盖范围内。
dotnet run --project samples/Ofdrw.Cli -- create-measured /path/to/licensed.ttf artifacts/measured.ofd "Hello OFDRW.NET"
```

Linux/macOS 也可运行 `./scripts/test.sh`。Windows 可直接运行上面的 `dotnet` 命令并用 `mkdir artifacts` 建目录。测试是无需测试框架包的可执行回归套件：失败返回非零退出码，可选输出 JUnit XML；请使用这里的命令，`dotnet test` 不会执行此套件。

最小使用示例：

```csharp
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

var document = new FixedDocumentBuilder(
    new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "示例"));
var font = document.AddFont("Noto Sans CJK SC");
document.AddPage().AddText("你好，OFD", new Box(20, 20, 100, 10), font, 5,
    advances: [5, 5, 5, 5, 5]);
document.Write("example.ofd");

using var reader = OfdReader.Open("example.ofd");
Console.WriteLine(reader.GetPageCount());
Console.WriteLine(string.Concat(reader.ExtractText()));
```

## 明确的边界

尚未完成布局、完整字体解析/轮廓/整形/字距调整、通用图形栅格化、图片解码、完整裁剪/ICC/渐变、通用 PDF/图片/HTML/SVG 转换、合并/删除页面、签章/验签、国密算法、文档加密与长期保存校验。没有为这些功能提供空实现，也不宣称可一键转换或完全兼容。

读取器默认要求 OFD 2016 命名空间；可用 `inspect --legacy-namespace` 精确接纳旧 URI `http://www.ofdspec.org`，拒绝 URI 前缀冒充、空命名空间及混杂模式。日期默认兼容非补零年月日，`--strict-dates` 保留严格模式；不做模糊区域设置解析。经典单磁盘 ZIP 可读；ZIP64、多磁盘 ZIP 和自解压/带额外尾部结构的 ZIP 不在本阶段支持范围。未知页面节点可从该页的 XML 快照取回，但高层模型不是任意文档无损编辑器；`FixedDocumentBuilder` 只生成新文档。

`GetPageText` 返回页面直接 `TextObject/TextCode` 的字面内容及 XML 顺序；`GetPageTextWithTemplates` 按模板/页面/图层顺序包括模板的字面文字。二者均不解析字形映射、几何阅读顺序、签章外观或注释。缺省 `TextCode.X/Y` 保留为 `null`；坐标继承和实际字形位置由后续字体/绘制层实现。页面尺寸按页面区域、模板声明层序、文档区域依次继承，完全缺失区域时回退 A4。未声明的模板和恶意资源路径明确报错。

本阶段在 Debian 13 / .NET 10.0.14 上通过 81 项回归、23 步本地打包验收及独立复审。干净目录中的发布版 CLI 能生成、重新打开并实际输出选定多边形 PNG；隔离原 Java 读取器核对了生成 OFD 的文字、页数和图片。FontTools/Pillow/Poppler 提供独立参考。完整 OFD 视觉渲染、PDF 转换、真实 CJK/OTF、Windows、完整模式验证和签章互操作尚未验收。[验证记录](docs/VALIDATION.md) 列出实际证据与限制。

## 完整移植的跟踪方式

- [第三批真实可用范围、打包/独立验收及恢复](docs/INCREMENT-03.md)
- [第二批增量、语义差异及恢复步骤](docs/INCREMENT-02.md)
- [上游精确来源与可复现清单](docs/UPSTREAM.md)
- [14 个模块的迁移范围、依赖顺序及验收条件](docs/MIGRATION.md)
- [全部主源码、测试、资源和 Maven 依赖清单](docs/inventory/summary.json)
- [第三方许可证、复制源码与字体风险](docs/DEPENDENCIES.md)
- [架构与源码映射](docs/ARCHITECTURE.md)

这是全新目录、独立 Git 仓库。未混入其他业务工程、数据或凭据。仓库未配置 NuGet 发布或部署流程。

`render-polygons <input.ofd> <page> <width> <height> <new.png>` 仅接受选定的无描边、纯色 S/M/L/C 多边形页面及可支持的裁剪。文字、图片、曲线、描边和复杂裁剪会返回错误并不生成输出；它不是通用 OFD 转图片器。`convert-pdf` 明确返回 Unsupported（退出码 3）。完整可用/未测/失败处理矩阵见第三批说明。
