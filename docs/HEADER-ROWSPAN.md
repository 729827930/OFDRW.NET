# 表头纵向合并（Header RowSpan）

## 背景与上游依据

多行重复表头（250）已支持 0–16 个前导表头行、ColumnSpan、富文本/Content/图片单元，但表头单元格 `RowSpan` 必须为 1——真实中文报表常见“标题单元格跨两行表头”的纵向合并。本轮补齐**表头带内**的纵向合并。

固定上游 `ofdrw/ofdrw@cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-layout`（`Div`/`Table`/`Cell` 布局基础）提供单元格布局模型参考；本移植只实现显式、有界的 .NET 表格适配器子集，**不声称完整 Java Table/Div 等价**，OFD 固定页面不保存可恢复的表格树。

## 支持范围（本轮）

- `AddTableWithHeaders` / `AddStyledTableWithHeaders` 的表头单元格允许 `RowSpan>1`，条件：
  - `行号 + RowSpan <= headerRows`（**必须完全落在前导表头带内**，不能跨入正文行）；
  - 与 ColumnSpan 组合占用逻辑网格，不得重叠、不得留下未覆盖列；
  - 行高由跨行内容与各覆盖行独立内容共同决定，跨行单元 `MinimumHeight` 参与约束。
- 重复表头按**合并后的表头组**绘制：跨行表头单元格每页只绘制一次，表头背景覆盖整个合并行高，正文行从 `headerRows` 之后继续分页。
- 表头单元格可同时使用 ColumnSpan、富文本 Spans、Content 块流、图片与垂直对齐；跨行表头内容放不下整页时明确拒绝（不裁切、不丢内容）。
- 每行 `FlowLine.Header=true` 与原始逻辑 `Row/Column` 保持不变；正文 RowSpan 的既有无分页连接组行为不变。

## 明确拒绝/未覆盖

- 表头单元格跨入正文行（`row+RowSpan>headerRows`）→ `NotSupportedException`。
- 表头行未覆盖所有逻辑列、跨行重叠、RowSpan 超过 16 或总行数 → `ArgumentException`。
- `SplitOversizedText`/`SplitOversizedContent` 仍拒绝任何 RowSpan 与表头跨界（split 模式表头合并为后续独立增量）。
- 表头带高度超过一页、表头+首个正文组超过一页 → 明确拒绝，不拆分/不截断。
- 正文 RowSpan 仍要求连接行组整页放置，不能跨页拆分；完整 Java 表格/Div 分页语义、复杂整形与任意嵌套表格仍未实现。

## 验证

- `tests/Ofdrw.Tests/HeaderRowSpanTests.cs`（7 专项：边界/重复/内容与 MinimumHeight/富文本与图片/PDF 旋转合并/旧输出确定性/中文样例）
- 独立 `scripts/acceptance_header_rowspan.py`（Python ZIP/XML + PDF/SVG 重生成字节 + Pixel/Pillow）
- `samples/documents/header-rowspan/`
- `docs/verification/increment-258-header-rowspan.json`
