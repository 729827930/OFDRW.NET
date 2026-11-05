# 中文异体字富文本与表格

此前显式 `AddVariationParagraph` 可保留 Unicode variation sequence，但放进带颜色、字号或下划线的富文本及表格后，默认按普通文字处理而拒绝选择符。现在 `FlowSpan.UnicodeVariations=true` 把同一有界能力接到共享富文本排版路径。

```csharp
var span = new FlowSpan("一\U000E0101A\uFE00", Font: 1, Size: 5, LetterSpacing: .2)
{
    UnicodeVariations = true,
    Underline = new FlowUnderline(.8, .2)
};
flow.AddRichParagraph([span], new ParagraphStyle(1, 5));
// 表格：FlowTableCell.Spans 或 FlowCellBlock 的富文本内容使用同样的 span。
```

必须显式提供有该 cmap14 序列和允许嵌入的字体；未声明序列、缺字、孤立选择符或复杂脚本拒绝，不做系统字体替换。基础字和选择符必须在**同一个 span** 内，不能把字符拆成两个样式范围。默认 `false` 和原构造器保持。

## 实际支持

- 富文本段落、盒式/定位富文本、`FlowTableCell.Spans` 及富文本单元格内容共享同一解析、布局和输出路径。
- 按选定字形的 advance 和轮廓计算行宽/行高，不把基础字和选择符拆行；字号、颜色、下划线、Integrity、对齐、既有孤行控制与分页保持。
- `LetterSpacing` 对每个输出簇增加一次，包括最后一个；不是对选择符再加一次。没有选择符的启用路径保留原始包字节。
- 源 UTF16 和映射保留，`CGTransform` 以每个实际 TextObject 的原文范围为基准；`DeltaX` 的有效前缀寻址转换后的输出字形，余下来源槽写零。
- 定位富文本用选中字形轮廓和分别序列化的原点/字距做精确边界检查，不以基础字的轮廓替代；仍拒绝无法完整放进调用方矩形的内容。
- 重复表头重复绘制并计入既有输出预算；输入字体/标量/工作、输出字形/对象/装饰、行页及表格上限仍有效，每个含异体字的 TextObject 最多1024映射。

CLI `layout-rich` 接受 span 属性：

```json
{"text":"一󠄁A︀","unicodeVariations":true,"letterSpacing":0.2}
```

需要完整计划及显式字体路径，见 [中文表单样例](../samples/documents/rich-variations/README.md)。CLI 不新增表格计划语法；表格功能通过现有 C# API 使用。

## 未覆盖

这不是 GSUB/GPOS、连字/字距、组合标记、BiDi 或复杂脚本排版；不是完整 IVD 注册表、字体发现或完整 Java layout 等价。上游固定版本的 cmap14 解析忽略，此为明确 .NET 扩展；上游 Span/TxtGlyph/ParagraphRender 的已有样式和字距规则只用于原富文本基线，不能把新增序列支持说成上游已具备。普通非富文本的表格 Text 属性仍保持原行为，可用单个显式 span 选择该模式。

[独立脚本](../scripts/acceptance_rich_variations.py)用 FontTools 读取真实 cmap14/hmtx，独立核对换行和 UTF16 边界，再读取 OFD 的映射/字距；用独立生成的单字形 XML 控制，核对原生、RSVG、Cairo各自前后像素零差及PDF原文。控制复用已输出的位置，因此页面对照验证映射/发射与编辑传播，不冒称独立完整布局证明；布局另由 FontTools 数值验证。独立工具核验和主会话审查不等于第二位AI审核。结果见 [验证记录](verification/increment-220-rich-variations.json)，既有严格失败和未验平台保持。
