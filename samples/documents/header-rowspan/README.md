# 表头纵向合并样例

由 `tests/Ofdrw.Tests/HeaderRowSpanTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | 多页中文报表：前 2 行表头，标题单元格 `RowSpan=2`/`ColumnSpan=2`，Content 块流“中文表单/表单”；正文 16 行重复 |
| `source.pdf` | 扁平 PDF；每个表格页重复合并表头一次，正文顺序保持 |
| `page-1.svg`… | 每页静态 SVG（2ppm） |
| `page-1.png` | 200×160 原生预览 |
| `flow.json` | `FlowResult` 页数与行轨迹（含 Header/Row/Column 原逻辑索引） |

## 范围与限制

表头带内纵向合并；每页只绘制一次；跨入正文行、split 模式 RowSpan、表头带超高均明确拒绝。
正文 RowSpan 仍按既有整页连接组放置；完整 Java 表格/Div 分页语义与任意嵌套表格未实现。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_header_rowspan.py --published artifacts/published --work-dir artifacts/header-rowspan-acceptance --dotnet-root "$DOTNET_ROOT"
```
