# 字体子集写回 OFD 包（第一版）

## 依据

在 270 的 `TtfSubsetter` 与 268/269 的 `ReadFontSubsetReport` 之上，新增 `Ofdrw.Tool.OfdFontSubsetter`，把实际子集字体写回 OFD 包。固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的字体资源/FontFile 声明结构沿用既有 reader。

## API 与 CLI

```csharp
OfdFontSubsetResult OfdFontSubsetter.Build(OfdReader reader, int documentIndex = 0, OfdFontSubsetLimits? limits = null);
// CLI: subset-fonts input.ofd new.ofd [one-based-document-number]
```

`OfdFontSubsetResult` 包含替换/跳过的字体数、原/新字体字节数、逐部件 `OfdFontSubsetPart(PartPath,OriginalBytes,NewBytes,UsedGlyphs,Replaced)` 与新 `OfdPackageBuilder`。

## 实际行为

- 使用只读报告聚合的字体数据路径/face 与 `UsedGlyphIds`（报告新增有界字形 ID 列表，总上限 262,144；默认 131,072）。
- 只替换**被页面/模板/Composite/注解文本引用**的 TrueType FontFile 载荷；包内其它部件（含 XML、资源声明、路径、ID、其它字体）逐字节复制。
- 若子集不比原文小，保留原字体并记录 `Replaced=false`；多次引用同一数据路径只替换一次。
- 新包在返回前重新打开并核对文档数与每文档页数；调用方源 reader/源文件不被修改；CLI 写目标使用**不覆盖**语义。
- 显式拒绝：引用 CFF/OTTO、集合字体、需保留复合字形、used ID 越界、输入/输出/字体数超限；不会产生部分输出包。

## 明确不覆盖

不裁剪 cmap/hmtx、不重编号 glyph、不重算 OS/2/hinting、不处理 CFF/TTC/可变字体、不合并/重排资源、不做字体压缩比最优声明；不是 PDF/A 或 OFD-A 字体合规结论。注解/Composite 文本使用会被统计，但相应对象本身不重写（仅字体数据替换，glyph ID 不变故不需要重定位）。

## 验证

- `tests/Ofdrw.Tests/OfdFontSubsetTests.cs`（4 专项）
- `samples/documents/font-subset-package/`
- `scripts/acceptance_font_subset_package.py`（ZIP 部件、FontTools、CLI 文本/像素/PDF/覆盖拒绝）
- `docs/verification/increment-271-font-subset-package.json`

## 272 追加：cmap 裁剪（保留 glyph ID）

- `TtfSubsetter.Subset(..., options: new(PruneCmap: true))`：删除仅映射到被清空字形的编码条目，保留所有 retained glyph 的映射与 glyph ID；重建 format 4/12 子表并重写 cmap 长度/编码记录偏移。
- 不支持格式（如 format 14）、损坏表、或其他子表被裁空 → 显式拒绝；默认 `PruneCmap=false` 保持旧行为。
- `OfdFontSubsetLimits.TtfOptions` 与 CLI `subset-fonts ... --prune-cmap` 接入；仍只替换字体载荷，其他部件逐字节不变。
- 样例 `subset-pruned.ofd`：1568→1188 字节字体、cmap 条目 12→3；`export-text`/240×160 PNG 与原始一致，used A/V 映射不变，未用 B 映射移除。

## 273 追加：glyph 重编号（紧凑子集，第一阶段）

- `TtfSubsetter.Subset(..., options: new(RenumberGlyphs: true))`：glyph0 保留，used glyph 按原 ID 升序映射到新 ID 1..n-1；重写 glyf/loca（强制 long loca）、hmtx（全部 full metrics）、hhea.numberOfHMetrics、maxp.numGlyphs、cmap format4/12（映射到新 ID）、post v3；其余表复制，重算校验和。
- 保留的复合字形、cmap format4/12 之外格式、损坏表、会裁空 cmap 的情况显式拒绝；`SubsetGlyphCount`/`Renumbered` 报告结果；默认关闭。
- CLI `subset-fonts ... --compact-glyphs`；样例 `subset-compact.ofd`：字体 1188→1108 字节、glyphCount 12→3，used A/V 映射到新 ID 1/2，`export-text`/240×160 PNG 与原始一致，CLI 输出与样例一致。

## 274 追加：复合字形闭包

- 保留字形为复合字形时，从 used 出发递归保留其组件（深度≤8、组件总数≤100,000、循环/越界组件拒绝），并对闭合集合统一做清除/重编号。
- 重编号时改写复合字形内的组件 glyphIndex 为新 ID（保留 flags/参数/缩放字节），未重编号时组件 ID 不变；未引用复合字形仍可清空。
- 新增合成 fixture `tests/Ofdrw.Tests/Fixtures/TrueTypeComposite/composite.ttf`（自有生成，非第三方字体）与包样例 `original-composite.ofd`/`subset-composite.ofd`；独立 FontTools 校验组件引用改为紧凑 base 字形，文本/240×160 PNG 与原始一致。

## 275 追加：集合字体 face 提取与子集

- 当被引用字体载荷为 TTC/OTC（`ttcf`）时，先用既有 `SfntFontCollection` 解析并 `ExtractFace(FaceIndex)` 得到独立 sfnt，再走 `TtfSubsetter`；包内将该部件替换为子集后的独立字体（资源声明/路径/ID 不变）。
- 报告中的集合字体必须已有解析出的 face index，否则拒绝；CFF 集合解包后仍由 TrueType writer 拒绝；未匹配 face/损坏/超限显式拒绝。
- 新增自有合成 `tests/Ofdrw.Tests/Fixtures/TrueTypeCollection/collection.ttc` 与 `original-collection.ofd`/`subset-collection.ofd`；独立验收：外层字体从 TTC（880 字节）变为独立 compact sfnt（772 字节、glyph 3），文本/240×160 PNG 与原始一致。

## 277 追加：CFF 等长 CharStrings 清空

- 新增 `CffSubsetter.Cull(font, usedGlyphs)`：仅接受独立 OTTO sfnt；解析 CFF header/INDEX/Top DICT 定位 CharStrings；未使用字形的 charstring 以**等长** `endchar`(0x0E)+0 padding 替换，已用字形逐字节保留，glyph ID/全部偏移/CFF 表长不变；重写 sfnt 表校验和与 head.checkSumAdjustment。
- `OfdFontSubsetter` 对 CFF 字体改用 cull（重编号/cmap 裁剪选项对 CFF 显式拒绝）；包内替换同长度 CFF 载荷（zip 后 118608→约31KB 的实际包大小来自 deflate，不宣称字体字节变短）。
- CFF2/raw CFF/TTC 载荷/损坏 INDEX/DICT/越界 glyph 拒绝；样例 `original-cff.ofd`/`subset-cff.ofd`；独立验收：752 个未用 charstring 被 endchar 填充、used A/B 逐字节不变、文本/240×160 PNG 一致。