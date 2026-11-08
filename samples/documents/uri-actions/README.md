# CLICK URI 外部对象链接样例

由 `tests/Ofdrw.Tests/UriActionTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | 2 页中文表单；第 1 页 3 个 PathObject 各带一个 `CLICK` `URI`（https、https+`Base`、mailto） |
| `flat.pdf` | `convert-pdf` 输出；3 个 `/Subtype /Link` 外部 URI 注释（无 `/Dest`） |
| `omitted.svg` | `export-svg --omit-object-links` 静态页；不含交互锚点 |
| `page-1.png` | 200×160 原生预览 |
| `region.ofd` | 带显式对象局部 `Region` 的 URI 链接样例 |

## 范围与限制

只读取/校验/输出 URI 字符串，**不联网、不执行**；允许 http/https/mailto/相对引用，拒绝 javascript/data/file 等 scheme。
SVG/HTML 交互链接仍拒绝；PDF 阅读器/GUI 跳转、跨应用策略、IDN/百分号规范化未验证。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_uri_actions.py --published artifacts/published --work-dir artifacts/uri-acceptance --dotnet-root "$DOTNET_ROOT"
```
