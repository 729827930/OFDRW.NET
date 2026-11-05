# 中文型号表格与简单整形

虚构的两页中英文表单：中文项目/说明，含AV配对定位与office连字的英文内容，以及Content块样式覆盖。保留重复表头、页眉/总页数和块内源区间。`ShapedTableTests.Documents` 可重建；`edited.ofd`旋转第一页，`merged.ofd/pdf`选取旋转第一页和原末页。

```bash
Ofdrw.Cli layout-table plan.json rebuilt.ofd /path/to/SinglePosition/mixed.ttf /path/to/LayoutFont/OfdrwLayoutCJK-Regular.otf
Ofdrw.Cli convert-pdf rebuilt.ofd rebuilt.pdf
```

输出文件须不存在。Latin字体是本项目MIT矩形诊断字形，用于精确验证连字和定位，不是普通排印字体；[来源与生成器说明](../../../tests/Ofdrw.Tests/Fixtures/SinglePosition/README.md)。中文内嵌字体另适用 [OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。示例文本与计划为本项目MIT，无真实业务数据。

[功能范围](../../../docs/SHAPED-TABLES.md)、[验证证据](../../../docs/verification/increment-237-shaped-table.json)。不是复杂整形、完整Java表格等价或跨后端视觉通过。
