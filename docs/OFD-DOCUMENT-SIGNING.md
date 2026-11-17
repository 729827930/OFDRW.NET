# OFD 文档签章与验章容器（GM/T 0099-2020 §7.2：`OFDSigner`/`OFDValidator`）

## 范围

`Ofdrw.Tool.OfdDocumentSigning`（`src/Ofdrw.Tool/OfdDocumentSigning.cs`）与 CLI
`create-ses-seal` / `sign-ofd` / `validate-ofd-signatures`：对 OFD **文档签章与密码学验章容器**做
**有界托管实现**，按 GM/T 0099-2020 §7.2、GB/T 35275-2017、GB/T 38540-2020 与 GM/T 0031-2025
镜像上游 `ofdrw-sign` 的 `OFDSigner` / `OFDValidator` / `GBT35275DSContainer` / `SESV4Container` /
`SESV5Container` / `GBT35275ValidateContainer` / `SESV4ValidateContainer` / `SESV5ValidateContainer`，
**组合**已交付的：

- `Sm3ReferenceDigest`（284，SM3 摘要与引用检查）与 SHA-256
- `Sm2Signature`（292，GB/T 32918.2 SM2-with-SM3 签名与验签）
- `SignedDataSigner`（296）与 `SignedDataVerifier`（295，GB/T 35275 SignedData 生成与验证）
- `SesStructure`（286/287）与 `SesStructureBuilder`（297，SES v4/v5 DER 读写）
- `X509Structure`（288，X.509 ASN.1 结构解析与 SM2 公钥提取）
- `OfdSignatureIndex` / `OfdSignatureDescription` / `OfdSignatureReferences`（`Signatures.xml` / `Signature.xml` 读写）
- `OfdPackage` / `OfdPackageBuilder` / `PackagePath`（有界 ZIP 容器与路径规范化）

仅新增 `SesStructureBuilder`（内部 `SealInfoV4`/`SealInfoV5`/`TbsV4`/`TbsV5` 暴露）与
`SignedDataVerify`（内部 `TryParseSignature` 暴露），其余基础原语与 XML 解析器未改写行为。

### 核心 API

- `byte[] CreateSignedSealV4(SesV4SealInfo info, byte[] makerCertDer, byte[] makerPrivateKey, byte[]? fixedK = null, SesBuilderLimits? limits = null)`
  及 `CreateSignedSealV5(...)`：对 `SES_SealInfo` DER 计算 SM2-with-SM3 签名并组装为已签章 `SESeal`（v4/v5）。
- `OfdDocumentSignResult Sign(OfdPackage sourcePackage, OfdDocumentSignOptions options, OfdDocumentSigningLimits? limits = null)`：
  对选定 `DocBody`（默认全部非自身/既有签章部件，至少覆盖 `OFD.xml` 与目标 `Document.xml`，支持 `PartFilter` 与 `StampAnnots`）
  计算 `SM3` 或 `SHA256`/`SHA-256` 摘要，生成规范化 `Signature.xml`，选择 `OfdDigitalSignContainerOptions`（GB/T 35275 `SignedData`）
  或 `OfdSesSignContainerOptions`（SES v4/v5 `SES_Signature`，内嵌签名 `SESeal` 与可选 `TimeStamp`）生成 `SignedValue.dat`，
  新建或追加 `Signatures.xml`（多签章自动串联 `Relative` 引用并分配规范 NCName ID `s001`/`s002`...），返回确定性签名后 OFD 包字节。
- `OfdDocumentValidateReport Validate(OfdPackage package, int documentIndex = 0, OfdDocumentValidateOptions? options = null, OfdDocumentSigningLimits? limits = null)`：
  校验多 `DocBody` 跨文档路径不别名、`Signatures.xml` `Relative` 链无自环/循环/缺失、每条引用摘要（`OFD.xml` 与 `Document.xml` 必覆盖）、
  `SignedValue.dat` 密码学签名（GB/T 35275 `SignedData` 或 SES v4/v5 `TBS_Sign` 原始 DER + `dataHash` + `propertyInfo`）、
  以及内嵌 `SESeal` 制章人签名（可用 `VerifySealSignature: false` / `--skip-seal` 跳过仅内章验证）；`CertificateTrustStatus` 恒为 `NOT_VERIFIED`。
- `OfdDocumentSigningLimits`：`MaxSignatures=64`、`MaxChainDepth=16`、`MaxReferencesPerSignature=4096`、
  `MaxPartBytes=16MiB`、`MaxSignedValueBytes=16MiB`、`MaxWorkBytes=128MiB`、`MaxXmlCharacters=4MiB`。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- `Signatures.xml` `Signature/@ID` 须为规范 XML `NCName`（如 `s001`，拒绝数字开头 `"1"`）。
- `StampAnnot/@PageRef` 须匹配目标 `Document.xml` 中实际页 ID；`CheckMethod` 仅支持 `SM3`/`SHA256`/`SHA-256`。
- 拒绝缺失 `OFD.xml` / 目标 `DocumentRoot`、跨 `DocBody` 签章部件别名、`Relative` 自引用/环/缺失、`Signature` 自引用自身 `Signature.xml`/`SignedValue.dat`、
  路径逃逸与预算超限。
- 篡改 `OFD.xml`、`Document.xml`、`Signature.xml`、`SignedValue.dat` 或内嵌 `SESeal` 时，`Validate` 原子判定 `AllValid = false` 且 CLI 退出码 1；
  CLI 创建输出使用 `FileMode.CreateNew`（已存在拒绝）。

## 明确不覆盖

- X.509 证书链、信任锚、CRL/OCSP 吊销状态与有效期验证（`CertificateTrustStatus` 恒为 `NOT_VERIFIED`）。
- PEM / PKCS#12 私钥与证书文件读取（由调用方提供 32 字节合成私钥标量与 X.509 DER 证书）。
- SES v1（GM/T 0031-2014）电子印章签章写入与验证、`ProtectSigner`/`GMProtectSigner` 加密完整性容器、版面签章外观渲染到 PDF/PNG。
- 真实文档、真实私钥或真实证书读取；无网络访问。

## 验证

- `tests/Ofdrw.Tests/OfdDocumentSigningTests.cs`（8 专项：GB/T 35275 签章/验章与确定性往返、`SHA256` 与 Base64 摘要变体、
  SES v4/v5 制章+签章+`StampAnnot`+时间戳、混合 `Relative` 多签章链、多 `DocBody` 隔离、`OFD.xml`/`Document.xml`/`Signature.xml`/`SignedValue.dat`/内章篡改检测、
  畸形包/坏链/错公钥证书/非 NCName ID 拒绝、全部预算限制拒绝）。
- `scripts/acceptance_ofd_document_signing.py`（39 项独立验收 + OpenSSL 3.5.9 SM2/SM3 互操作 + 已签发样本复核）。
- 回归脚本：`acceptance_signed_data_sign.py`（72/72）、`acceptance_signed_data_verify.py`（61/61）、
  `acceptance_ses_write.py`（164/164）、`acceptance_signature_diagnostics.py`、`acceptance_signature_digest_chains.py`。
