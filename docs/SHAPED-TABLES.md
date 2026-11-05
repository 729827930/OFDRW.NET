# 表格文字的显式简单整形

`TableTextStyle.ShapingScript` 将已有的纯托管水平整形接入表格。显式指定 `"latn"` 或 `"hani"` 后，单元格和 Content 文字块按实际 liga、GPOS single/pair 或 legacy kern 字形结果测量和换行；每条最终行重新整形，避免断行后残留跨行字距。默认 `null` 保持原来的未整形行为。

```csharp
var style = new TableTextStyle(fontId, 4) { ShapingScript = "latn" };
flow.AddStyledTable(rows, [1, 1], style, padding: 1,
    repeatHeader: true, rowFlow: TableRowFlow.SplitOversizedContent);
```

CLI `layout-table` 的表格默认 `style`、单元格 `style` 或 Content 文字块的 `style` 可加 `"shapingScript":"latn"`。调用方提供有许可且覆盖所需字符的字体；没有系统发现、缺字替换或外部下载。

- `Whole`、`SplitOversizedText`、`SplitOversizedContent` 均适用；原有 Whole 的有界 RowSpan/ColumnSpan 也适用。整形不放宽各模式的跨度/图片/高度限制。
- 表格默认样式传入单元格；显式单元格样式是完整覆盖，Content 块样式同样是完整覆盖。显式覆盖不写 `ShapingScript` 就恢复未整形，不能把 null 当“继续继承”。
- 支持纯文字单元格和 `FlowCellBlock.Text`。`Spans` 遇到启用整形的有效样式明确拒绝；可以通过显式未整形样式保留既有富文本。不会静默逐 span 整形而破坏跨样式簇。
- 整簇换行、UVS、字体外框、前进宽度、字形位置、左右/居中对齐及行高沿已有简单整形规则。ContentIndex 与块内 UTF16 区间保留，PDF 搜索文本仍是原文而非字形编号。
- 每个硬换行段最多16384 UTF16单元，每行最多1024个字形映射；字体查找、轮廓、源文字、测量候选、writer再次整形、输出行/字形/页与工作预算共享，不按单元格重新放宽额度。
- 复杂脚本、marks、BiDi、ccmp/locl、上下文、变量字体、竖排和富文本整形仍不支持。不是完整 OpenType 或 Java 布局等价。`TableTextStyle` 原构造器及四值解构未改变。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-layout/.../element/Span.java`、`Paragraph.java` 和 `.../engine/render/ParagraphRender.java` 仍是行为对照基线。当前表格是既有明确 .NET 适配，整形使用已实现的受限 OpenType 子集，不将简单字形映射说成上游全部字体或表格API完成。

## 复现

先读 [环境指引](handoff/SETUP.md)；原环境 source `/tmp/ofdrw-env42.sh`，保留原 CLI Home，显式禁用证书生成。新环境使用仓库 `scripts/dev-env.sh`，原冷启动 EROFS 阻塞不能当作已解决。

```bash
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
OFDRW_TEST_ASSET_DIR=/tmp/new-shaped-table/assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/new-shaped-table/tests.xml --class ShapedTableTests
python3 scripts/acceptance.py --work-dir /tmp/new-table-acceptance
python3 scripts/acceptance_shaped_table.py --published /tmp/new-table-acceptance/published --assets /tmp/new-table-acceptance/assets --work-dir /tmp/new-table-reference --dotnet-root "$DOTNET_ROOT"
```

独立探针用 HarfBuzz/FontTools 的字形、簇、度量和原点，加上独立线性表格规划核对坐标，检查 pypdf 原文及 Native/RSVG/Cairo 同后端控制零差。工具是测试依赖，产品仍只用 .NET/BCL。不是第二位AI审查、跨后端视觉通过或跨平台验收。

[中文样例](../samples/documents/shaped-table/README.md)、[证据](verification/increment-237-shaped-table.json)。旧 legacy kern/HarfBuzz、LittleCMS 等严格失败继承保留；本功能不改变那些参考结果或阈值。
