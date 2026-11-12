# GB/T 35275 SignedData 有界写入构建器

## 范围

`Ofdrw.Tool.SignedDataBuilder`（`src/Ofdrw.Tool/SignedDataBuilder.cs`）与 CLI
`build-signed-data`：对国密 **`SignedData` / `ContentInfo` 签名数据结构**做**有界只写 DER 组装**，
镜像上游 `ofdrw-gm` 的 `org.ofdrw.gm.sm2strut.builder.SignedDataBuilder.signedData/sm2Signer`
（GB/T 35275-2017 8.1 `SignedData`、6.10 `ContentInfo`），并把结果包进 `ContentInfo` 信封
（`contentType = GM signedData`），布局与只读 [`SignedDataStructure`](SIGNED-DATA-STRUCTURE.md) 所解析的完全一致。
本增量只交付**结构写入层本身**：把被签名原文、不透明签名值与证书组装为类型化 DER 信封，供诊断与上层容器使用。

**这是纯结构组装，不做任何密码学**：不签名、不验签、不做 SM3 摘要、不加密、不做证书链/信任/CRL/OCSP 校验、
不读取或解密任何私钥、不读取任何真实 `SignedValue`/证书/私钥、不读写任何签名或加密 OFD 包。
被签名原文（`contentInfo` 内容）、签名值（`SM2Signature`）与证书全部作为**调用方传入的不透明字节**原样拷贝；
issuer `Name` 与 `serialNumber` 从每张签名证书**逐字节原样复制**（不重新编码、不规范化）。
因此构建出的结构状态恒为 `NOT_VERIFIED`。上游同样只是 ASN.1 组装（签名数学与证书校验由 BouncyCastle 与签名容器完成），
本端口忠实保持这一分层。

- `Build(plaintext, signature, certificateDer, limits?)`：单签名者便捷重载，镜像上游 `signedData(plaintext, signature, certificate)`，内部委托多签名者重载。
- `Build(plaintext, IReadOnlyList<CertSig> signers, IReadOnlyList<byte[]>? extraCertificates = null, limits?)`：多签名者构建器，镜像上游 `signedData(plaintext, certSigArr, extCertArr)`，返回完整 `ContentInfo` 信封 DER。`extraCertificates`（如 CA 证书）追加到证书集合但**不产生 `SignerInfo`**。
- 记录 `CertSig(Signature, CertificateDer)`：一张签名证书（DER）配对其不透明签名值；GM/T 35275 下签名值为 `SM2Signature` DER `SEQUENCE { r INTEGER, s INTEGER }`（GB/T 35276-2017 7.3），原样拷贝，绝不在此生成或验证。
- `SignedDataBuilderLimits`：`MaxPlaintextBytes = 1 MiB`、`MaxSignatureBytes = 1 MiB`、`MaxCertificateBytes = 1 MiB`、`MaxSigners = 16`、`MaxExtraCertificates = 64`、`MaxTotalCertificateBytes = 4 MiB`、`MaxTotalSignatureBytes = 1 MiB`；每项计数/字节预算超限显式拒绝。
- 复用同程序集 `DerWriter`（本增量把写入器从 292 的 `Sequence/Integer/OctetString` 扩展出 `Set/Oid/ExplicitTag/ImplicitSet`）、`X509Structure.IssuerAndSerialTlv`（新增 `internal` 辅助：先 `ParseCertificate` 校验，再重新行走 TBS 取 issuer/serial 的**原始编码 TLV**，从而逐字节保留原字符串标签与最小 `INTEGER`；纯增量、行为不变）与 `SignedDataStructure` 的 `GmData/GmSignedData` 常量及 `Parse`（用于回读往返）。

## 结构（GB/T 35275-2017 8.1 / 6.10，与 PKCS#7/CMS 同构）

```
ContentInfo ::= SEQUENCE {
    contentType   OID,                 -- GM signedData = 1.2.156.10197.6.1.4.2.2
    content       [0] EXPLICIT SignedData
}

SignedData ::= SEQUENCE {
    version             INTEGER(1),
    digestAlgorithms    SET OF AlgorithmIdentifier,   -- SET { AlgId(sm3) }
    contentInfo         ContentInfo,                  -- 内层：GM data OID + [0] EXPLICIT OCTET STRING(plaintext)，恒封装/attached
    certificates        [0] IMPLICIT SET OF Certificate,  -- 签名证书在前，extraCertificates 追加；不透明 DER
    signerInfos         SET OF SignerInfo                 -- 每签名者一个，绝不每 extra 证书一个
}

SignerInfo ::= SEQUENCE {
    version                   INTEGER(1),
    issuerAndSerialNumber     SEQUENCE { issuer Name, serialNumber INTEGER },  -- 从证书逐字节复制
    digestAlgorithm           AlgorithmIdentifier,    -- AlgId(sm3)，无 parameters
    digestEncryptionAlgorithm AlgorithmIdentifier,    -- AlgId(sm2Sign)，无 parameters
    encryptedDigest           OCTET STRING            -- 调用方签名值，不透明原样拷贝
}
```

- **固定 GM OID**：外层 `signedData = 1.2.156.10197.6.1.4.2.2`、内层 `data = 1.2.156.10197.6.1.4.2.1`、`digestAlgorithm = sm3 = 1.2.156.10197.1.401`、`digestEncryptionAlgorithm = sm2Sign = 1.2.156.10197.1.301.1`。写入路径**只产国密 OID**（与只读解析层同时接受 PKCS#7/CMS OID 不同）。
- **AlgorithmIdentifier**：`SEQUENCE { OID }`，**无 parameters**（与上游 BC 省略 NULL 参数一致）。
- **标签**：`SEQUENCE=0x30`、`SET=0x31`、`INTEGER=0x02`、`OID=0x06`、`OCTET STRING=0x04`；证书集合用 IMPLICIT `[0]` → `0xA0`（子节点即证书元素），外层内容用 EXPLICIT `[0]` → `0xA0`（单个被包裹子节点）。
- **SET 顺序**：`digestAlgorithms`/`certificates`/`signerInfos` 的元素按**插入顺序**输出，匹配上游 BouncyCastle `DERSet`（不自动排序）。这是**结构构建器，不是规范化 DER SET-OF 排序器**；不声称对任意输入产规范序。
- **无 CRL、无属性**：构建器不输出 `[1] crls`，也不输出认证/非认证属性（与上游 `sm2Signer` 的 4 参 `SignerInfo` 一致）。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- `plaintext` 非空且 ≤ `MaxPlaintextBytes`；`signers` 非空且计数 ≤ `MaxSigners`；`extraCertificates` 计数 ≤ `MaxExtraCertificates`（`ArgumentException`/`InvalidDataException`）。
- 每签名者 `Signature`/`CertificateDer` 非空且各 ≤ `MaxSignatureBytes`/`MaxCertificateBytes`；累计签名/证书字节 ≤ `MaxTotalSignatureBytes`/`MaxTotalCertificateBytes`。
- 每张证书（签名证书与 extra 证书）都必须能通过 `X509Structure.ParseCertificate`/`IssuerAndSerialTlv` 的有界只读解析；畸形/截断/超尺寸证书显式拒绝（不静默接受无法提取 issuer/serial 的字节）。
- CLI 另限：`build-signed-data` 三个输入文件各 ≤ 1 MiB；可选 `outFile.der` 以 `FileMode.CreateNew` 打开（**已存在则拒绝**，不覆盖）；报告 ≤ 4 MiB；构建后立即 `Parse` 回读并用解析出的内容/签名/证书重建，`RoundTripMatches` 为假则退出码 1。

## 合成已知答案（结构夹具，非真实签名）

`samples/documents/signed-data-builder/` 由独立纯 Python DER 编码器**从规范重算**（不是从 C# 实现反推）：

- `build-kat.der`（482 字节，SHA-256 `4243fef5…`）：单签名者输出，**与已提交的 293 只读 `signed-data-kat.der` 逐字节相等**。这是本增量的核心交叉验证——把 293 的合成输入喂给 C# `SignedDataBuilder`，逐字节重现独立 Python 重算的 293 夹具；发布 CLI `build-signed-data` 亦端到端重现同一字节。
- `build-multi.der`（952 字节，SHA-256 `c4f36bec…`）：多签名者形状的独立 Python 重算（两个签名者 `cert-v3`+`cert-v1`，外加一张 extra `cert-v3`，无属性/CRL）；C# 多签名者构建器在 `SignedDataBuilderTests` 中与独立编码器逐字节比对（`cert-v3` 走 v3 分支、`cert-v1` 走 v1 分支，覆盖两条 issuer/serial 提取路径）。
- 证书为已审阅的**合成** `../x509-cert/cert-v3.der`（221 字节，issuer `C=CN+O=测试CA+CN=测试根CA`，serial `0102030405`）与 `cert-v1.der`（126 字节，issuer `CN=T`，serial `01`）。
- `contentInfo` 内容为**合成 32 字节占位**（某固定字符串的 SHA-256，**不是真实 SM3 摘要**）；签名值为**合成 `SM2Signature` 形状**的 `SEQUENCE { r INTEGER, s INTEGER }`（70 字节，**不是真实签名**）。
- **不声称与任何已发布标准签名 DER 逐字节相等**；所有命令在 `Scope` 中声明这是**只写结构层**、`NOT_VERIFIED`，**不是** OFD 文档签名容器、签名/验签原语或证书信任评估。

## 明确不覆盖

签名/验签数学（SM2 见 [SM2-SIGNATURE.md](SM2-SIGNATURE.md)）、SM3 摘要、证书链/信任/CRL/OCSP 校验、
`SignedValue` 真实签名容器读写（`GBT35275DSContainer`，见 increment-80 约束）、
OFD 文档加密容器流程（FEK/IV/KDF/SM2-wrap/`EncryptInfo`/加密包读写）、SM2 密钥交换、
detached（省略 `eContent`）内容、认证/非认证属性、CRL 输出、PKCS#7/CMS 写入（写入路径仅国密 OID）、
规范化 DER SET-OF 排序、PEM/私钥文件加载、真实证书/私钥读取。
只读结构解析见 [SIGNED-DATA-STRUCTURE.md](SIGNED-DATA-STRUCTURE.md)，SM2 密文结构见 [SM2-CIPHER-STRUCTURE.md](SM2-CIPHER-STRUCTURE.md)，
SM4 见 [SM4-CIPHER.md](SM4-CIPHER.md)，SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/SignedDataBuilderTests.cs`（7 专项：`KatBuild` 单签名者输出与独立编码器及已提交 293 KAT 逐字节相等、`MultiSignerBuild` 多签名者+extra 证书与独立编码器逐字节相等并回读、`RoundTrip` 构建→解析→重建往返、`CertOrdering` 证书插入顺序、`Refusals` 空/畸形/截断证书与空签名者拒绝、`Budgets` 计数/字节预算拒绝与边界、`Samples` 样例生成）。测试用公共 API + `SesStructureTests` 独立 DER 辅助交叉验证（测试程序集无 `InternalsVisibleTo`，不直接访问 `internal` 写入器）。
- `samples/documents/signed-data-builder/`（合成 `build-kat.der`/`build-multi.der` 与 `signed-data-builder-kat.json`；`Kat.Fields`/`Multi.Fields` 为独立重算的逐字段模型，`CryptographicStatus = NOT_VERIFIED`）。
- `scripts/acceptance_signed_data_builder.py`（独立 Python DER 编码/行走：构建输出与独立重算及已提交 KAT 逐字节相等并比对约 20 个报告字段；经 `inspect-signed-data` 回读逐字段全等；提交构建样例复核；多签名者夹具回读 {2 签名者/3 证书/0 CRL/无属性}；OpenSSL 3.x `asn1parse` 独立行走构建/多签名者/内嵌证书确认良构；8 个拒绝探针 {空原文/空签名/空证书/畸形证书/截断证书/超尺寸原文/错误参数个数/输出已存在}）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归；9 项 gm 专项 acceptance（signed-data/x509/sm2-cipher/sm2-encryption/sm2/sm4/ses-v1/ses-v4/ses-v5）复跑确认 `DerWriter` 扩展与 `X509Structure` 辅助新增零回归。