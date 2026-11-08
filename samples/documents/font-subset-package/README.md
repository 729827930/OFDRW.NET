# 字体子集写回 OFD 包样例

由 `tests/Ofdrw.Tests/OfdFontSubsetTests.cs` 的 `Samples` 用例生成；同提交/SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `original.ofd` | 单页、嵌入 `Fixtures/Composition/overlap-wide.ttf`（TrueType），文本 `AV` |
| `subset.ofd` | 仅将字体部件替换为保留 glyph ID 的子集：未用字形空轮廓，其余部件（XML/页面/资源声明等）逐字节不变 |
| `report.json` | `OfdFontSubsetResult` 摘要（替换字体数、原/新字节数、部件路径） |
| `subset-pruned.ofd` | 在 `subset.ofd` 基础上额外裁剪 cmap（`--prune-cmap`）：未用编码映射删除、used glyph 映射/glyph ID 不变；`report-pruned.json` 为其摘要 |
| `subset-compact.ofd` | 进一步 glyph 重编号（`--compact-glyphs`）：保留 glyph 紧凑为 3 个、cmap 重映射、hmtx/post 重写；`report-compact.json` 为其摘要 |
| `original-composite.ofd` / `subset-composite.ofd` | 合成复合字形 fixture 的原始/闭包紧凑子集（组件引用重写）；`report-composite.json` 为摘要 |
| `original-collection.ofd` / `subset-collection.ofd` | 合成单面 TTC 载荷的原始/提取 face 后紧凑子集；`report-collection.json` 为摘要 |
| `original-cff.ofd` / `subset-cff.ofd` | CFF/OTF 等长 CharStrings 清空子集（未用 endchar 填充、used 不变）；`report-cff.json` 为摘要 |

## 独立核验

`scripts/acceptance_font_subset_package.py`：ZIP 部件逐一比对（只允许字体部件变化、非字体部件字节相同）、FontTools 校验 glyph 顺序/cmap/hmtx 不变且存在空轮廓；发布版 CLI 的 `export-text` 文本一致、`render` 240×160 PNG 像素一致、`convert-pdf` 均可生成有效 PDF、`subset-fonts` 输出与样例一致且拒绝覆盖现有目标、源 OFD 字节不变。

## 明确不覆盖

仅替换被文本引用且可由 TrueType writer 处理的 FontFile 数据；CFF/集合字体、需保留复合字形、超限显式拒绝；不裁剪 cmap/hmtx、不重编号、不改资源声明/路径/ID、不做 PDF/A/OFD-A 合规；不声称字体压缩最优。
