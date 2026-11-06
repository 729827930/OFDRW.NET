# 超高图文表格行分页

后续250已加入多行重复表头，见[统一范围](MULTI-ROW-HEADERS.md)；旧默认0/1行入口和失败边界保留。

`TableRowFlow.SplitOversizedContent` 让真实表单里的长说明、富文本段落和图片在同一单元格中跨页。CLI `layout-table` 使用 JSON `"rowFlow":"splitOversizedContent"`，图片仍由明确的 `--image` 参数提供，不访问外部资源。

```csharp
flow.AddStyledTable(rows, [1, 2], new TableTextStyle(fontId, 4),
    padding: 1, repeatHeader: true, rowFlow: TableRowFlow.SplitOversizedContent);
```

- 默认 `Whole` 不变；原 `SplitOversizedText` 仍拒绝图片与 Content，旧构造器和重载保持兼容。
- 能放入新页正文区的行仍整行移动；超高行才分段。每列分别消费完整文字行或完整图片，不重复短列内容，不裁切或缩放图片。
- 单元格可以是普通文本、rich spans、图片，或显式 `Content` 块流；继承既有字体、样式、UVS、下划线和源文字语义，不增加复杂整形。
- 每个块的 `After` 跟随该块最后一行或图片，最后一块也保留；不会拆成只有间距的空片段。单个完整单位连同 After、表头与 padding 放不下新页时明确拒绝，不能忽略间距“挤进去”。
- 重复表头始终完整，允许其已有图文块；重复图片计入输出图片数量、像素与工作预算。每个片段重画网格与 padding，垂直对齐在本片段内部计算。
- 支持 `ColumnSpan`，拒绝 `RowSpan != 1` 和非零 `MinimumHeight`。不支持嵌套表格、行内图片、浮动、跨行组拆分或任意固定高度裁切。
- `FlowResult.TableFragments` 记录原行、页、边界及续接方向；`Lines.ContentIndex` 保留原块序号，文字源 UTF16 区间仍相对于该块。图片没有虚构的文字 trace。
- 失败在 `Build` 完成前不写出文档；图片宽度、行高度和累计输入/输出/工作预算仍检查。流 I/O 本身不扩称事务写入。

固定 Java 上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-layout/src/main/java/org/ofdrw/layout/element/Img.java#split` 明确拒绝拆图片，`Paragraph.java#contentSplitAdjust` 按完整文字行拆分，`Div.java#split` 调整分片边缘。本功能采用完整图片/行的约束，但重复网格、padding 和表格流是明确的 .NET 适配；`element/canvas/Cell.java` 没有同等自动表格流，不能称完整 Java Table 或布局模块等价。

## 验证与复现

先遵守 [环境设置](handoff/SETUP.md)。原环境必须 source `/tmp/ofdrw-env42.sh`、保留已有 CLI Home 并显式禁用开发证书生成。新机器用已跟踪的 `scripts/dev-env.sh`；新克隆 EROFS 阻塞仍未解决。

```bash
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
OFDRW_TEST_ASSET_DIR=/tmp/my-mixed-table/assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/my-mixed-table/tests.xml --class SplitContentTableTests
python3 scripts/acceptance.py --work-dir /tmp/my-mixed-acceptance
python3 scripts/acceptance_split_content_table.py --published /tmp/my-mixed-acceptance/published --assets /tmp/my-mixed-acceptance/assets --work-dir /tmp/my-mixed-independent --dotnet-root "$DOTNET_ROOT"
```

输出目录须是新目录并预留容量；独立探针需要 FontTools、Pillow、pypdf、已有 RSVG helper 和 pdftocairo，均不是 BCL 产品运行依赖。独立线性规划与 FontTools 度量核对每条文字、图片、片段和网格的坐标，检查实际 PDF 原文和 RGB 图片，再比较 Native/RSVG/Cairo 各自同后端的原始 XML 控制与编辑合并输出。不是跨后端零差，也不是第二位 AI 审查。

[中文样例](../samples/documents/split-content-table/README.md)和[验证记录](verification/increment-236-split-content-table.json)随源码跟踪。LittleCMS 的10项严格失败及其他历史失败继承保留；本功能不改变颜色处理、签名 NOT_VERIFIED 或平台/GUI/PDFUA 未验边界。
