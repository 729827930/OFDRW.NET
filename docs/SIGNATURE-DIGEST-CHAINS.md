# 签名引用摘要比较：Resolved Relative 链（仍不验签）

## 背景与上游依据

第 80/96 轮已实现声明的 `References` 摘要（SHA256/SHA-256/SM3）与原始包字节比较，但显式拒绝带 `Relative` 的基签名链；真实增量签名文档因此无法比较任何已声明引用。第 262 轮已提供只读 `Relative` 链结构诊断。本轮把两者衔接：在已验证的结构链上**逐签名**比较其声明摘要。

固定上游 `ofdrw-sign` 的声明模型只作为结构参考；本移植不做密码学验证。

## 语义

`ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader, documentIndex=0, limits?, readLimits?, chainLimits?)`：

- 先解析签名元数据并验证 `Relative` 图：缺失/自引用/环/深度超过 `SignatureChainLimits.MaxChainDepth` 显式拒绝（读取任何摘要字节之前）。
- 对每个签名独立比较其 `References`：方法仅接受显式 `SHA256`/`SHA-256`/`SM3`，期望值必须 32 字节，`FileRef` 必须唯一、规范的包内绝对路径；`SignedValue`、证书/私钥命名部件绝不读取。
- 结果 `ReferenceDigestResult` 增加 `ChainDepth`/`Relative`；报告增加 `SignatureCount`/`Roots`/`MaxChainDepth`，`CryptographicSignatureStatus` **恒为 NOT_VERIFIED**，`Scope` 以 `UNAUTHENTICATED` 开头。
- 某签名不匹配只令 `AllListedDigestsMatch=false`（CLI exit2），不影响链结构诊断；不提供“签名有效”结论。
- 预算：沿用摘要比较限制（引用/部件/唯一字节/工作字节）以及链深度/问题预算；超限原子拒绝。

## 多文档（多 DocBody）作用域

`CompareDeclaredSignatureReferences` 与 CLI `compare-signature-reference-digests input.ofd [one-based-document-number]` 现支持含多个 `DocBody` 的包：

- 按一基文档号选择该文档自己的签名索引；越界文档号 `ArgumentOutOfRangeException`，所选文档无签名声明时显式拒绝（不返回“完整/通过”结论）。
- 多文档时进行有界的**跨文档部件别名检查**：读取其他文档的签名元数据，若与所选文档共享索引/描述/SignedValue 部件则显式拒绝（不能把跨文档的签名作用域当作同一保护范围）；其他文档签名声明损坏时同样显式拒绝，而不是忽略。
- 每个被选文档仍独立验证 Relative 链并逐签名比较其 References；`NOT_VERIFIED`、不读取 SignedValue/证书私钥、不修复的边界不变。

## 明确不覆盖

不验签、不验印章/时间戳/证书/信任/签名者身份，不读取 SignedValue 内容，不执行外部目标，不修改签名；Relative 链结构合法不代表基签名被验证或受保护范围完整。

## 验证

- `tests/Ofdrw.Tests/SignatureDigestChainTests.cs`（6 专项）
- `samples/documents/signature-digest-chains/`
- `scripts/acceptance_signature_digest_chains.py`
- `docs/verification/increment-264-signature-digest-chains.json`
