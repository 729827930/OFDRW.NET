# 多源字符簇区域命中样例

由 `tests/Ofdrw.Tests/ClusterRegionTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | 单页文本对象，单个 TextCode 承载非 BMP 多源代码簇 `𠀀V`（UTF16 长度 3、2 个标量、4 个输出字形），不等计数 CGTransform |
| `source.pdf` | 扁平 PDF（可搜索原文一次） |
| `page-1.png` | 200×160 原生预览 |
| `regions.json` | 源基点、CodeCount、GlyphCount 与整簇保守命中记录（`TextClusterRegionHit`） |

## 范围与限制

命中只按源基线原点、整簇返回一次；不会从输出字形间距推导逐字符坐标；等计数歧义、非水平/非名义定位、逐字符簇区域继续拒绝。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_cluster_regions.py --published artifacts/published --work-dir artifacts/cluster-region-acceptance --dotnet-root "$DOTNET_ROOT"
```
