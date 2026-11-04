# 固定位置的有界多行文字

`FlowDocument.AddPositionedParagraph(text, style, content)` 与
`AddPositionedRichParagraph(spans, style, content)` 在当前生成页面的绝对毫米矩形
内测量并换行，适合表单的固定文字区域。它们生成新文档，不直接修改已有 OFD。

```csharp
var flow = new FlowDocument(new FlowPage(120, 90, 10, 10, 10, 10));
var font = flow.AddFont("Caller licensed", licensedFontBytes);
var fixedStyle = new ParagraphStyle(font, Size: 4, After: 0, KeepTogether: true);
flow.AddParagraph("中文", new ParagraphStyle(font, Size: 3, After: 0));
flow.AddPositionedParagraph("中文测试\nOFD", fixedStyle, new Box(60, 25, 40, 25));
flow.AddParagraph("中文", new ParagraphStyle(font, Size: 3, After: 0));
flow.Build().Package.Write("new.ofd");
```

矩形是**内容区域**，相对于物理页左上角，不是 body/margin 相对坐标。正宽高
至少 .001 mm，整个区域必须在页面内，可以位于既有页边距中。没有边框、背景、
padding、任意旋转、自动缩放或隐式裁剪。定位段落不推进正文 y，下一普通段落
接着原位置排版；按调用顺序绘制，可能覆盖先前正文或页眉页脚。尚无当前页或
显式分页待处理时才打开一页；当前 body 恰好已满仍在当前页定位，不据此换页。

必须显式 `KeepTogether=true`、`Before=After=0`、`OrphanLines=WidowLines=1`。
其他分页/外边距设置明确拒绝，不静默忽略。整个段落必须在框内完整放下，溢出
宽度或高度拒绝，不转移到另一页、不省略尾行。空文字仍保留一个测量空行，
末尾硬换行也产生空行，与现有流式排版一致；不插入假字符。

沿用显式内嵌字体、未整形 Latin/Han、水平 Left/Center/Right、首行缩进、跨 span
共享基线、字距、Integrity 和 Placeholder 规则。富文本输入在加入时快照。
定位富文本暂拒绝 Underline，因为原有装饰实现的边界检查绑定正文 body；不
假称其已支持页边距内的定位。缺字、复杂整形/BiDi/组合字符继续明确拒绝。

沿用全部 Flow 块、源字符、span、字形、轮廓、行、输出文字对象和工作预算。
先完成换行、全框高度及每行的序列化边界验证，再绘制。独立序列化的 Boundary、
TextCode 锚点、实际 n-1 个 DeltaX 和字号，与源字体控制点包络一起检查；不把
浮点 trace 合计当成 wire 证明。新定位域还要求涉及的数值可经 decimal 严格往返，
例如不能用会在该域舍成 0 的 1e-30 mm 起点或缩进；固定比例整数比较还保留
页边旁的微小项，规划求和和写回不能精确表达时拒绝，而非舍去该项。此限制
不改变旧流式 API。
控制点包络是保守界限，可能拒绝实际曲线墨迹
可放入但控制点越界的输入。没有放宽现有 Flow 或旧视觉验收门槛。

`FlowResult.PositionedParagraphs` 是可选独立 trace，记录页（1-based）、完整块流
索引（0-based，包含显式分页块）、内容矩形和行数。文字行仍在 `Lines` 中，
页眉页脚仍在 `PageTexts` 中。原三参数构造/解构保留；无定位段落时新字段为
null，序列化省略它。既有 `layout-rich` 无定位输入的简短 JSON 输出保持原样。

CLI 在段落增加 `position: {x,y,width,height}`，四字段都必需；`box` 与 `position`
互斥。仍只读取调用者指定的字体与有界 JSON，失败在写文件前拒绝，已有目标
不覆盖。[中文表单输入、OFD/PDF 与命令](../samples/documents/positioned-paragraph/README.md)。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `Paragraph` 四参数
构造、`Div.Position.Absolute`、`SegmentationEngine` 排除绝对段落及
`ParagraphRender` 为语义依据。原 renderer 会舍弃超高行，本实现选择拒绝。
原 Java 的字号/lineSpace 行高与基线不等于本项目的实际字体度量和控制点包络；
不宣称逐行换行/度量/像素等价。Java 仅作为隔离测试参考，使用明确给定且
验证有汉字 glyph 的字体，不作系统字体替代，不新增产品运行依赖。

MIT、实际 Apache 来源 NOTICE 与字体 OFL 保持。原视觉失败、NOT_VERIFIED、
Windows/macOS、GUI、PDF/UA、广泛互操作未验范围不变；本地链不推送部署。

视觉证据分开记录：原 8 像素/mm 全页细字没有满足既定 3×3 纯色 patch 条件，
该 gate 继续为 false。原生预览 1 Mi 像素上限保持，16 像素/mm 全页调用按原
预算拒绝。另用既有编辑器建立包含原文字框且与 body 非空相交的局部观察视口，
在不超过像素预算时做 16 像素/mm 零差内点控制。核对原文档 SHA 不变、视口
前后文字 Boundary、X/Y/DeltaX、字号、颜色和字体字节不变。这些局部控制不
替代原全页失败，也不代表整页视觉验收通过。


Increment154 update: bounded positioned `FlowSpan.Underline` is now supported with exact frame/stroke validation; the earlier blanket refusal is superseded, not the other precision/geometry or historical visual restrictions. See [POSITIONED-UNDERLINES.md](POSITIONED-UNDERLINES.md).
