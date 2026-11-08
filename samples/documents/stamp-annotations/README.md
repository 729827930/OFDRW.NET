# Stamp 签章注释静态外观样例

由 `tests/Ofdrw.Tests/StampAnnotationTests.cs` 的 `Samples` 用例生成；同一提交、同一 SDK 下重跑 byte 一致。

## 内容

| 文件 | 说明 |
|---|---|
| `source.ofd` | 2 页中文表单，含 3 个 `Type="Stamp"` 注释：`path-stamp`（2 层透明 PageBlock + 实色 PathObject）、`text-stamp`（1 层 PageBlock + 中文 TextObject）、`image-stamp`（直接 JPEG ImageObject 叶子）。每个注释带 `Subtype` 与 2 条 `Parameters`，仅作有界元数据保留，不参与绘制 |
| `flat.pdf` | `convert-pdf --flatten-annotations` 显式扁平化静态外观；不是交互 PDF 注释，也不含任何电子签章/验签语义 |
| `page-1.svg`、`page-2.svg` | `export-svg` 2ppm 显式 flatten 的静态页 |
| `page-1.png` | 200×160 原生预览 |

## 范围与限制

支持 Stamp 的静态外观读取、原生显示、PDF/SVG/HTML 显式扁平化、编辑移动/裁剪/旋转/缩放/复制/合并保留 `Type`、`Subtype`、`Parameters` 与外观身份。
不支持：Link 类型、混合叶子外观、真实电子签章/验签/证书/时间戳、交互式 PDF 注释、`AddStamp` 高层创建 API。
`Subtype`/`Parameters` 只是按上限保留的元数据，不推导任何签章业务含义。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_stamp_annotations.py --published artifacts/published --work-dir artifacts/stamp-acceptance --dotnet-root "$DOTNET_ROOT"
```
