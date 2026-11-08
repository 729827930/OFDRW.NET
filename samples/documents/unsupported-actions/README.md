# 未支持对象动作只读容错样例

由 `tests/Ofdrw.Tests/UnsupportedActionTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | 2 页中文表单：第 1 页 3 个未支持动作（`GotoA`/`Sound`/`Movie`）与 1 个非 CLICK 自动事件；第 2 页含 `PO`/`DO`/未知动作与 1 个已支持 URI 链接；首层模板还带一个 `GotoA` |
| `flat.pdf` | `convert-pdf` 输出；只有已支持 URI 生成 `/S /URI`（本例 1 个），未支持动作不输出、无 `/Dest` |
| `page-1.svg` | 第 1 页静态 SVG（2ppm）；页面无已支持链接，无需 `--omit-object-links`，不含交互锚点 |
| `page-1.png` | 200×160 原生预览 |

## 范围与限制

未支持动作只被**读取并报告**，从不执行/联网/导航；`inspect`/`render`/`convert-pdf` 可处理页面。
合并/页面组合与链接编辑会**明确拒绝**这类文档（不可保留其语义）；交互 SVG/HTML 仍不支持。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_unsupported_actions.py --published artifacts/published --work-dir artifacts/unsupported-acceptance --dotnet-root "$DOTNET_ROOT"
```
