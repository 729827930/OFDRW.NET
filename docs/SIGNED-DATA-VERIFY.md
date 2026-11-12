# GB/T 35275 SignedData 有界验证容器

## 范围

`Ofdrw.Tool.SignedDataVerifier`（`src/Ofdrw.Tool/SignedDataVerify.cs`）与 CLI
`verify-signed-data`：对国密 **`SignedData` / `ContentInfo` 签名数据结构**做**有界验签**，
镜像上游 `ofdrw-gm` 的 `org.ofdrw.gm.sm2strut.GBT35275Validate.validate`
（GB/T 35275-2017 / GM/T 0099-2020 7.2.2 数字签名验证容器）的**主 `GBT35275DSContainer` 约定**：
被封装内容（attached `eContent`）是**原文的 SM3 摘要**（或其 Base64 文本），每个 `encryptedDigest` 是
对该 attached 内容的 **SM2-with-SM3 签名**（DER `SEQUENCE { r INTEGER, s INTEGER }`，GB/T 35276-2017 7.3）。
本增量交付**验证容器层本身**：组合既有只读 [`SignedDataStructure`](SIGNED-DATA-STRUCTURE.md) 解析器、
`Sm3ReferenceDigest`（GB/T 32905 托管 SM3）、[`Sm2Signature`](SM2-SIGNATURE.md) 托管验签原语与
[`X509Structure`](X509-CERTIFICATE.md) 证书解析，按 issuer `Name` + `serialNumber` 在内嵌证书中定位签名证书，
用其 SM2 公钥验证签名。

**这是签名/摘要一致性验证，不是证书信任评估**：不做证书链/信任/CRL/OCSP 校验、不做有效期时间检查、
不读取或解密任何私钥、不读取任何真实 `SignedValue`/证书/私钥、不读写任何签名或加密 OFD 包、不执行/抓取任何外部资源。
`Result=true` 仅表示**摘要与 SM2 签名一致**；证书信任状态恒为 `NOT_VERIFIED`。上游同样把签名数学与证书信任分层
（信任由调用方/容器另行处理），本端口忠实保持这一分层并显式声明边界。

- `Verify(tbsContent, signedValue, limits?)`：`tbsContent` 是**未预哈希的原文字节**，`signedValue` 是 GM `SignedData` 信封 DER。返回忠实的 `VerifyInfo` 加诊断。结构畸形/不支持的算法/属性/detached 内容/预算超限**抛错**；摘要不符、证书缺失或签名无效以 `VerifyInfo.Err` 返回（不抛错）。
- 记录 `VerifyInfo(Result, Hit)`：镜像上游 `org.ofdrw.gm.sm2strut.VerifyInfo`——成功 `Result=true` 且 `Hit=""`，失败 `Result=false` 且 `Hit` 携带诊断（`待签名原文不符` / `没有找到匹配的证书无法验证签名` / `签名值不一致`）。
- 记录 `SignedDataVerifyResult`：`Info` 加报告/测试诊断——`ContentType`/`IsGmOid`、`ExpectedDigest`（=SM3(原文)）、`AttachedContent`（封装内容八位组）、`ContentMatchesDigest`/`ContentIsBase64Digest`（记录匹配的是原始摘要还是 Base64 文本）、`SignerCount`、每签名者 `SignedDataSignerVerifyResult`。
- 记录 `SignedDataSignerVerifyResult(Index, Issuer, SerialNumber, CertificateFound, CertificateSubject, SignatureValid, Hit)`：issuer/subject 为可读 DN，serial 为小写十六进制；`CertificateFound=false` 表示无内嵌证书匹配 issuer+serial。
- `SignedDataVerifyLimits`：`MaxOriginalBytes = 1 MiB`、`MaxSignedValueBytes = 1 MiB`、`MaxCertificateBytes = 1 MiB`、`MaxSignerInfos = 16`、`MaxCertificates = 64`；每项计数/字节预算超限显式拒绝。
- 复用同程序集 `SignedDataStructure.Parse`（只读结构解析）、`Sm3ReferenceDigest.HashData`（本增量把其可见性从 `internal` 提升为 `public`，实现体不变——它是经 KAT 验证的真实 SM3 原语，与已公开的 SM4/SM2 一致，便于独立测试）、`Sm2Signature.Verify`/`DefaultUserId`/`PublicKeySize`/`SignatureSize`/`FieldSize`、`X509Structure.ParseCertificate`（已暴露 `SubjectPublicKeyInfo.PublicKey` 为 65 字节 `04||X||Y` 点，无需改动）与 `DerReader.Parse`（解析 `encryptedDigest` 的 DER `SEQUENCE{r,s}`）。

## 验证语义（GB/T 35275 主约定，忠实上游）

```
1. 解析 signedValue 为 GM SignedData 信封（要求 contentType = GM signedData OID）。
2. digestAct = SM3(tbsContent)                      -- 原文未预哈希
3. attached  = contentInfo.eContent 八位组
   rawMatch    = (attached == digestAct)            -- 原始 32 字节摘要
   base64Match = !rawMatch && Base64Decode(attached) == digestAct   -- 44 字符 Base64 文本变体
   若两者皆否 -> VerifyInfo.Err("待签名原文不符")，Signers 为空。
4. 对每张内嵌证书 ParseCertificate，记录 (规范化 issuer DN, serial 原始字节, cert)。
5. 对每个 SignerInfo：
     按 规范化 issuer DN 相等 + serial 逐字节相等 定位证书；
       缺失 -> Err("没有找到匹配的证书无法验证签名")。
     校验 SPKI 算法为 id-ecPublicKey 或 sm2，公钥为 65 字节非压缩点 04||X||Y。
     解析 encryptedDigest 的 DER SEQUENCE{r,s} -> 规范化为 64 字节 raw r||s（各 32 字节左补零大端）。
     valid = Sm2Signature.Verify(pub, attached, rawSig, DefaultUserId="1234567812345678")
       -- 签名对 attached 内容【原样】验证（原始摘要或 Base64 文本），e = SM3(ZA || attached)。
       -- Base64 解码仅用于【核对摘要是否匹配】，绝不用于验签消息。
     无效 -> Err("签名值不一致")。
6. 处理【所有】签名者；首个失败的 Hit 胜出（多签名者须全部一致才 Result=true）。
```

- **签名消息是 attached 内容本身**：上游 `GBT35275Validate` 对封装内容（原始摘要或其 Base64 文本）逐字节验签，`ZA` 用默认用户 ID `1234567812345678`。`Sm2Signature.Verify` 接收 **raw 64 字节 `r||s`**（非 DER），故验证容器先把 `encryptedDigest` 的 DER `SEQUENCE{r,s}` 解析并规范化（复用 `Sm2CipherStructure.Coordinate` 的最小/非负/左补零模式）。
- **证书定位仅按 issuer+serial**：规范化 DN 比较保留属性 OID、字符串标签与值（`Type|ValueType|Value`，RDN 内 `+`、RDN 间 `,`），serial 逐字节比较；**不做**链构建、信任锚、CRL/OCSP 或有效期检查。
- **比上游更严/更窄**：要求 GM signedData OID、attached 内容（拒绝 detached）、SM3 `digestAlgorithm` 与 sm2Sign `digestEncryptionAlgorithm`、非压缩 SM2 公钥、**无**认证/非认证属性（PKCS#9/detached 变体不在范围内）。

## 严格性与拒绝（结构/算法/预算抛错，CLI 退出码非 0；一致性失败 Result=false 退出码 1）

- `tbsContent` 非 null 且 ≤ `MaxOriginalBytes`；`signedValue` 非空且 ≤ `MaxSignedValueBytes`（`ArgumentNullException`/`ArgumentException`/`InvalidDataException`）。
- 信封 `IsGmOid` 为假（PKCS#7/CMS OID）显式拒绝；`SignerInfos`/`Certificates` 计数与每证书字节超 `SignedDataLimits`/`MaxCertificateBytes` 显式拒绝。
- 任一签名者带认证/非认证属性、`digestAlgorithm != sm3`、`digestEncryptionAlgorithm != sm2Sign` 显式拒绝；detached（省略 `eContent`）由只读解析层拒绝。
- 签名证书 SPKI 算法非 `id-ecPublicKey`/`sm2`、或公钥非 65 字节 `04` 前缀非压缩点显式拒绝。
- 摘要不符 / 证书缺失 / 签名无效（含畸形 `encryptedDigest`）以 `VerifyInfo.Err` 返回，CLI 退出码 1（仍输出 JSON 报告）。
- CLI 另限：`verify-signed-data` 两个输入文件各 ≤ 1 MiB；报告含 `OriginalBytes/Sha256`、`SignedValueBytes/Sha256`、`Result/Hit`、`ContentType/IsGmOid`、`ExpectedDigest/AttachedContent`、`ContentMatchesDigest/ContentIsBase64Digest`、`SignerCount`、每签名者诊断、`CertificateTrustStatus="NOT_VERIFIED"` 与 `Scope`。

## 合成已知答案（独立重算夹具，非真实签名容器）

`samples/documents/signed-data-verify/` 由独立纯 Python **SM3（GB/T 32905）+ SM2（GB/T 32918）+ DER 编码器从规范重算**（不是从 C# 实现反推）：

- `verify-original.bin`（52 字节，SHA-256 `56dcd716…`）：合成原文 `GB/T 35275 verification container synthetic original`。
- `verify-cert.der`（SHA-256 `77201b2f…`）：合成 v1 X.509，携带**真实合成 SM2 公钥** `0411394991…`（由固定合成私钥推导，**非真实密钥**），但证书签名为占位 `deadbeef`；issuer `CN=Test CA`、subject `CN=SM2 Signer`、serial `0102030405`。
- `verify-signed-data.der`（442 字节，SHA-256 `6e74b3d4…`）：attached 内容为 `SM3(原文)`=`d3aacaf3…`，`encryptedDigest` 是对该摘要的**真实 SM2-with-SM3 签名**（固定合成 `k`）。发布 CLI `verify-signed-data` 必须接受（`Result=true`、`ContentMatchesDigest=true`、`SignatureValid=true`）。
- `verify-signed-data-base64.der`（455 字节，SHA-256 `061e0427…`）：Base64 摘要兼容变体——attached 内容（及签名消息）是摘要的 **Base64 文本**（44 ASCII 字符）；`ContentMatchesDigest=false`、`ContentIsBase64Digest=true`。
- `verify-signed-data-multi.der`（787 字节，SHA-256 `faf2dea1…`）：两签名者（distinct serial `0102030405`/`090909`，subject `SM2 Signer`/`SM2 Signer B`），均对同一摘要签名，须全部一致。
- `signed-data-verify-kat.json`：逐字段模型（`OriginalBytes/Sha256`、`PublicKey`、`ExpectedDigest`、`CertificateSha256`、`Primary/Base64/Multi` 的 `DerBytes/DerSha256`），`CertificateTrustStatus="NOT_VERIFIED"`、`Synthetic=true`。
- **不声称与任何已发布真实签名容器逐字节相等**；所有命令在 `Scope` 中声明这是**签名/摘要一致性验证**、证书信任 `NOT_VERIFIED`，**不是** OFD 文档签名容器或证书信任评估。OpenSSL 互操作夹具用**临时合成** SM2 密钥/自签证书（**不提交**，遵守 increment-80 合成夹具约束）。

## 明确不覆盖

证书链/信任锚/CRL/OCSP 校验、有效期时间检查、detached（省略 `eContent`）内容、认证/非认证属性（PKCS#9 变体）、
PKCS#7/CMS 验证（仅国密 OID）、非 SM3/sm2Sign 算法、压缩/非 `04` 公钥、`SignedValue` 真实签名容器读写
（`GBT35275DSContainer` 完整 OFD 流程，见 increment-80 约束）、OFD 文档加密容器流程（FEK/IV/KDF/SM2-wrap/`EncryptInfo`/加密包读写）、
SM2 密钥交换、签名生成（见 [SM2-SIGNATURE.md](SM2-SIGNATURE.md)）、PEM/私钥文件加载、真实证书/私钥读取。
只读结构解析见 [SIGNED-DATA-STRUCTURE.md](SIGNED-DATA-STRUCTURE.md)，写入构建器见 [SIGNED-DATA-BUILDER.md](SIGNED-DATA-BUILDER.md)，
SM2 密文结构见 [SM2-CIPHER-STRUCTURE.md](SM2-CIPHER-STRUCTURE.md)，SM2 加密见 [SM2-ENCRYPTION.md](SM2-ENCRYPTION.md)，
SM4 见 [SM4-CIPHER.md](SM4-CIPHER.md)，SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/SignedDataVerifyTests.cs`（10 专项：`VerifyAttachedDigest` 接受对 attached 摘要的真实 SM2 签名、`VerifyBase64Digest` 接受 Base64 摘要变体、`WrongOriginal` 摘要不符拒绝、`TamperedSignature` 篡改签名拒绝、`MalformedSignature` 畸形签名值拒绝、`MissingCertificate` 证书缺失诊断、`MultiSigner` 多签名者逐一验证、`Refusals` 不支持结构/算法拒绝、`Budgets` 超尺寸预算拒绝、`Samples` 样例/报告确定性）。测试用公共 API + `SesStructureTests` 独立 DER 辅助构造**真实合成 SM2 公钥**证书与固定 `k` 签名交叉验证（测试程序集无 `InternalsVisibleTo`，不直接访问 `internal`）。
- `samples/documents/signed-data-verify/`（合成 `verify-original.bin`/`verify-cert.der`/`verify-signed-data.der`/`verify-signed-data-base64.der`/`verify-signed-data-multi.der` 与 `signed-data-verify-kat.json`；`CertificateTrustStatus = NOT_VERIFIED`、`Synthetic = true`）。
- `scripts/acceptance_signed_data_verify.py`（独立纯 Python SM3+SM2+DER 从规范重算：构建 GM SignedData 要求发布 `verify-signed-data` CLI 接受并比对约 18 个报告字段；独立 Python 验签同一夹具；Base64 变体；多签名者；提交样例复核；**OpenSSL 3.x SM2 互操作**——临时生成 SM2 密钥+自签证书+`pkeyutl` 签名，独立 Python 验签、OpenSSL 自验、C# CLI 接受该 GM SignedData、`asn1parse` 确认良构；13 个拒绝/失败探针 {错误原文/篡改签名/畸形签名/缺失证书/认证属性/detached/非 GM 信封/非 SM2 算法/非 SM3 算法/非 SM2 证书/超尺寸原文/空 signedValue/错误参数个数}）。本会话 61/61 检查通过（含 OpenSSL 互操作）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归；11 项 gm 专项 acceptance（signed-data/signed-data-builder/signed-data-verify/x509/sm2-cipher/sm2-encryption/sm2/sm4/ses-v1/ses-v4/ses-v5）复跑确认 `Sm3ReferenceDigest` 可见性提升零回归。