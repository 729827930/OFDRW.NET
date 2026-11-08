# OFD-A 引用闭包预检样例

由 `tests/Ofdrw.Tests/ReferenceClosureTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `clean.ofd` | 完整声明图：Document→CommonData/Pages/TemplatePage→Page/Template/Res→FontFile/MediaFile/ICC 载荷全部存在 |
| `broken.ofd` | 页 `BaseLoc` 指向不存在的 `Doc/Pages/Missing.xml`，`inspect-archive --rules REFERENCE_CLOSURE` 应报 Violated |
| `orphan.ofd` | 含不可达的 `Doc/Unused.xml`，应报 Warning（不影响 SelectedRulesPassed） |
| `clean-report.json` / `broken-report.json` | 对应预检报告（含 24 条规则、Usage 计数与 REFERENCE_CLOSURE 结果） |

## 范围与限制

仅从默认 `DocBody/DocRoot` 做有界 XML 部件可达性检查；内联内容、资源 ID 交叉解析、载荷语义、schema、修复、签名验证均不覆盖；通过不代表 GB/T 42133 全量一致。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_reference_closure.py --published artifacts/published --work-dir artifacts/reference-closure-acceptance --dotnet-root "$DOTNET_ROOT"
```
