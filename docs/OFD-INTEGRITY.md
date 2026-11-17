# OFD 文档完整性保护容器（GM/T 0099-2020 §6.3 / §7.3：`OFDIntegrity` / `GMProtectSigner` / `OFDIntegrityVerifier` / `GMProtectVerifier`）

## 范围

`Ofdrw.Tool.OfdIntegrityProtection`（`src/Ofdrw.Tool/OfdIntegrityProtection.cs`）与 CLI
`protect-ofd-integrity` / `verify-ofd-integrity`：对 OFD **包级完整性保护（防篡改、防夹带）**做
**有界托管实现**，按 GM/T 0099-2020 §6.3 / §7.3 镜像上游 `ofdrw-crypto` 的
`OFDIntegrity` / `OFDIntegrityVerifier` / `GMProtectSigner` / `GMProtectVerifier`，
**原样组合**已交付的：

- `OfdEntryManifest` / `OfdEntryFile`（155，`OFDEntries.xml` 读写模型）
- `SignedDataSigner`（296，GB/T 35275 SM2-with-SM3 签名生成）
- `SignedDataVerifier`（295，GB/T 35275 SM2-with-SM3 签名验证）
- `OfdPackage` / `OfdPackageBuilder` / `PackagePath`（有界 ZIP 容器与规范路径检查）

所有被组合分量**均未修改**。

### 核心 API

- `OfdIntegrityProtectResult Protect(OfdPackage sourcePackage, OfdIntegrityProtectOptions options, OfdIntegrityLimits? limits = null)`：
  遍历包内全部受保护部件（排除 `OFDEntries.xml`、目标 `SignedValueLocation` 与旧清单已声明的签名值路径），
  生成规范化 `OFDEntries.xml`（`<ofd:DocEntries>` + `<ofd:SignedValueLoc>` + `<ofd:FileList>`），
  使用 `SignedDataSigner` 对 `OFDEntries.xml` 原文字节执行 GB/T 35275 SM2-with-SM3 签名写入 `SignedValueLocation`
  （默认 `/signedvalue.dat`），返回确定性保护后 OFD 包字节。同时适用于明文 OFD 与已加密 OFD（如先经 `OfdDocumentCrypto.Encrypt` 加密再保护）。
- `OfdIntegrityVerifyReport Verify(OfdPackage package, OfdIntegrityLimits? limits = null)`：
  对 `OFDEntries.xml` 先执行 GB/T 35275 密码学签名与 SM3 摘要认证（`SignedDataVerifier`），
  再比对实际 ZIP 条目与 `FileList` 声明集合：同时检测**未声明夹带文件（`UnexpectedFiles`）**、
  **声明但缺失文件（`MissingFiles`）**与**重复 ID/路径（`DuplicateIds` / `DuplicateLocations`）**。
  若包不含 `OFDEntries.xml`，明确返回 `HasIntegrityManifest = false, AllValid = false`（CLI 退出码 1）。
- `OfdIntegrityLimits`：`MaxParts=10000`、`MaxManifestBytes=2MiB`、`MaxSignedValueBytes=16MiB`、`MaxPartBytes=16MiB`、`MaxWorkBytes=128MiB`。

## 严格性与拒绝（每项显式抛错或判定无效，CLI 退出码 1）

- 必须存在 `OFD.xml`；`SignedValueLocation` 必须为规范路径且禁止指向 `/OFD.xml` 或 `/OFDEntries.xml`、禁止路径逃逸。
- 先验密码学签名再核对包文件集，拒绝篡改的 `OFDEntries.xml`、损坏/篡改的 `signedvalue.dat`、缺失签名值文件及公钥与私钥不匹配的证书。
- 扩展于上游只检额外文件的行为：同时报告缺失文件与重复 ID/位置。
- CLI 输出使用 `FileMode.CreateNew`（已存在拒绝）。

## 明确不覆盖

- X.509 证书链、信任锚、CRL/OCSP 吊销状态与有效期校验（`CertificateTrustStatus` 恒为 `NOT_VERIFIED`）。
- PEM / PKCS#12 私钥与证书文件读取（由调用方提供 32 字节合成私钥标量与 X.509 DER 证书）。
- 真实文档、真实私钥或真实证书读取；无网络访问。

## 验证

- `tests/Ofdrw.Tests/OfdIntegrityProtectionTests.cs`（8 专项：明文确定性保护/验证往返、已加密包外层完整性保护、Base64 变体与自定义 `SignedValueLoc` 覆盖清理、
  夹带未声明文件检测、缺失声明文件与重复 ID/FileLoc 检测、`OFDEntries.xml`/`signedvalue.dat`/错证书篡改检测、畸形/缺失 `SignedValue`/路径穿越拒绝、全套预算拒绝）。
- `scripts/acceptance_ofd_integrity.py`（27 项独立验收：明文/已加密/重保护三路径 + 独立 Python SM3/SM2/DER 验证与反向 Python 构建 + OpenSSL 3.5.9 `req -x509 -sm3` 与 `pkeyutl -verify` 互操作 + 夹带/删页/篡改/错参数拒绝探针）。
