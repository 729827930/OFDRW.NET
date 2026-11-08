# TrueType 字形子集写入（首版）

## 上游依据

固定提交 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的字体解析/嵌入字体模型是现有 `SfntFont` 与资源解析依据。本轮新增 `Ofdrw.Font.TtfSubsetter`，真实生成新的 TrueType 字体字节。

## API

```csharp
TtfSubsetResult TtfSubsetter.Subset(ReadOnlySpan<byte> font, IEnumerable<ushort> usedGlyphs, TtfSubsetLimits? limits = null);
// TtfSubsetResult(FontBytes,GlyphCount,KeptGlyphs,RemovedGlyphs,OriginalBytes,NewBytes)
```

## 实际行为

- 仅接受 TrueType-outline sfnt（`0x00010000`/`true`）；CFF/OTTO、TTC/OTC、非 sfnt 字节显式拒绝。
- 保留 glyph ID 与 glyph 顺序：**不重排、不重编号**；要求/复制 `glyf`/`loca`/`head`/`maxp`/`hmtx`/`cmap` 及其余全部表。
- 未使用字形写成空轮廓（`loca[i]==loca[i+1]`），已使用字形（以及 glyph 0）原始数据逐字节保留；每个保留轮廓按 4 字节对齐重写。
- 重写 `loca`（保持原 short/long 格式）、`glyf`；重算表目录 checksum、`head.checkSumAdjustment`，保持 sfnt 版本与表顺序。
- 边界：输入 ≤32MiB、glyph ≤65535、used ID 必须在 glyphCount 内、loca 单调/extents 在 glyf 内、短格式偏移不超过 131070；任何越界/截断/重复表/非法签名显式拒绝。
- **复合字形（numberOfContours<0）若需保留 → 拒绝**（组件闭包未实现）；未使用的复合字形会被清空，不引用组件。

## 明确不覆盖

不写回 OFD 包（下一轮）、不裁剪 cmap/hmtx、不重映射 glyph、不重算 OS/2/hinting、不做 CFF 子集、不做字体授权/嵌入权限再判定、不做 PDF/A/OFD-A 合规；复合字形闭包、TTC 提取后再子集、可变字体实例化均未实现。

## 验证

- `tests/Ofdrw.Tests/TtfSubsetterTests.cs`（5 专项）
- `samples/documents/ttf-subset/`
- `scripts/acceptance_ttf_subset.py`（独立 sfnt/checksum + FontTools 轮廓/映射/度量核验）
- `docs/verification/increment-270-ttf-subset.json`
