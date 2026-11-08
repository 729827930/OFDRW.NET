# OFD 签名索引只读结构诊断（Relative 基签名链）

## 背景与上游依据

固定上游 `ofdrw/ofdrw@cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-sign` 以 `Signatures.xml` 索引（`Signature ID/Type/BaseLoc/Relative`）连接描述 XML 与 `SignedValue` 载荷；`Relative` 表示基签名链路。既有第 80 轮已实现只读元数据与摘要比较，但摘要比较显式拒绝 `Relative` 链——真实增量签名文档无法得到只读结构诊断。

本轮只增加**结构诊断**：解析 `Relative` 图、检测缺失/自引用/环/超深链，并将已声明元数据以只读报告输出；**不计算摘要、不验签、不读取 SignedValue 内容、不联网**。

## 新增 API

```csharp
SignatureChainReport OfdReader.ReadSignatureDiagnostics(
    int documentIndex = 0,
    SignatureReadLimits? readLimits = null,
    SignatureChainLimits? limits = null);   // MaxChainDepth=16(1..64), MaxIssues=128(1..1024)
```

- 复用 `ReadSignatureMetadata` 的 XML 声明读取与预算：只解析 `OFD.xml` 的签名索引指针、索引 XML、描述 XML 与 `SignedValue` **声明的部件长度**；不打开 SignedValue 字节。
- `SignatureChainReport`：`Scope`、`CryptographicSignatureStatus` 恒为 `NOT_VERIFIED`、`StructuralChecksCompleted`、签名数/根数/最大链深、逐签名 `SignatureChainNode`（ID/Type/Relative/BaseId/ChainDepth/描述与 SignedValue 路径/声明字节数/Provider/方法/日期/CheckMethod/References 数/是否有未解释 SignedInfo 字段）与有界 `Issues`。
- 诊断项（只读、非结论）：未声明 `SignatureMethod`、未声明/不可解析 `SignatureDateTime`、未声明 `References/@CheckMethod`、声明 SignedValue 为 0 字节、存在未解释 `Seal/StampAnnot/Parameters/Provider.ExtendData`（Information）。
- 拒绝：`Relative` 指向未声明 ID、自引用、环、链深超过限制、诊断问题预算超限；重复/别名/路径逃逸/受保护扩展名等沿用元数据读取的既有拒绝。未签名文档返回空报告（结构检查完成、0 签名），不是错误。
- 新 CLI：`inspect-signature-chains input.ofd [one-based-document-number]` 输出 JSON；`inspect-signatures` 行为不变。

## 未解释 SignedInfo 子树的只读结构摘要

`OfdSignatureDescription.ExtraSummaries`（并经 `SignatureChainNode.ExtraSummaries`/CLI 输出）对 `Seal`/`StampAnnot`/`Parameters` 与 `Provider/ExtendData` 提供**有界、无语义**摘要：

- 逐元素记录 `Field`、本地名、命名空间、相对深度、非命名空间属性数、直接文本字符数；**不输出文本值、URL、外部目标或属性值**，不解析业务含义，不访问任何目标。
- 单字段上限：≤256 节点、深度 ≤8、属性 ≤64、文本 ≤4096 字符、序列化 ≤16Ki 字符；全部字段合计 ≤512 节点；注释/处理指令/非元素文本等非结构化内容显式拒绝。
- 字段容器本身须为 OFD 2016 命名空间（`Seal`/`StampAnnot`/`Parameters`/`ExtendData`），其内部子元素可为自定义命名空间；这些子树仍是不透明数据，绝不代表印章、时间戳或签名有效。

## 明确不覆盖

不计算/比较摘要，不验签、不读证书/信任链/时间戳、不判断签名或印章有效性、不读取 SignedValue 内容、不修改签名、不联网；不是 PDF/UA、电子签章法或完整 OFD-A 结论。Relative 仅是结构链，不代表基签名被验证。

## 验证

- `tests/Ofdrw.Tests/SignatureDiagnosticsTests.cs`（6 专项）
- `samples/documents/signature-diagnostics/`（3 项链 + broken relative + 报告）
- `scripts/acceptance_signature_diagnostics.py`
- `docs/verification/increment-262-signature-diagnostics.json`
