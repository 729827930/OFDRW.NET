# GB/T 35275 SignedData / ContentInfo 只读结构解析

## 范围

`Ofdrw.Tool.SignedDataStructure`（`src/Ofdrw.Tool/SignedDataStructure.cs`）与 CLI
`inspect-signed-data`：对国密 **`SignedData` / `ContentInfo` 签名数据结构**做**有界只读 DER 解析**，
镜像上游 `ofdrw-gm` 通过 BouncyCastle 读取的
`org.ofdrw.gm.sm2strut.SignedData` / `ContentInfo` / `SignerInfo` / `IssuerAndSerialNumber`
（GB/T 35275-2017 8.1 `SignedData`、6.10 `ContentInfo`），以及 `SignedDataBuilder` 组装的字段布局。
本增量只交付**结构解析层本身**：把外层 `ContentInfo` 信封、`digestAlgorithms`、被封装内容、
不透明证书/CRL 与 `signerInfos` 解析为类型化记录，供诊断与上层容器使用。

**这是纯结构层，不做任何密码学**：不验签、不重建签名、不做证书链/信任/CRL/OCSP 校验、
不读取或解密任何私钥、不读取任何真实 `SignedValue`/证书/私钥、不读写任何签名或加密 OFD 包。
被签名原文（`contentInfo` 内容）、`encryptedDigest`（`SM2Signature`）、证书与 CRL 全部保持
**不透明字节**（仅报告长度与 SHA-256）；认证/非认证属性只报告**存在性与个数**，绝不解释其语义。
因此解析出的结构状态恒为 `NOT_VERIFIED`。上游同样只是 ASN.1 结构（签名数学与证书校验由
BouncyCastle 与签名容器完成），本端口忠实保持这一分层。

- `Parse(der, limits?)`：把 DER `ContentInfo`（封装 `SignedData`）解析为 `SignedDataEnvelope`；对畸形 DER、错误 `contentType`、版本≠1、字段顺序错误、缺失 `signerInfos`、尾随字节或任一计数/字节预算超限显式抛错。
- `OidName(oid)`：把 GM 与 PKCS#7/CMS 及常见 RSA/SHA/属性 OID 映射为友好名（`gmSignedData`/`gmData`/`pkcs7SignedData`/`pkcs7Data`/`sm3`/`sm2Sign`/`sm2Encrypt`/`sm4`/`sm2SignWithSm3`/`rsaEncryption`/`sha256WithRSAEncryption`/`sha256`/`contentType`/`messageDigest`/`signingTime` 等），未知返回 `null`。
- 记录 `SignedDataEnvelope(ContentType, ContentTypeName, IsGmOid, SignedData)`、`SignedDataInfo(Version, DigestAlgorithms, ContentInfo, Certificates, Crls, SignerInfos)`、`SignedDataContentInfo(ContentType, ContentTypeName, Content)`、`SignedDataSignerInfo(Version, Issuer, SerialNumber, DigestAlgorithm, DigestEncryptionAlgorithm, EncryptedDigest, HasAuthenticatedAttributes, AuthenticatedAttributeCount, HasUnauthenticatedAttributes, UnauthenticatedAttributeCount)`。
- `SignedDataLimits`：`MaxInputBytes = 1 MiB`、`MaxDepth = 24`、`MaxSequenceElements = 4096`、`MaxNodes = 100000`、`MaxDigestAlgorithms = 16`、`MaxCertificates = 64`、`MaxCrls = 64`、`MaxSignerInfos = 16`、`MaxContentBytes = 1 MiB`、`MaxEncryptedDigestBytes = 1 MiB`、`MaxAttributeCount = 64`；每项超限显式拒绝。
- 复用同程序集只读 `DerReader` walker 与 `X509Structure` 的 `Name`/`AlgorithmIdentifier`/`serialNumber`/`OID`/`Sequence`/`ExplicitTag`/`Integer` 解码器（本增量把 7 个原 `private` 解码器放宽为 `internal` 以便复用，行为不变；X.509 专项 acceptance 复跑确认零回归）。

## 结构（GB/T 35275-2017 8.1 / 6.10，与 PKCS#7/CMS 同构）

```
ContentInfo ::= SEQUENCE {
    contentType   OID,                 -- signedData（GM 或 PKCS#7）
    content       [0] EXPLICIT ANY     -- 此处为 SignedData
}

SignedData ::= SEQUENCE {
    version             INTEGER(1),
    digestAlgorithms    SET OF AlgorithmIdentifier,
    contentInfo         ContentInfo,   -- 内层：data OID + [0] EXPLICIT OCTET STRING（被签名原文/摘要）
    certificates        [0] IMPLICIT SET OF Certificate OPTIONAL,   -- 不透明 DER
    crls                [1] IMPLICIT SET OF CRL OPTIONAL,           -- 不透明 DER
    signerInfos         SET OF SignerInfo                           -- 必须最后出现
}

SignerInfo ::= SEQUENCE {
    version                   INTEGER(1),
    issuerAndSerialNumber     IssuerAndSerialNumber,  -- SEQUENCE { issuer Name, serialNumber INTEGER }
    digestAlgorithm           AlgorithmIdentifier,
    authenticatedAttributes   [0] IMPLICIT SET OF Attribute OPTIONAL,  -- 仅计数
    digestEncryptionAlgorithm AlgorithmIdentifier,
    encryptedDigest           OCTET STRING,           -- SM2Signature DER，不透明
    unauthenticatedAttributes [1] IMPLICIT SET OF Attribute OPTIONAL   -- 仅计数
}
```

- **OID**：GM `signedData = 1.2.156.10197.6.1.4.2.2`、GM `data = 1.2.156.10197.6.1.4.2.1`；
  因 GB/T 35275 与 PKCS#7/CMS 结构同构，同时接受标准 `signedData = 1.2.840.113549.1.7.2`、
  `data = 1.2.840.113549.1.7.1`，以便与 OpenSSL CMS 真实互操作。`IsGmOid` 标明外层是否为国密 OID。
- **标签**：`SEQUENCE=0x30`、`SET=0x31`、`INTEGER=0x02`、`OID=0x06`、`OCTET STRING=0x04`；
  IMPLICIT 标记 SET → `0xA0`/`0xA1`（子节点即元素），EXPLICIT `[0]` → `0xA0`（单个被包裹子节点）。
- **AlgorithmIdentifier**：`SEQUENCE { OID, 可选 parameters }`；`parameters` 以**完整编码 TLV** 的不透明字节报告（无参数为 `null`），与上游 BC 省略 NULL 参数的写法兼容。
- **Issuer Name**：复用 X.509 `Name`（`SEQUENCE OF RDN`，每 RDN 为 `SET OF AttributeTypeAndValue`），支持 PrintableString/UTF8String/IA5String/BMPString，拒绝 TeletexString/UniversalString；CLI 以 `RDN` 内 `+`、`RDN` 间 `,` 渲染可分辨名。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 外层必须为 `SEQUENCE`，`contentType` 必须为 `signedData`（GM 或 PKCS#7），且必须带 `[0] EXPLICIT` 内容；`SignedData` 至少 4 个元素、`version` 必须为 1。
- 字段顺序固定：`version` → `digestAlgorithms`(SET) → 内层 `contentInfo` → 可选 `[0]` 证书 → 可选 `[1]` CRL → 必需 `signerInfos`(SET，最后)；`signerInfos` 后不得有尾随字段。CRL 可在无证书时单独出现，但 `[1]` 不得先于 `[0]`。
- 内层 `contentInfo` 必须恰 2 个元素、`contentType` 必须为 `data`（GM 或 PKCS#7）、内容必须为 `[0] EXPLICIT OCTET STRING`（**封装/attached**，与上游 `SignedDataBuilder` 一致；省略 `eContent` 的 detached CMS 被拒绝）。
- `digestAlgorithms`/`signerInfos` 必须为 SET 且非空、计数有界；证书/CRL 元素必须为 `SEQUENCE`（不透明存储其编码字节）。
- `SignerInfo` 至少 5 个元素、`version` 必须为 1、`IssuerAndSerialNumber` 恰 2 个元素、`serialNumber` 非负最小且有界、`encryptedDigest` 必须为原生 `OCTET STRING`；可选 `[0]`/`[1]` 属性仅计数，未知尾随标签拒绝。
- 仅接受定长最小 DER（拒绝不定长、高标签号、非最小长形式、构造 `OCTET STRING`）；输入 ≤ `MaxInputBytes`，内容/`encryptedDigest` ≤ 各自预算，根后无尾随字节。
- CLI 另限：`inspect-signed-data` 文件 ≤ 1 MiB；报告 ≤ 4 MiB。

## 合成已知答案（结构夹具，非真实签名）

`samples/documents/signed-data/signed-data-kat.der`（482 字节）由独立纯 Python DER 编码器
**从规范重算**（不是从 C# 实现反推），并经发布 CLI 逐字段比对与 OpenSSL `asn1parse` 行走：

- 外层 GM `signedData` OID，内层 GM `data` OID；`digestAlgorithms = SET { AlgId(sm3) }`。
- 证书为已审阅的**合成** `cert-v3.der`（221 字节，SHA-256 `9f1e2b4f…`，issuer `C=CN+O=测试CA+CN=测试根CA`，serial `0102030405`）。
- `contentInfo` 内容为**合成 32 字节占位**（某固定字符串的 SHA-256，**不是真实 SM3 摘要**，仅充当被签名原文摘要的形状）；`encryptedDigest` 为**合成 `SM2Signature` 形状**的 `SEQUENCE { r INTEGER, s INTEGER }`（70 字节，**不是真实签名**）。
- 第二夹具 `signed-data-multi.der`（780 字节）：两个签名者，含认证属性（`contentType`/`messageDigest`）与非认证属性（`signingTime`）及一个 CRL 占位。
- **不声称与任何已发布标准签名 DER 逐字节相等**；所有命令在 `Scope` 中声明这是**只读结构层**、`NOT_VERIFIED`，**不是** OFD 文档签名/加密容器、验签原语或证书信任评估。

## 明确不覆盖

签名/验签数学（SM2 见 [SM2-SIGNATURE.md](SM2-SIGNATURE.md)）、证书链/信任/CRL/OCSP 校验、
`SignedValue` 真实签名容器读写（`GBT35275DSContainer`，见 increment-80 约束）、
OFD 文档加密容器流程（FEK/IV/KDF/SM2-wrap/`EncryptInfo`/加密包读写）、SM2 密钥交换、
ASN.1 breadth（其它标签/构造形式/BER/EnvelopedData/EncryptedData）、PEM/私钥文件加载、
真实证书/私钥读取。SM2 密文结构见 [SM2-CIPHER-STRUCTURE.md](SM2-CIPHER-STRUCTURE.md)，
SM4 见 [SM4-CIPHER.md](SM4-CIPHER.md)，SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，
证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/SignedDataStructureTests.cs`（8 专项：KAT 结构解析、多签名者+属性+CRL、issuer `Name`/serial 解码、严格 DER 结构拒绝 {空/截断/尾随/错误外层 OID/缺 `[0]`/版本≠1/缺 `signerInfos`/错误内层 OID/`signerInfos` 非 SET/`SignerInfo` 缺字段或版本≠1/尾随字段/不定长}、可选证书/CRL 与顺序、预算拒绝与边界、PKCS#7/CMS OID 接受、样例生成）。
- `samples/documents/signed-data/`（合成 `signed-data-kat.der`/`.json` 与 `signed-data-multi.der`；`Fields` 为独立重算的逐字段模型，`CryptographicStatus = NOT_VERIFIED`）。
- `scripts/acceptance_signed_data.py`（独立 Python DER 编码/行走，逐字段重算并与发布 CLI JSON 全等；提交样例复核；多签名者与无证书变体；OpenSSL 3.x CMS 真实互操作：`req -x509` 合成 RSA 密钥/证书 + `cms -sign -md sha256 -nodetach` 产出的真实**封装** PKCS#7 `SignedData` 经 C# 解析后逐字段与 Python 全等、`asn1parse` 独立行走 GM 夹具；拒绝探针 {空/截断/尾随/错误外层 OID/版本≠1/缺 `signerInfos`/错误内层 OID/`signerInfos` 非 SET/超量签名者/超尺寸内容/不定长}）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归；X.509 专项 acceptance 复跑确认解码器放宽零回归。