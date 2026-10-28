# 单行文本 Watermark：真实中英文与混合注释

这些文件由本项目生成，不含个人数据。`base.ofd` 有中文正文、图片、矩形 Path 和 PNG Watermark 注释；`add-plan.json` 添加两条真正绘制的中英文文本水印，生成 `source.ofd`。`edit-plan.json` 旋转、复制、移动和裁剪为三页 `edited.ofd`；`edited.pdf` 是真实静态展平 PDF，`preview.png` 来自独立 Cairo。文本不只是备注 metadata，也不是全页位图。

从仓库根目录运行，需要 .NET10 SDK。输出放入新目录，已有目标不会覆盖：

```sh
mkdir -p artifacts/text-annotation-demo
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect-objects samples/documents/text-annotations/base.ofd 1
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-annots samples/documents/text-annotations/add-plan.json artifacts/text-annotation-demo/source.ofd samples/documents/text-annotations/base.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect-annots artifacts/text-annotation-demo/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-ofd samples/documents/text-annotations/edit-plan.json artifacts/text-annotation-demo/edited.ofd artifacts/text-annotation-demo/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/text-annotation-demo/edited.ofd artifacts/text-annotation-demo/edited.pdf --flatten-annotations
dotnet run --project samples/Ofdrw.Cli -c Release -- render artifacts/text-annotation-demo/edited.ofd 1 320 400 artifacts/text-annotation-demo/native.png
```

`Font` 必须是**文档**资源中的已内嵌字体 ID。本样例为1；`inspect-objects` 可显示正文用到的 Font，但仅页面资源中的同 ID 不会成为注释字体，也不会系统字体回退。新增/更新使用 `Action: add-text/update-text`，提供完整 `Text/Font/Size/X/Y/Boundary/Color/Creator/LastModDate`；更新另给 `Id`。`X/Y` 是未旋转外观内的毫米基线，`Rotation` 仅0/90/180/270；奇数直角下逻辑文字宽高与外观物理宽高互换。DeltaX 来自真实 cmap/hmtx，字形/完整轮廓/最后 advance 必须放得下，超出时不会自动缩字或换行。

当前仅支持 plain Latin/Han 单行、单 TextObject/TextCode、填充无描边、RGB8及单矩形视口。空白、缺字、组合附加符、BiDi、复杂整形/映射、任意变换、参数和通用外观明确拒绝；ReadOnly 默认 true，样例显式 false。不支持签章。旧 Path-only 查询遇混合内容明确失败，请用 `GetAnnotationAppearances`。正文提取 API 仍只取正文/模板；PDF 展平后的文字按正文→注释顺序保留可搜索 Unicode。

字体来自仓库已核查的 OFL CJK 子集：完整许可为 `FONT-LICENSE.txt`，版权/固定来源/派生记录见 `tests/Ofdrw.Tests/Fixtures/LayoutFont/`。内嵌 OFD 字体字节保留；PDF 使用可见字形矢量 Form 和隐藏 Type3/Unicode，不嵌入原始 OTF 程序，不等于 PDFUA 或屏幕阅读器验收。调用方仍须有字体使用权。

文本新增切片通过15组独立 FreeType 字形/位置门槛和6组真实 RGBA 检查，109条实际流程通过。**这不表示整库视觉验收完成。** 混合样例中的 PNG Splash 边界、旧宽版 Splash、额外原生TTF、Cairo误差2及原Java差异仍记录失败，未改阈值/参考；Windows/macOS/GUI/PDFUA未验。删除、隐藏、裁剪和展平不是脱敏；clip/alpha隐藏的文本仍可能复制检索，资源也可能保留。详见 [增量23](../../../docs/INCREMENT-23.md)。
