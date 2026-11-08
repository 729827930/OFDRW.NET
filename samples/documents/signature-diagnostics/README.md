# OFD 签名索引只读结构诊断样例

由 `tests/Ofdrw.Tests/SignatureDiagnosticsTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | 签名索引 `s1 ← s2 ← s3`（`Relative` 基签名链，Sign/Sign/Seal）；描述 XML 含 Provider/方法/日期/References；SignedValue 为不透明伪造字节 `OPAQUE-SIGNED-VALUE-262`，绝不含真实证书或私钥 |
| `broken-relative.ofd` | `s2` 的 `Relative` 指向不存在的 ID；诊断应显式拒绝 |
| `source-extra.ofd` | 在 `source.ofd` 基础上加入 OFD 命名空间的 `Seal`/`StampAnnot`/`Parameters`/`Provider/ExtendData` 子树（内部为自定义命名空间与不访问的 URL 文本） |
| `extra-report.json` | 含 `ExtraSummaries`（仅名称/命名空间/深度/属性数/文本字符数，不含文本值或 URL）的结构诊断报告 |
| `report.json` | `SignatureChainReport`：3 签名/1 根/最大链深 2，`CryptographicSignatureStatus=NOT_VERIFIED`，只含声明长度与结构诊断项 |

## 范围与限制

只读结构：不打开 SignedValue 内容、不算摘要、不验签、不联网、不修改；Relative 链不代表基签名已验证。不是签名有效、证书/时间戳/信任、印章真实性或完整 OFD-A 结论。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_signature_diagnostics.py --published artifacts/published --work-dir artifacts/signature-diagnostics-acceptance --dotnet-root "$DOTNET_ROOT"
```
