# 多段定位文字批注

一个 Watermark 的单个 `TextObject` 现在可含 **2..32 个 `TextCode`**。每段保留自己的 `X`、`Y`、`DeltaX` 和原文字，按 XML 顺序绘制，适用于同字体、同样式的多行中文水印/文字外观。不是自动换行或自动段落排版。

## 实际 API 与流程

- `OfdReader.GetAnnotationAppearances/GetPageAnnotationAppearances` 返回 `MultiCodeTextAnnotation`；已有一个 TextCode 仍返回原 `TextAnnotation`。透明 PageBlock 包装保持 `GroupedAnnotation`，其 `Primitive` 是多段对象。
- `MultiCodeTextAnnotation.Codes` 为只读有序单段视图；每个视图共享注释/图形身份，**不是多个独立对象**。`TextCharacterCount` 统计全部源 UTF16 单位，供合并/组合预算使用，不是可见字形数。
- `MultiCodeTextAnnotation.Parse/Create` 提供核心模型。`Create` 可组合已有 `TextAnnotation.Create` 的结果，要求除 TextCode 外的身份、样式、资源、元数据完全一致；不替调用者分配资源或测量字体。
- 原生预览读取全部段；PDF/SVG仍需显式 `--flatten-annotations`。`inspect-annots` 输出全部 `TextCodes` 的文字、位置与步进；源正文文字提取并不因此包含批注。
- 既有移动/删除批注、包保存、透明分组、裁剪、旋转、等比纸幅适配、复制和合并保留全部段。缩放同时改变所有段的字号、基线和步进，按原坐标规则旋转。对新多段类型省略完全覆盖 Boundary 的冗余视口，避免多一层软遮罩；真正更小的裁剪仍保留。旧单段单位变换输出行为保持。
- 旧 `OfdAnnotationEditor.AddText/UpdateText` 仍是单段 API。对多段对象调用 `UpdateText` 明确拒绝，避免静默丢掉其他段。当前未新增多段高层编辑计划/自动排版入口，可通过已有有界包 XML API提交已测量的多段外观，再由 Reader验证。

```csharp
foreach (var appearance in reader.GetPageAnnotationAppearances(1))
{
    if (GroupedAnnotation.Unwrap(appearance) is MultiCodeTextAnnotation multi)
        foreach (var code in multi.Codes)
            Console.WriteLine($"{code.Text.X},{code.Text.Y}: {code.Text.Text}");
}
```

## 支持与拒绝边界

继承原单段限制：一个内嵌且许可允许的字体，纯 Latin/Han，填充不描边，RGB8颜色与透明度，标准四向旋转、局部矩形视口。每段显式 X/Y，多个字符须精确给出非负 DeltaX；无隐式续写坐标、压缩 g步进、DeltaY、CGTransform、BiDi、组合标记或复杂整形。

每段最多1024 UTF16单位/512标量，每个外观最多4096 UTF16单位/32段；结构4096节点/256KiB字符、原有累计字体/字形/128KiB文字/2Mi工作预算继续约束。所有段，包括隐藏段和最后一段，都必须通过真实字体字形及轮廓/最后 advance适配检查。原系统字体静默替代、缺字、溢出等拒绝不变。

不支持多个不同样式 TextObject、混合图文外观、任意注释类型或完整 Java 等价。不是签章能力，`NOT_VERIFIED`含义不变。

## 上游与验证

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：

- `ofdrw-core/.../text/text/CT_Text.java` 的 `getTextCodes()` 返回有序列表。
- `ofdrw-converter/.../utils/PointUtil.java` 分段读取 TextCode 并从该段 X/Y 开始计算。
- `ofdrw-converter/.../PdfboxMaker.java` 消费全部文字位置。

本轮是现有严格文字批注子集的读取/显示与页面生命周期扩展；没有声称上游所有外观或 API已等价。

`MultiCodeAnnotationTests` 覆盖模型、拒绝、隐藏/末段字体验证、分组、四向/两种缩放、移动裁剪复制合并与中文样例。
独立 `scripts/acceptance_multi_code_annotations.py` 用 Python ZIP/XML把每段拆为普通正文文字对象构造控制，用 FontTools核对字形和名义宽度，pypdf核对真实PDF文字，原生/RSVG/Cairo各自同后端严格零差比较。不是第二AI审查，不是跨后端全视觉验收。

[中文样例](../samples/documents/multi-code-annotations/README.md) · [紧凑证据](verification/increment-241-multi-code-annotations.json)。旧77 PDF冻结字节差异、其他已失败及冷启动/平台/CI未验边界继续见[KNOWN-ISSUES](handoff/KNOWN-ISSUES.md)。

本轮曾实际出现旋转后 Cairo678通道/max116、RSVG2通道/max1的严格失败，冻结输入/PDF在 [PreFix](../tests/Ofdrw.Tests/Fixtures/MultiCodeAnnotations/PreFix/README.md)。独立隔离脚本 `tests/reference/isolate_multi_code_clip.py --work-dir <new-directory>` 仅对哈希绑定的冻结PDF去掉冗余软遮罩调用，原678/max116保持可复现，隔离后Cairo为零差；不是通用删蒙版功能。最终修复结果以紧凑证据为准。

可复现实跑（原环境先source env42；新机器按交接SETUP，始终禁生成证书）：

```sh
export OFDRW_TEST_ASSET_DIR=/absolute/new-assets
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet run --project tests/Ofdrw.Tests -c Release -- /absolute/target.xml --class MultiCodeAnnotationTests
dotnet publish samples/Ofdrw.Cli -c Release -o /absolute/published
python3 scripts/acceptance_multi_code_annotations.py --published /absolute/published --assets /absolute/new-assets --work-dir /absolute/new-probe --dotnet-root /absolute/dotnet-root
```

独立参考需要已有FontTools、Pillow、pypdf、RSVG/Cairo/Poppler；产品本身为纯.NET。精确版本记录在紧凑证据。测试工作目录必须新建，不覆盖冻结失败样例。
