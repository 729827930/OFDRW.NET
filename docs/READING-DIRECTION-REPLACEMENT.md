# 沿阅读方向重新测量替换文字

`OfdEditor.ReplaceTextCodesAlongReadingDirection(page, objectId, texts)` 显式替换一个原始正文 TextObject 的全部 TextCode。调用方可改变每段文字长度；原段数、X/Y 基线、空段锚点继承、字体、样式、CTM、ReadDirection 和 CharDirection 保持。新 DeltaX/DeltaY 由字体和方向重新生成。

适合更改表单竖排栏名、反向文字或旋转字形字段。默认 `ReplaceText`/`ReplaceTextCodes` 的原拒绝行为不变；要逐字保留原位置仍用 `ReplaceTextCodesKeepingPositions`。三者不是自动互相替代的模式。

```csharp
using var reader = OfdReader.Open("source.ofd");
new OfdEditor(reader, modificationDate: new DateOnly(2026, 11, 5))
    .ReplaceTextCodesAlongReadingDirection(1, new OfdId(42), ["中文表单"])
    .Write("edited.ofd");
```

CLI 使用 `inspect-objects` 取得当前正文 ID，再调用：

```json
{"modificationDate":"2026-11-05","operations":[
  {"action":"replace-reading-text","page":1,"object":42,"texts":["中文表单"]}
]}
```

```sh
Ofdrw.Cli edit-ofd plan.json edited.ofd source.ofd
```

## 固定上游依据与编辑语义

上游基线 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：
`ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas/TextMeasureTool.java` 的 `measureWithWith`/`offset`。

- 四种阅读方向与四种字形方向独立，共16种组合。阅读方向决定新 Delta 的轴和正负。
- 两轴平行时采用 cmap/hmtx 字形宽度×字号×HScale；两轴垂直时采用字号。
- 两轴平行但朝向相反时，间距采用后一字的宽度；不总是采用前一字。
- 本编辑入口保留已有字形基线，不套用 Canvas 输入定位点的首字偏移或对齐修正。上游原 Java 源执行仅对照间距，不能称为整个编辑器 Java 等价。
- Unicode 按标量计数，支持已嵌入字体中的普通 Latin/Han，包括补充平面汉字；不是上游 Java UTF16 char 计数的逐码元等价。空段仍可更新后续段继承的锚点。
- 原 DeltaX/Y 会在长度、语法、有限值及展开预算检查后被替换；新间距不保留原自定义微调。输出非活动轴不写 Delta 属性。

## 拒绝边界

只编辑单一来源页的直接正文文字，模板和批注不在选择范围。仅支持填充、不描边的有界嵌入轮廓字体；不支持 CGTransform、Clip、动作、复杂整形、竖排替代字形、变体选择符、组合附加符、BiDi、系统字体回退、字距对、自动换行、缩小字号或脱敏。

所有新字位及保守字形控制点必须落在原 Boundary 和当前页面裁剪视口中；实际不可见性不被推断。CTM 必须有限、有界且非奇异。检查的是实际字位和轮廓，不承诺保留末字之后的排版推进空白。已有对象文字编辑后需要 Build/reopen 才可再次调用本入口，混合来源页面也要先重建。

采用现有 EditLimits：默认4096 UTF16单位、256段、字体字节/数量、操作次数/工作量上限；源 Delta 最长65536字符、最多展开16384项，先检查再使用。失败不提交内容，但已消耗的操作、工作量和字体保留继续计费。CLI 拒绝时不创建输出、不覆盖已有文件；这不是对任意输出流 I/O 的事务保证。

## 验证与复现

原环境按 AGENTS.md 使用 env42；其他机器按 `docs/handoff/SETUP.md`。不生成开发证书。

```sh
dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/reading.xml --class ReadingDirectionReplacementTests
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-reading-new
python3 scripts/acceptance_reading_replacement.py \
  --published /tmp/ofdrw-reading-new/published --dotnet-root "$DOTNET_ROOT" \
  --assets /tmp/ofdrw-reading-new/assets --font tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf \
  --upstream /path/to/readonly-pinned-ofdrw --work-dir /tmp/ofdrw-reading-reference-new
```

产品只依赖 .NET/BCL。独立探针需要 FontTools、Pillow、pypdf、Java JDK、Poppler 和现有 RSVG 测试工具；缺工具应记录未验证，不安装或绕过限制来制造通过。探针对固定上游三份 Java 源记录哈希；FontSetting 由测试桩提供 FontTools 宽度，只验证 TextMeasureTool 的间距算法。独立 XML 对照与产品分别导出 PDF、原生及 SVG，同后端采用原零容差。

[本轮具体结果](verification/increment-243-reading-replacement.json) · [中文样例](../samples/documents/reading-replacement/README.md)。旧参考解码、LittleCMS、HarfBuzz、跨后端视觉失败及旧77 PDF字节差异均不因本功能改变；平台、HTML、密码学和完整14模块等价仍未完成。
