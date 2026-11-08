# 字体子集化只读使用报告样例

由 `tests/Ofdrw.Tests/FontSubsetReportTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | 一个页面 + 一个首层模板；引用两个嵌入字体（CJK 文本与 shaped `AV`），用于只读字形使用统计 |
| `report.json` | `FontSubsetReport`：页面/模板/TextObject/标量计数、逐字体 glyphCount/usedGlyphCount/usedUnicodeScalars/missingGlyphScalars、CFF 与嵌入标志；`ReadOnly=true`、`SubsetWritingSupported=false` |
| `broken-font.ofd` | 文本引用未声明字体 ID；`inspect-font-subset` 应显式拒绝 |

## 范围与限制

只读统计：不写字体、不重映射、不裁剪、不改文档；范围仅页面+首层模板；不含注解/Composite/系统字体。`MissingGlyphScalars` 仅为 cmap 0 诊断，不是渲染/可见性结论。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_font_subset_report.py --published artifacts/published --work-dir artifacts/font-subset-acceptance --dotnet-root "$DOTNET_ROOT"
```
