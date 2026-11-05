# 中文长单元格表格分页

虚构中文表单，长说明和跨列长单元格分为7页，保留重复表头、页眉/总页数。`plan.json` 可用 layout-table 和仓库 LayoutFont 重建 `source.ofd`；`source.pdf` 是转换结果，`flow.json` 记录源行列和片段。`edited.ofd` 将第一页旋转90度，`merged.ofd/pdf` 合并旋转第一页及原最后一页；`preview.png` 为第一页原生预览。

由 `SplitTableTests.Documents` 重建，无真实业务信息。示例文本/计划为本项目MIT，内嵌中文字体单独适用 [OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。不是完整Java表格等价。

[功能/命令](../../../docs/SPLIT-TEXT-TABLES.md)、[独立证据](../../../docs/verification/increment-232-split-table.json)。
