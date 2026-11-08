# 多源字符簇的区域命中（保守子集）

## 背景

252/253 已支持单个 Unicode 标量展开为 2–256 名义字形，以及 UTF16 源长度 ≠ 输出字形数的完整多源字符簇输出/搜索。既有 `GetPageTextInRegion` 只对单源、逐字符可定位的文本返回逐字符区域命中；对“一个 TextCode 承载整段多源簇”的情况继续拒绝，因为**不能把输出字形之间的间距当成源字符坐标**。

本轮新增保守的区域查询面，不伪造逐字符坐标：

```csharp
IReadOnlyList<TextClusterRegionHit> OfdReader.GetPageTextClustersInRegion(
    int pageNumber, Box region, int documentIndex = 0,
    bool includeTemplatesAndComposites = false, TextRegionLimits? limits = null);
```

## 语义（有界、保守）

- 仅对**完整不等计数多源簇**生效：单个 `TextCode` 承载整段源文本，`CGTransform` 的 `CodePosition=0`、`CodeCount=TextCode UTF16 长度`、`GlyphCount>=2` 且 `GlyphCount != CodeCount`（2..256 源单位、2..256 字形）；已有 `TextGlyphMappings` 校验要求名义横向定位、显式 X/Y、`DeltaX` 每字形间隔、`DeltaY=0`。
- 命中判定只使用**簇的源基线原点**（TextObject Boundary + TextCode X/Y 经 Object CTM 变换到页面坐标）与半开矩形区域：`x∈[region.X, region.X+Width)`、`y∈[region.Y, region.Y+Height)`。
- 命中返回**整簇一次**：`Text`=完整源文本、`Baseline`=源原点、`Utf16Length`、`SourceScalarCount`、`GlyphCount`；**不返回**逐字符基线，也不使用字形度量/输出位置推断源坐标。
- 模板/复合对象仅在显式 `includeTemplatesAndComposites:true` 时参与，结果标记来源与模板实例。
- 限制沿用 `TextRegionLimits`（对象/TextCode/标量/命中/快照/输出预留/工作预算）；失败在分配结果前拒绝。

## 明确拒绝

- 等计数映射簇（`CodeCount==GlyphCount>1`）：源/输出对应关系存在多义，区域归属不明确 → `NotSupportedException`（不做猜测）。
- 非水平文本（CharDirection/ReadDirection ≠ 0）、缺失显式 X/Y、非完整文本或非整簇映射、`GlyphCount<2`、`GlyphCount==CodeCount`、源长度 >256、重复/重叠 CGTransform、非法 DeltaX/DeltaY：沿用既有 `TextGlyphMappings`/区域校验拒绝。
- 命中只按源原点，不按可见墨迹包围盒；区域覆盖字形但不覆盖源原点时不命中（保守行为，文档明确）。

## 未验证

不是 OCR、可见性推断、脱敏或 PDF/UA 保证；未运行 Java 整包，不声称复杂整形/非名义定位/等计数歧义已支持；旧视觉/参考失败、冷启动/CI/跨平台边界保持 `NOT_VERIFIED`。

## 证据

- `tests/Ofdrw.Tests/ClusterRegionTests.cs`（6 专项）
- `samples/documents/cluster-regions/`
- `scripts/acceptance_cluster_regions.py`
- `docs/verification/increment-259-cluster-regions.json`
