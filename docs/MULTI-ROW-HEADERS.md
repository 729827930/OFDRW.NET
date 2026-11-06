# 多行重复表头

后续251已推进字体层一对多簇与分解重组；最终多字形簇的OFD表示仍未完成，见[新边界](DECOMPOSITION-CLUSTERS.md)。

`FlowDocument.AddTableWithHeaders(rows, weights, style, headerRows, padding)`和`AddStyledTableWithHeaders(rows, weights, style, headerRows, padding, rowFlow)`支持0–16个前导表头行，且不能超过源行数。0表示不重复表头；旧AddTable/AddStyledTable的repeatHeader布尔入口保留，继续对应0/1行，原签名保留；字符串AddTable的0/1行字节对照测试通过，其他旧表格由全套回归覆盖。

表头按源顺序整组绘制，在每个表格续页的正文或正文分片前完整重复。整行模式预留整个表头加首个正文行；正文RowSpan模式预留表头加首个连接行组；SplitOversizedText/Content模式预留表头加完整行/图片单元。表头不会拆分，整组过高或无法与一个必要正文单元同页时明确拒绝，不裁剪或丢弃内容。仅表头的表格允许一页输出；不会反复生成空续页。

支持表头ColumnSpan、富文本、Content图文和已支持的简单整形；表头单元格RowSpan必须为1，暂不支持表头内纵向合并。正文RowSpan仍按既有连接组整页放置，不能跨页；两个split模式仍拒绝正文RowSpan和非零MinimumHeight。每行的FlowLine.Row/Column保留原逻辑索引，Header=true包含初次出现和所有重复；分片追踪中的表头标记同样覆盖整个表头组。工作、页数、文字/图片、生成对象与分片预算继续计算每次重复输出，不提高上限。

这是既有显式.NET表格适配器的扩展。固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的`ofdrw-layout/.../element/Div.java`和`.../element/canvas/Cell.java`提供布局/单元格基础，不能据此把本API说成完整Java Table移植。固定OFD不保存可恢复的表格树。

```csharp
flow.AddTableWithHeaders(rows, new double[]{1, 1}, new TableTextStyle(font, 4), headerRows: 2);
flow.AddStyledTableWithHeaders(cells, new double[]{1, 1}, new TableTextStyle(font, 4),
    headerRows: 2, rowFlow: TableRowFlow.SplitOversizedContent);
```

独立Python用FontTools字形度量构建四页分页计划，逐项核对表头顺序、每行文本/索引、基线、框和网格边界；独立坐标控制用于原生/RSVG/Cairo零差对照，并做真实PDF原文、旋转和合并。外部样例为普通矩形文字表；跨行组和图文分片由专项及全套产品测试覆盖，不扩称独立外部验收所有组合。

```sh
# SDK环境先按HANDOFF配置；原环境env42、既有Home、禁证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-header-acceptance
python3 scripts/acceptance_multi_header_table.py --published /tmp/ofdrw-header-acceptance/published \
 --assets /tmp/ofdrw-header-acceptance/assets --work-dir /tmp/ofdrw-header-reference \
 --dotnet-root /absolute/path/to/dotnet-sdk
```

本轮未实现ccmp一对多分解：当前TextGlyphMappings拒绝count-changing多字形映射，直接加入会重复源文或破坏搜索/换行，须先设计端到端簇模型。旧严格视觉/参考解码/77PDF字节失败，以及NOT_VERIFIED、冷启动、HTML、CI和跨平台未验边界保留。[中文样例](../samples/documents/multi-header-table/README.md) · [实际验证](verification/increment-250-multi-row-headers.json)。
