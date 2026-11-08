# TrueType 字形子集写入首版样例

由 `tests/Ofdrw.Tests/TtfSubsetterTests.cs` 的 `Samples` 用例生成；同提交/SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `subset.ttf` | 对跟踪 fixture `Fixtures/Composition/overlap-wide.ttf` 的子集结果：保留 glyph ID、cmap/hmtx/全部非 glyf/loca 表原样；未使用字形（1,4..11）写成空轮廓，保留 glyph（0,2,3）轮廓逐点一致；重建 sfnt 目录校验和与 `head.checkSumAdjustment`（1568→1364 字节） |
| `report.json` | `TtfSubsetResult` 摘要与 used glyph ID 列表 |

## 范围/限制

仅 TrueType（glyf/loca）；CFF/OTTO、TTC/OTC、集合字体与**需要保留的复合字形**显式拒绝；不重排 glyph ID、不裁剪 cmap/hmtx、不重算 hinting/OS/2、不修改 OFD 文档（OFD 包替换为下一轮）。这不是完整字体子集化，也不是 PDF/A 或 OFD-A 字体合规结论。

## 独立核验

`scripts/acceptance_ttf_subset.py`：独立解析 sfnt 表目录/校验和与整字体校验和，FontTools 校验 glyphCount/cmap/hmtx 不变、used 轮廓逐点相同、未用字形为空。
