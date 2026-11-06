# 超高文本表格行分段

后续250已加入多行重复表头，见[统一范围](MULTI-ROW-HEADERS.md)；旧默认0/1行入口和失败边界保留。

图文块流另见显式 [SplitOversizedContent](SPLIT-CONTENT-TABLES.md)；本页旧文本模式的拒绝范围不变。

显式 `TableRowFlow.SplitOversizedText` 使长说明、清单等文本单元格跨页；默认 `Whole` 仍要求整行放入一页。原有 `AddStyledTable` 签名不变，新重载在原有 padding、repeatHeader 之后加必填 rowFlow，以免旧代码传入整数0时重载歧义：

```csharp
flow.AddStyledTable(rows, [1, 2], new TableTextStyle(fontId, 4),
    padding: 1, repeatHeader: true, rowFlow: TableRowFlow.SplitOversizedText);
```

CLI `layout-table` 的 JSON 可加 `"rowFlow":"splitOversizedText"`。省略或 `"whole"` 保持原行为；未知字符串、数值枚举拒绝。字号、间距及坐标单位为毫米。

- 能放入新页正文区的行仍整行移动；只有超出该区域的行分段。
- 重复表头保持完整，剩余空间至少容纳每个未完成单元格的一条完整行才开始片段，避免单独落下表头。单个表头表格允许只画表头。
- 每列独立消费已排好的完整行，不截字形或丢弃源文本。短单元格只出现一次，后续片段相应列为空。
- 支持普通文本、rich spans、显式 UVS、ColumnSpan，沿用现有换行和预算。单行连同表头、padding 放不下则拒绝。
- 每个片段重画边框、padding；Top/Center/Bottom 在片段内部对齐。`FlowResult.TableFragments` 追踪原 Row、页、边界及前后续接；`Lines` 的原行列、源 UTF16 区间不变。
- `RowSpan != 1`、图片、Content 流、非零 MinimumHeight 在 Add 阶段拒绝，失败不提交新 block。**不是图片混排拆分、跨行组拆分或固定高度裁切。** 原 Whole 模式仍支持其已有范围。
- 空行计入分页；重复表头、文本对象、字形、工作和片段预算均有限制。`MaxDecorations` 仍只管下划线，网格命令计入 MaxWork；片段数上限复用 MaxLines。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-layout/.../element/Div.java#split` 会调整分片边缘，`.../element/canvas/Cell.java` 没有同等自动表格行流。这里是明确的 .NET 布局适配，重复边框/padding 不声称等价 Java Div，也不把它算作完整 Table/布局模块完成。

## 复现与证据

先按 [环境指引](handoff/SETUP.md) 设置 SDK。原托管环境必须 source `/tmp/ofdrw-env42.sh`、保持已有 CLI Home 并显式禁用开发证书生成；新机器用仓库 `scripts/dev-env.sh`，冷启动限制仍单独记录。

```bash
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
OFDRW_TEST_ASSET_DIR=/tmp/my-split-table/assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/my-split-table/tests.xml --class SplitTableTests
python3 scripts/acceptance.py --work-dir /tmp/my-split-acceptance
python3 scripts/acceptance_split_table.py --published /tmp/my-split-acceptance/published --assets /tmp/my-split-acceptance/assets --work-dir /tmp/my-split-independent --dotnet-root "$DOTNET_ROOT"
```

路径须全新且空闲空间足够；最后命令需要 FontTools、Pillow、pypdf、现有 RSVG helper 和 pdftocairo，是独立对照工具，不是产品运行依赖。`DOTNET_ROOT` 须是实际 SDK/runtime 根目录。

[中文样例](../samples/documents/split-table/README.md)可直接用 `layout-table plan.json new.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf` 重建。测试还覆盖连续自动换行、不同字号富文本、下划线、UVS、列跨度、空单元格、末尾换行、前置内容、禁用表头、默认字节兼容和异常/预算。

[本轮紧凑记录](verification/increment-232-split-table.json)保存原测试辅助代码失败及修正，不修改旧记录或像素门槛。独立 FontTools hard-line 规划与原始 XML 对照，随后验证 PDF 原文和原生/RSVG/Cairo **同后端**输入对照；不代表跨后端零差、全视觉、跨平台或完整 Java 互操作通过。
