# 签名引用摘要链样例

由 `tests/Ofdrw.Tests/SignatureDigestChainTests.cs` 的 `Samples` 用例生成；同提交、同 SDK 下重跑 byte 一致。

| 文件 | 说明 |
|---|---|
| `source.ofd` | 两级 `Relative` 链（`s1 ← s2`），每个签名独立声明 SHA256 摘要并引用各自载荷；全部匹配 |
| `mismatch.ofd` | 同结构但 `s2` 声明摘要被翻转一位；比较结果应为不匹配（CLI exit2） |
| `broken-relative.ofd` | `s2` 的 `Relative` 指向不存在 ID；比较应显式拒绝 |
| `multi-doc.ofd` | 两个 `DocBody`，各自拥有独立的签名索引、Relative 链与载荷摘要；CLI 需按一基文档号分别比较 |
| `multi-doc-alias.ofd` | 两个文档体共享同一签名索引部件；多文档比较应因跨文档别名显式拒绝 |
| `multi-doc-report.json` | 第二文档的比较报告（2 签名/1 根/深度 1/NOT_VERIFIED） |
| `report.json` | 成功链的 `ReferenceDigestReport`：`SignatureCount=2`、`Roots=1`、`MaxChainDepth=1`、`ChainDepth` 0/1、`NOT_VERIFIED` |

## 范围与限制

摘要比较是**未认证**的原始包字节比较：不验签、不验证证书/信任/时间戳、不读取 SignedValue、不执行外部目标、不修改签名；链结构合法不代表已验证。

## 复现

```bash
dotnet build OFDRW.NET.sln -c Release
OFDRW_TEST_ASSET_DIR=artifacts/test-assets dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
python3 scripts/acceptance_signature_digest_chains.py --published artifacts/published --work-dir artifacts/signature-digest-chains-acceptance --dotnet-root "$DOTNET_ROOT"
```
