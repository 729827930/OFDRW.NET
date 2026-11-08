# Document Extensions / OFD Version 样例

由 `tests/Ofdrw.Tests/ExtensionsVersionsTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | `Version=1.1`，`Document/Extensions` 含两个自定义命名空间扩展根（含属性与中文文本）；页面为中文表单 |
| `source.pdf` | 在显式 `--omit-document-extensions` 下生成的扁平 PDF（扩展 XML 不进入输出） |
| `page-1.svg` | 2ppm 静态 SVG（同样显式省略扩展） |
| `page-1.png` | 200×160 原生预览 |
| `extensions.json` | `Version`、有界 `Roots` 摘要与保留的扩展 infoset |

## 范围与限制

扩展只读、永不执行/联网/解释；转换需显式省略同意；文档重写型编辑/合并显式拒绝。不是扩展语义、schema、签名或完整 OFD-A 结论。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_extensions_versions.py --published artifacts/published --work-dir artifacts/extensions-versions-acceptance --dotnet-root "$DOTNET_ROOT"
```
