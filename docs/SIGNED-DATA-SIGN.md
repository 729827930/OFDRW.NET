# GB/T 35275 SignedData 有界签名生产容器

## 范围

`Ofdrw.Tool.SignedDataSigner`（`src/Ofdrw.Tool/SignedDataSigner.cs`）与 CLI
`sign-signed-data`：对国密 **`SignedData` / `ContentInfo` 签名数据结构**做**有界签名生产**，
镜像上游 `ofdrw-sign` 的 `org.ofdrw.sign.signContainer.GBT35275DSContainer.sign`
（GB/T 35275-2017 / GM/T 0099-2020 7.2.2 数字签名容器，签名类型为数字签名且签名算法使用 SM2 时签名值数据遵循 GB/T 35275）：
被封装内容（attached `eContent`）是**原文的 SM3 摘要**（或其 Base64 文本），`encryptedDigest` 是
对该 attached 内容的**真实 SM2-with-SM3 签名**（DER `SEQUENCE { r INTEGER, s INTEGER }`，GB/T 35276-2017 7.3），
结果由 [`SignedDataBuilder`](SIGNED-DATA-BUILDER.md) 包进 GM `ContentInfo` 信封。
本增量交付**签名生产容器层本身**：组合 [`Sm3ReferenceDigest`](SM2-SIGNATURE.md)（GB/T 32905 托管 SM3）、
[`Sm2Signature`](SM2-SIGNATURE.md) 托管签名原语与 [`SignedDataBuilder`](SIGNED-DATA-BUILDER.md) 写入路径，
是 [295 验证容器](SIGNED-DATA-VERIFY.md)的**生产侧对偶**——295 验证既有信封，296 从原文+合成私钥+合成证书生产信封。

**这是签名生产，不是证书信任评估，也不是完整 OFD 文档签名流程**：不做证书链/信任/CRL/OCSP 校验、不做有效期时间检查、
不读写任何真实 `SignedValue`/证书/私钥（私钥为**调用方提供的合成标量**，与已公开的 `Sm2Signature.Sign` 一致）、
不读写任何签名或加密 OFD 包、不生成印章外观、不执行/抓取任何外部资源。
生产的信封是**签名/摘要一致**的（可被 `SignedDataVerifier` 验证 `Result=true`）；证书信任状态恒为 `NOT_VERIFIED`。
上游同样把签名数学与证书信任分层（信任由调用方/容器另行处理），本端口忠实保持这一分层并显式声明边界。

- `Sign(original, privateKey, certificateDer, enableFileHashBase64=false, limits?)`：`original` 是**未预哈希的原文字节**，`privateKey` 是 32 字节大端合成 SM2 私钥标量，`certificateDer` 是签名证书 DER（其 SM2 公钥须与私钥对应，由调用方保证，忠实上游 `GBT35275DSContainer(cert, prvKey)` 信任调用方提供匹配对）。返回完整 GM `ContentInfo` 信封 DER。`enableFileHashBase64` 选择兼容变体——attached 内容（及签名消息）是摘要的 **Base64 文本**而非原始摘要。
- `SignWithFixedK(original, privateKey, certificateDer, k, enableFileHashBase64=false, limits?)`：用调用方固定 nonce `k` 签名，**仅用于标准已知答案测试**——固定或复用 `k` 会泄露私钥，绝不可用于真实密钥。返回与 `Sign` 相同的信封（确定性字节）。
- 记录 `SignedDataSignerLimits`：`MaxOriginalBytes = 1 MiB`、`MaxCertificateBytes = 1 MiB`；每项字节预算超限显式拒绝（证书预算透传给 `SignedDataBuilderLimits`）。
- 复用同程序集 `Sm3ReferenceDigest.HashData`（经 KAT 验证的真实 SM3）、`Sm2Signature.Sign`/`SignWithFixedK`/`DefaultUserId`/`FieldSize`（raw 64 字节 `r||s` 签名原语）、`DerWriter.Sequence`/`Integer`（raw→DER 桥接）、`SignedDataBuilder.Build`（结构装配，issuer `Name`+`serialNumber` 经 `X509Structure.IssuerAndSerialTlv` 从证书原样拷贝）。

## 签名生产语义（GB/T 35275 主约定，忠实上游 GBT35275DSContainer.sign）

```
1. digest   = SM3(original)                         -- 原文未预哈希，32 字节
2. attached = enableFileHashBase64 ? Base64Text(digest) : digest
                                                    -- 兼容变体：44 ASCII 字符 Base64 文本
3. raw      = Sm2Signature.Sign(privateKey, attached, DefaultUserId="1234567812345678")
                                                    -- 真实 SM2-with-SM3，e = SM3(ZA || attached)，raw 64 字节 r||s
                                                    -- SignWithFixedK 用固定 nonce k（仅 KAT）
4. derSig   = SEQUENCE { INTEGER r, INTEGER s }     -- raw→DER 桥接：各 32 字节大端幅度，最小/非负编码
                                                    -- （DerWriter.Integer 去前导零、高位补 0x00）
5. envelope = SignedDataBuilder.Build(attached, derSig, certificateDer)
                                                    -- version1、digestAlgorithm=sm3、digestEncryptionAlgorithm=sm2Sign、
                                                    -- content 恒附着 [0] EXPLICIT OCTET STRING(attached)、
                                                    -- certificates [0] IMPLICIT SET、每签名者一个 SignerInfo、无 CRL 无属性
```

- **签名消息是 attached 内容本身**：上游 `GBT35275DSContainer.sign` 先 `md.digest(inData)` 得摘要，可选 `Base64.encode`，再 `signatureFnc.update(plaintext); sign()` 对该内容（原始摘要或 Base64 文本）签名，`ZA` 用默认用户 ID `1234567812345678`。本端口 `Sm2Signature.Sign` 接收同一 attached 内容，忠实保持。
- **raw→DER 桥接是本增量的关键适配**：上游 BouncyCastle `Signature.sign()`（SM2withSM3）直接返回 DER `SEQUENCE{r,s}` 并传给 `SignedDataBuilder`；本端口 `Sm2Signature.Sign` 返回 **raw 64 字节 `r||s`**（与 290 原语一致），而 `SignedDataBuilder.Build` 把 signature 参数**原样拷贝**进 `encryptedDigest` OCTET STRING、295 `SignedDataVerifier` 把 `encryptedDigest` 解析为 DER `SEQUENCE{r,s}`。故生产容器先把 raw 桥接为最小/非负 DER `SEQUENCE{r,s}`（`DerWriter.Sequence(DerWriter.Integer(r), DerWriter.Integer(s))`），使生产的信封可被 295 验证容器逐字节接受。桥接与 295 `TryParseSignature` 的规范化（各 32 字节左补零）互逆。
- **证书原样拷贝、仅按 issuer+serial 定位**：`SignedDataBuilder` 从证书提取 issuer `Name` 与 `serialNumber` TLV 原样写入 `SignerInfo`，证书本身原样嵌入 `[0] certificates`；**不做**链构建、信任锚、CRL/OCSP、有效期或证书签名校验，也**不校验**证书公钥与私钥是否匹配（忠实上游信任调用方）。若调用方提供不匹配对，生产的信封结构良构但 `SignedDataVerifier` 返回 `Result=false`（CLI `Verified=false` 退出码 1，诚实报告）。
- **比上游更严/更窄**：固定 GM OID（sm3/sm2Sign/data/signedData）、version1、content 恒附着、单签名者（镜像上游单 cert+单 prvKey 容器；多签名者生产需多私钥，不在本容器范围）、无 CRL、无认证/非认证属性；每项字节预算显式拒绝。

## 严格性与拒绝（结构/预算抛错，CLI 退出码非 0；自验失败 Verified=false 退出码 1）

- `original`/`privateKey`/`certificateDer` 非 null（`ArgumentNullException`）；`original.Length ≤ MaxOriginalBytes`（`InvalidDataException`）。
- 私钥标量须 32 字节且在 `[1, n-2]`（`Sm2Signature`/`Sm2Curve.ParsePrivateScalar` 抛 `ArgumentException`）；固定 nonce `k` 须 32 字节且在 `[1, n-1]`（`ParseNonce`）。
- 证书非空、结构良构且 ≤ `MaxCertificateBytes`（`SignedDataBuilder`/`X509Structure` 抛 `ArgumentException`/`InvalidDataException`）。
- CLI 另限：`sign-signed-data` 的 `originalFile`/`certFile` 各 ≤ 1 MiB；`privateKeyHex`/`--k=<kHex>` 须 64 个十六进制字符（32 字节）；输出文件用 `FileMode.CreateNew`（已存在则拒绝）；报告含 `OriginalBytes/Sha256`、`CertificateBytes/Sha256`、`EnableFileHashBase64`、`FixedK`、`ExpectedDigest`、`AttachedContent`、`Der/DerBytes/DerSha256`、`ContentType/IsGmOid`、`Version`、`CertificateCount/SignerCount`、`Issuer/SerialNumber`、`EncryptedDigestHex`、`Verified/Hit`（经 `SignedDataVerifier` 自验）、`OutputFile`、`CertificateTrustStatus="NOT_VERIFIED"` 与 `Scope`。

## 合成已知答案（独立重算夹具，非真实签名容器）

`samples/documents/signed-data-sign/` 由独立纯 Python **SM3（GB/T 32905）+ SM2（GB/T 32918）+ DER 编码器从规范重算**（不是从 C# 实现反推），镜像上游 `GBT35275DSContainer.sign`：

- `sign-original.bin`（60 字节，SHA-256 `3e1a24ea…`）：合成原文 `GB/T 35275 signature production container synthetic original`。
- `sign-cert.der`（212 字节，SHA-256 `ee3833c5…`）：合成 v1 X.509，携带**真实合成 SM2 公钥** `0409f9df31…`（GB/T 32918.5 附录 A.2 公开示例密钥，由固定合成私钥推导，**非真实密钥**），但证书签名为占位 `deadbeef`；issuer `CN=Test CA`、subject `CN=SM2 Signer`、serial `0102030405`。
- `sign-signed-data.der`（443 字节，SHA-256 `00fdc872…`）：attached 内容为 `SM3(原文)`=`51cd1e0b…`，`encryptedDigest` 是对该摘要的**真实 SM2-with-SM3 签名**（固定合成 `k`）。发布 CLI `sign-signed-data --k=<kHex>` 必须**逐字节复现**这些字节，`verify-signed-data` 必须接受（`Result=true`、`ContentMatchesDigest=true`、`SignatureValid=true`）。
- `sign-signed-data-base64.der`（455 字节，SHA-256 `819d1c38…`）：Base64 摘要兼容变体——attached 内容（及签名消息）是摘要的 **Base64 文本**（44 ASCII 字符）；`ContentMatchesDigest=false`、`ContentIsBase64Digest=true`。
- `signed-data-sign-kat.json`：逐字段模型（`OriginalBytes/Sha256`、`PublicKey`、`ExpectedDigest`、`CertificateSha256`、`Primary/Base64` 的 `DerBytes/DerSha256`），`CertificateTrustStatus="NOT_VERIFIED"`、`Synthetic=true`。
- **不声称与任何已发布真实签名容器逐字节相等**；所有命令在 `Scope` 中声明这是**签名生产**、证书信任 `NOT_VERIFIED`，**不是**完整 OFD 文档签名流程或证书信任评估。OpenSSL 互操作夹具用**临时合成** SM2 密钥（**不提交**，遵守 increment-80 合成夹具约束）。

## 明确不覆盖

证书链/信任锚/CRL/OCSP 校验、有效期时间检查、证书公钥与私钥匹配校验（信任调用方）、detached（省略 `eContent`）内容、
认证/非认证属性（PKCS#9 变体）、多签名者生产（需多私钥）、PKCS#7/CMS 生产（仅国密 OID）、非 SM3/sm2Sign 算法、
完整 OFD 文档签名流程（`SignedValue`/`SignedInfo` XML 读写、印章外观、签名包写入，见 increment-80 约束）、
OFD 文档加密容器流程（FEK/IV/KDF/SM2-wrap/`EncryptInfo`/加密包读写）、SM2 密钥交换、
PEM/私钥文件加载、真实证书/私钥读取。
只读结构解析见 [SIGNED-DATA-STRUCTURE.md](SIGNED-DATA-STRUCTURE.md)，写入构建器见 [SIGNED-DATA-BUILDER.md](SIGNED-DATA-BUILDER.md)，
验证容器见 [SIGNED-DATA-VERIFY.md](SIGNED-DATA-VERIFY.md)，SM2 签名原语见 [SM2-SIGNATURE.md](SM2-SIGNATURE.md)，
SM2 密文结构见 [SM2-CIPHER-STRUCTURE.md](SM2-CIPHER-STRUCTURE.md)，SM2 加密见 [SM2-ENCRYPTION.md](SM2-ENCRYPTION.md)，
SM4 见 [SM4-CIPHER.md](SM4-CIPHER.md)，SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/SignedDataSignerTests.cs`（8 专项：`SignVerifiable` 随机 nonce 生产的信封被 295 验证容器接受、`FixedKKnownAnswer` 固定 `k` 确定性且逐字节等于独立 `Build(digest, SigDer(raw), cert)`、`Base64Variant` Base64 摘要变体可验证且签的是 Base64 文本、`RawToDerBridge` `encryptedDigest` 等于独立最小 DER `SEQUENCE{r,s}` 且前导零/高位补零正确、`RandomKVaries` 两次随机签名不同但均验证、`Refusals` null/坏长度/零标量/坏 nonce/空证书/畸形证书拒绝、`Budgets` 超尺寸预算拒绝、`Samples` 样例/报告确定性）。测试用公共 API + `SesStructureTests` 独立 DER 辅助构造**真实合成 SM2 公钥**证书与固定 `k` 签名交叉验证（测试程序集无 `InternalsVisibleTo`，不直接访问 `internal`）。
- `samples/documents/signed-data-sign/`（合成 `sign-original.bin`/`sign-cert.der`/`sign-signed-data.der`/`sign-signed-data-base64.der` 与 `signed-data-sign-kat.json`；`CertificateTrustStatus = NOT_VERIFIED`、`Synthetic = true`）。
- `scripts/acceptance_signed_data_sign.py`（独立纯 Python SM3+SM2+DER 从规范重算：生产 GM SignedData 要求发布 `sign-signed-data --k` CLI **逐字节复现**并比对约 21 个报告字段；`verify-signed-data` 接受生产信封；独立 Python 验签同一夹具；Base64 变体；随机 nonce 自验；提交样例复核；**OpenSSL 3.x SM2 互操作**——方向 A：C# 固定 `k` 签名经 `privkey_pem` 合成密钥被 OpenSSL `pkeyutl -verify` 接受、独立 Python 亦验；方向 B：临时生成 OpenSSL SM2 密钥、提取私钥标量喂给 C# 签名器、OpenSSL 验证 C# 签名、C# 验证容器接受该信封、`asn1parse` 确认良构；12 个拒绝/失败探针 {短私钥/零标量/非法私钥 hex/零 nonce/nonce=n/短 nonce/超尺寸原文/畸形证书/空证书/密钥证书不匹配/错误参数个数/输出已存在}）。本会话 72/72 检查通过（含 OpenSSL 双向互操作）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归；12 项 gm 专项 acceptance（signed-data/signed-data-builder/signed-data-verify/signed-data-sign/x509/sm2-cipher/sm2-encryption/sm2/sm4/ses-v1/ses-v4/ses-v5）复跑确认新增生产容器零回归。