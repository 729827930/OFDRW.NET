# 简单整形段落的自动换行与分页

后续249已加入有界ccmp前置阶段，见[真实支持范围](CCMP-SHAPING.md)；旧参考失败与复杂整形限制保留。

表格纯文字与Content文字块现有显式 [ShapingScript](SHAPED-TABLES.md)；以下原段落入口和复杂整形限制不变。

`FlowDocument.AddShapedParagraph(text, style, script: "latn")` 显式把现有纯托管简单水平整形接入段落流。过去只能用固定页面 `AddShapedText` 自行定位；现在按实际 GSUB liga、GPOS single/pair 或已有 legacy kern 结果测量，保留整簇换行，逐行重新整形，避免行末仍带下一行字形的字距调整。默认 `AddParagraph` 不变。

```csharp
var flow = new FlowDocument(new FlowPage(70, 60, 5, 8, 5, 8));
int font = flow.AddFont("Caller licensed font", File.ReadAllBytes(fontPath));
flow.AddShapedParagraph("AV office\n下一段", new ParagraphStyle(font, 5,
    FirstLineIndent: 4, Alignment: FlowAlignment.Center, OrphanLines: 2, WidowLines: 2));
flow.Write(outputStream);
```

调用方必须提供覆盖全部文字且有许可的字体；示例不意味着自动字体回退。脚本仅 `latn` 或 `hani`。字形轮廓控制点外框、原点及前进共同决定宽度，垂直offset也计入行高；首行缩进、左右/居中对齐、段前后距、行距、KeepTogether、孤行寡行、页眉页脚和手动分页沿现有策略。CRLF/CR规范为LF，空段/连续/末尾硬换行保留。

CLI：

```
layout-text licensed.ttf input.txt output.ofd 70 60 --shape-simple latn --orphans 2 --widows 2
```

CLI沿原默认字号4.5mm、页边距和对齐；不是API样例8mm的同一分页预期。`--unicode-variations` 与 `--shape-simple` 不能同时使用：新入口本身已处理字体声明的UVS。未声明序列、孤立选择符、非法Unicode、缺字、marks/不支持脚本等明确拒绝。

## 有界行为与预算

- 每硬换行段最多16384 UTF16单元，每输出行最多1024字形映射；不可拆的簇/受保护边界过宽、负advance或不可容纳的整块拒绝。
- 贪心按当前整段的簇挑选断点，再重新整形真实行并重新量测；行末调整使宽度增加时安全回退。不是最优断行/断词算法，也不保证接受每个理论上可能排出的字体。
- 累计Flow的源标量、不同字形、轮廓、行、页、输出和工作预算。重复候选整形共享剩余预算。新 `ShapeSimpleHorizontal(text,size,script,maxLayoutWork,out layoutWork)` 限制0..1000000查找工作量；只报告成功的OpenType/legacy lookup扫描，输入/轮廓/分配需调用方另计。旧重载保留原语义和1000000限制。
- 最终writer再次整形的扫描/UVS解析另行计费，不误用测量字体的缓存。Build验证失败不会开始流输出；底层目标流发生I/O失败仍不承诺事务写入。
- **不是**复杂整形、BiDi、marks、ccmp/locl、上下文、任意语言、字体回退、富文本/表格整形、竖排、归一化或完整Java布局等价。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-layout/src/main/java/org/ofdrw/layout/element/TxtGlyph.java` 按Java char构造字形，`Paragraph.java` 提供段落接口；本项是显式.NET整形与现有分页的集成，不声称上游已有同名整形段落API或已完成模块。

## 实际验收

6专项通过；预算修正后的全套1686通过、0失败，23普通发布检查通过。随后在同一产品代码上补1024映射边界和负advance断言，专项重跑6/6。独立FontTools4.61.1/HarfBuzz10.2.0核验16行字形/簇/位置与度量；38次发布CLI、15PDF页、18组Native/RSVG/Cairo各自同后端像素零差。pypdf6.10.0核对PDF原文，Pillow12.3.0比较像素。独立控制OFD的坐标由HarfBuzz和FontTools重算，不复制产品坐标充作参考。不是跨后端零差或全视觉通过。

初始专项错把带-10 XPlacement的V宽度写为5.5而非5.6；首轮独立探针误把CLI默认4.5mm当API样例8mm分页。原日志/探针保留在紧凑证据，依据独立度量修正测试预期，未改变输入、产品坐标或像素阈值。主会话资源审查补足writer独立UVS解析预算后重跑全套。独立工具与主会话审查，不冒称第二个AI审查。

```sh
# 原环境先 source /tmp/ofdrw-env42.sh；其他获准环境见handoff SETUP
# 每个SDK调用前显式 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
OFDRW_TEST_ASSET_DIR=/tmp/new-shaped-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/new-shaped-tests.xml --class ShapedFlowTests
python3 scripts/acceptance.py --work-dir /tmp/new-acceptance
python3 scripts/acceptance_shaped_flow.py --published /tmp/new-acceptance/published --assets /tmp/new-acceptance/assets --work-dir /tmp/new-shaped-control --dotnet-root /path/to/dotnet
```

[中文样例及许可](../samples/documents/shaped-flow/README.md)、[原始紧凑证据](verification/increment-230-shaped-flow.json)。产品仅BCL；上述独立工具不属于产品依赖。旧严格视觉失败、NOT_VERIFIED非验签、冷启动EROFS、HTML管理员限制、Actions未知、Windows/macOS/GUI/PDFUA/广泛互操作未验均保持。
