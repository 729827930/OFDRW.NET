# 中文图文单元格跨页表单

虚构中文说明、图片、富文本、空块和跨列尾行分为5页。每页完整重复含图片的表头，保留页眉与总页数；短列图片仅出现一次。`flow.json` 保留块内源区间和片段，`image.png` 是本项目生成的2×2 RGB测试图。

`SplitContentTableTests.Documents` 可重建这些文件。CLI：

```bash
Ofdrw.Cli layout-table plan.json rebuilt.ofd /path/to/OfdrwLayoutCJK-Regular.otf --image image.png
Ofdrw.Cli convert-pdf rebuilt.ofd rebuilt.pdf
```

输出文件必须不存在。`edited.ofd` 将第一页旋转90度；`merged.ofd/pdf` 选取旋转第一页和原末页。`preview.png` 是第一页原生预览。样例/生成器为本项目MIT，内嵌字体适用独立 [OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。

[支持边界](../../../docs/SPLIT-CONTENT-TABLES.md)、[验证证据](../../../docs/verification/increment-236-split-content-table.json)。不是完整Java表格等价或跨后端视觉验收。
