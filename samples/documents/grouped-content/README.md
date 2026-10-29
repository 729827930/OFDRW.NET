# 分组矢量与单叶注释样例

`source.ofd` 为两页自生成中文、PNG、可复用矢量及三种独立注释：矩形、图片、文字。矢量 Content 有三个透明 PageBlock；三个 Appearance 分别有3/2/2个。`edited.ofd` 是复制、90度旋转及裁剪后的三页版本。正文和可见注释导出为矢量/可搜索 PDF；附件须显式同意嵌入。分组没有自己的坐标、样式或透明度。

这组有限行为已在 Debian13 linux-x64/.NET10.0.14 的独立发布目录执行。完整视觉兼容仍未通过；旧 Splash、原生 TTF、Cairo 及 Java AWT 差异保留。没有 Windows/macOS、GUI 点击或 PDF/UA 验收。

在仓库根目录执行，所有输出路径必须尚不存在：

```bash
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/user-cli
artifacts/user-cli/Ofdrw.Cli inspect-composites samples/documents/grouped-content/source.ofd
artifacts/user-cli/Ofdrw.Cli inspect-annots samples/documents/grouped-content/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf samples/documents/grouped-content/source.ofd artifacts/grouped-source.pdf --flatten-annotations --embed-attachments
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/grouped-content/page-plan.json artifacts/grouped-edited.ofd samples/documents/grouped-content/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/grouped-edited.ofd artifacts/grouped-edited.pdf --flatten-annotations --embed-attachments
artifacts/user-cli/Ofdrw.Cli edit-annots samples/documents/grouped-content/leaf-plan.json artifacts/grouped-leaf.ofd samples/documents/grouped-content/notes-only.ofd
artifacts/user-cli/Ofdrw.Cli create-grouped-sample artifacts/grouped-simple.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/grouped-simple.ofd artifacts/grouped-simple.pdf --flatten-annotations
```

Windows 应使用相应 `.exe`，这些 Windows 命令未实测。可给 `create-grouped-sample` 最后追加自己有使用权、含所需汉字的字体文件；本仓测试字体的许可和来源见 `tests/Ofdrw.Tests/Fixtures/LayoutFont`。此命令生成模板复用的向量分组及分组注释，`simple.ofd/pdf` 是无字体版本。

`notes-only.ofd` 是显式移除导航、附件引用后的编辑测试范围，原始文档保持不变；底层旧载荷可能仍在包内，不是脱敏。叶注释编辑器继续拒绝带导航/附件的完整文档；普通页面编辑保留它们。`leaf-plan.json` 演示三类更新、移动和增加一层组。`edit-annots` 的 `wrap-blocks` 需要 `Id` 与1..8的 `Depth`；`unwrap-blocks` 显式去掉全部结构组，保持叶身份。复杂/多叶注释、组变换/样式/透明度、嵌套 Composite 和带签章编辑均拒绝。

原文件/输出/预览/计划的 SHA-256 在 `manifest.json`。样例与代码为 MIT；嵌入字体来自已核 OFL 测试子集，字体许可未被 MIT 取代。详细范围和实际失败见 [增量34](../../../docs/INCREMENT-34.md)。
