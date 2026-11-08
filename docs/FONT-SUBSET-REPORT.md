# 字体子集化只读使用报告

## 背景与上游依据

上游 `ofdrw-font`/`ofdrw-archive` 的字体子集化需要在保持字形映射的前提下裁剪嵌入字体。本移植当前**不写入任何子集字体**；本轮先补一个有界的只读前置报告，避免把“统计”冒充“子集化”。

固定提交 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的字体解析/嵌入资源模型是现有 `SfntFont`、`ResourceCatalog.ResolveEmbeddedFont` 的依据；本轮不改变字体字节。

## 新增 API 与 CLI

```csharp
FontSubsetReport OfdReader.ReadFontSubsetReport(int documentIndex = 0, FontSubsetReportLimits? limits = null);
# CLI: inspect-font-subset input.ofd [one-based-document-number]
```

- 范围：单文档的**页面 + 首层模板** `TextObject`；**不含**注解外观、Composite 展开、系统字体、PDF/图片文本与未声明资源。
- 逐字体聚合（按解析后的嵌入数据路径 + face index 去重）：
  - `FontId`/`FontName`/`FamilyName`/`FontDataPath`/`FaceIndex`；
  - `IsCff`、`GlyphCount`（来自字体 `maxp`）、`CanEmbedOutlines`（OS/2 嵌入权限的既有解释）；
  - `UsedGlyphCount`（真实 `cmap` 映射与显式 `CGTransform` 字形去重）、`UsedUnicodeScalars`（去重源标量）、`MissingGlyphScalars`（cmap 返回0的标量，仅诊断）；
  - `HasExplicitGlyphTransforms`（该字体文本是否使用 CGTransform）。
- 报告始终 `ReadOnly=true`、`SubsetWritingSupported=false`；不输出任何文本内容、不读取系统字体、不联网、不修改文档或字体。
- 预算：源 ≤4096、TextObject ≤20000、标量 ≤200000、字体 ≤128、工作 ≤2,000,000；页面>1000/模板>1024 拒绝；未声明字体资源、缺失嵌入数据、坏字体、超限均显式拒绝（不返回部分报告）。
- 已知诊断语义：普通文本可能由写入器生成批量 CGTransform；`MissingGlyphScalars` 只是 cmap 0 的统计，不代表渲染器/实际可见性判定。

## 明确不覆盖

不生成/写入子集字体、不重映射 glyph ID、不裁剪 `glyf`/CFF/hmtx/cmap、不改文档、不计算体积收益；Composite/注解文本未统计；不是完整字体子集化或 PDF/A、OFD-A 字体合规结论。

## 验证

- `tests/Ofdrw.Tests/FontSubsetReportTests.cs`（5 专项）
- `samples/documents/font-subset-report/`
- `scripts/acceptance_font_subset_report.py`
- `docs/verification/increment-268-font-subset-report.json`
