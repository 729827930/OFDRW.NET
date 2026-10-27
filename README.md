# OFDRW.NET

将 [ofdrw/ofdrw](https://github.com/ofdrw/ofdrw) 逐步移植为纯 .NET 的独立项目。当前为 **0.1.0 基础阶段，已完成第二批资源/图形增量**，不是完整移植或全兼容实现。运行时仅使用 .NET 基础类库，不调用 Java、不包装 Java 服务。

上游基线：[`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`](https://github.com/ofdrw/ofdrw/tree/cfff87a210109080fbdf2bdf4025da5c3a70d3a3)，根 Maven 版本 2.5.0。根许可证为 MIT，保留 `Copyright (c) 2020 Quan guanyu` 和完整许可文本；第三方代码、字体和依赖另见 [许可证审计](docs/DEPENDENCIES.md)。

## 当前可运行的功能

| 项目 | 已实现的范围 |
| --- | --- |
| `Ofdrw.Core` | OFD 命名空间、受限 XML 解析、`ST_Box` / ID、文档元数据、页树、四类页面区域、模板、文字/路径/图片快照、仿射矩阵和选定资源描述 |
| `Ofdrw.Packaging` | ZIP 包读写、区分大小写的包内路径、相对/绝对资源路径、输入大小/数量限制、拒绝危险或重复条目；读取时不落地解压 |
| `Ofdrw.Reader` | 多文档选择、一开始的页码、模板尺寸继承、文档/页面资源目录、字体/图片原始字节、绘制参数继承、混合对象顺序和字面文本抽取 |
| `Ofdrw.Writer` | 新建多页 OFD、模板、固定坐标文字、路径、内嵌 RGB PNG、继承绘制参数、字体名称引用、唯一 ID 和保护已有文件 |
| `Ofdrw.Cli` | `create` 生成两页文字样例，`create-graphics` 生成模板/文字/路径/图片样例，`inspect` 读取元数据与直接文字 |

写入的坐标、页面尺寸、字号和字符间距单位均为毫米。字体仅按名称引用，不嵌入字体文件；显示取决于阅读器可用的字体。缺省字符间距明确采用一个字号的统一间距；这不是真实字体度量。复杂文字整形、自动测量和自动分页尚未实现。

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

尚未完成布局、字体解析/嵌入/整形、图形栅格化、图片解码、完整裁剪/颜色/样式级联、PDF/图片/HTML/SVG 转换、合并/删除页面、签章/验签、国密算法、文档加密与长期保存校验。没有为这些功能提供空实现，也不宣称可一键转换或完全兼容。

当前读取器严格要求 OFD 2016 XML 命名空间；不继承 Java 默认的宽松命名空间匹配。经典单磁盘 ZIP 可读；ZIP64、多磁盘 ZIP 和自解压/带额外尾部结构的 ZIP 不在本阶段支持范围。未知页面节点可从该页的 XML 快照取回，但高层模型不是任意文档无损编辑器；`FixedDocumentBuilder` 只生成新文档。

`GetPageText` 返回页面直接 `TextObject/TextCode` 的字面内容及 XML 顺序；`GetPageTextWithTemplates` 按模板/页面/图层顺序包括模板的字面文字。二者均不解析字形映射、几何阅读顺序、签章外观或注释。缺省 `TextCode.X/Y` 保留为 `null`；坐标继承和实际字形位置由后续字体/绘制层实现。页面尺寸按页面区域、模板声明层序、文档区域依次继承，完全缺失区域时回退 A4。未声明的模板和恶意资源路径明确报错。

本地测试验证包/XML/PNG 结构、模板与资源语义、字面文字和边界行为；尚无外部阅读器视觉比对、完整模式验证或签章互操作证明。[验证记录](docs/VALIDATION.md) 列出实际证据与限制。

## 完整移植的跟踪方式

- [第二批增量、语义差异及恢复步骤](docs/INCREMENT-02.md)
- [上游精确来源与可复现清单](docs/UPSTREAM.md)
- [14 个模块的迁移范围、依赖顺序及验收条件](docs/MIGRATION.md)
- [全部主源码、测试、资源和 Maven 依赖清单](docs/inventory/summary.json)
- [第三方许可证、复制源码与字体风险](docs/DEPENDENCIES.md)
- [架构与源码映射](docs/ARCHITECTURE.md)

这是全新目录、独立 Git 仓库。未混入其他业务工程、数据或凭据。仓库未配置 NuGet 发布或部署流程。
