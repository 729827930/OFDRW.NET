# PDF 输入第一阶段（只读结构探测）

## 范围

`Ofdrw.Converter.PdfInput.Inspect(bytes)` 与 CLI `inspect-pdf input.pdf [--pages 1,2,...]`：
解析经典 PDF（`%PDF-1.x`、`xref` 表 + `trailer`、间接对象、页面树、页面 `MediaBox`/`Contents`、`FlateDecode`），
输出段：`HeaderVersion`、`PageCount`、`Encrypted`、`TextExtractionSupported=false`、每页
`PageNumber/Width/Height/ContentBytes/ContentStreams/FlateDecoded/Filters`。

## 明确不覆盖

- **不做文本提取、不写 OFD、不做 PDF→OFD 转换**（`TextExtractionSupported=false`）；
- 不支持加密/签名、xref 流、对象流、多过滤器/JPX/JBIG2/其他内容过滤器；
- 不执行页面动作/脚本，不访问网络；仅读取结构并解压 Flate 内容以统计字节数。

## 拒绝边界

加密 trailer、xref 流/缺失经典 xref、startxref/xref 偏移越界、截断文件、页面树/对象不匹配、
MediaBox 缺失、非 FlateDecode 过滤器、字节/页数/对象/流/深度超限均显式拒绝。

## 验证

- `tests/Ofdrw.Tests/PdfInputTests.cs`（4 专项）
- `samples/documents/pdf-input/`（由测试生成的文本型 PDF + report）
- `scripts/acceptance_pdf_input.py`：独立 Python xref/trailer/页面树解析 + zlib 解压内容流，
  与提交 report 及发布 CLI 对比；加密/截断拒绝。
- `docs/verification/increment-282-pdf-input.json`

## 283 追加：简单字体文本提取

- `PdfTextExtractor.Extract(bytes)` / CLI `extract-pdf-text input.pdf [--pages ...]`：
  解析内容流 `Tf/Tj/TJ/'"'`，按字体资源映射文本；
  支持 Type1/TrueType/MMType1（无 ToUnicode 时 WinAnsi 32–126/160–255 回退）与 **ToUnicode** 简单字体，
  以及带 ToUnicode 的 Type0 双字节 CMap（bfchar/bfrange）；输出 `PdfTextResult`（页/块，`TextExtractionSupported=true`）。
- 明确不支持：Type3、无 ToUnicode 的 Type0、缺码 ToUnicode、非 Flate 内容过滤器、加密/xref 流/对象流；
  这些路径显式拒绝，不猜字、不写 OFD、不做布局重建。
- 样例 `simple.pdf`/`type0.pdf`/`type3-unsupported.pdf` 与 `text-report.json`；独立
  `scripts/acceptance_pdf_text.py` 校验简单字面量、ToUnicode Type0、Type3 拒绝及发布 CLI 输出。
