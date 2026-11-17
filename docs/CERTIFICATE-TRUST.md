# PEM 加载与 X.509 SM2 证书链、扩展约束、有效期及离线 CRL 信任验证

## 范围

`Ofdrw.Tool.PemLoader` 与 `Ofdrw.Tool.OfdCertificateTrust`（`src/Ofdrw.Tool/OfdCertificateTrust.cs`）及 CLI
`inspect-pem` / `create-sm2-cert` / `create-sm2-crl` / `verify-cert-chain`，按 RFC 5280 / RFC 7468 / GB/T 32918
镜像上游 `ofdrw-gm` 的 `PEMLoader` / `CertTools` / `PKCGenerate` 能力子集，并在
`OfdDocumentSigning.Validate`（`--trust-anchor`/`--intermediate`/`--crl`/`--time`）与
`OfdIntegrityProtection.Verify` 中提供可选真实证书信任评估。**全纯托管 ASN.1/SM2 实现**，不触碰系统证书存储或 PFX 密钥库。

### 核心 API

- `PemLoader`：有界解析与导出 PEM 文本（`MaxPemBytes=2MiB`、`MaxBlocks=64`、`MaxDecodedBytes=1MiB`）：
  - `LoadCertificatesFromPem` / `ExportCertificatePem`（`CERTIFICATE`，支持多证书捆绑）
  - `LoadCrlsFromPem` / `ExportCrlPem`（`X509 CRL`）
  - `LoadPublicKeyFromPem` / `ExportPublicKeyPem`（SPKI `PUBLIC KEY`，SM2 65 字节非压缩点）
  - `LoadPrivateKeyFromPem` / `ExportPrivateKeyPkcs8Pem`（PKCS#8 `PRIVATE KEY` 与 SEC1 `EC PRIVATE KEY`，兼容短标量左补零；拒绝加密 PKCS#8）
- `OfdCertificateTrust`：
  - `CreateSignedCertificate` / `CreateSignedCrl` / `ParseCrl`：纯托管构造 SM2-with-SM3 X.509 v3 证书（`BasicConstraints`、`KeyUsage`、`UTCTime`/`GeneralizedTime`）与 v2 CRL。
  - `VerifyChain(leafCertDer, OfdTrustVerificationOptions?, limits?)`：
    1. 未提供 `TrustAnchors` 时诚实返回 `Status = "NOT_VERIFIED", Trusted = false`（完全兼容 303/304 默认行为）。
    2. 校验 `[NotBefore, NotAfter]` 有效期（支持 `UTCTime` RFC 5280 滑动窗口与 `GeneralizedTime`，返回 `NOT_YET_VALID` / `EXPIRED`）。
    3. 按 `Issuer == Parent.Subject` 与有界 `MaxChainDepth` 解析信任路径，校验 `BasicConstraints(cA=true, pathLenConstraint)`、
       `KeyUsage(keyCertSign)`，并用 `Sm2Signature.Verify` 对 `TBSCertificate` 原始 DER 验签（同时支持 GM/T 0009 默认 `1234567812345678` 与 OpenSSL RFC 8998 空 `distid`，失败返回 `INVALID_CHAIN` 或 `UNTRUSTED`）。
    4. 使用颁发者 CA 公钥验证离线 CRL 签名，检查序列号是否命中已吊销列表（返回 `REVOKED`）；全部通过返回 `VERIFIED`。
- `OfdDocumentSigning.Validate`（`OfdDocumentValidateOptions.Trust`）与 `OfdIntegrityProtection.Verify(package, trust)`：
  接入上述链验证，传入锚点时将报告的 `CertificateTrustStatus` 更新为 `VERIFIED` 或具体失败状态并同步判定 `AllValid`。

## 明确不覆盖

- 加密 PKCS#8（`ENCRYPTED PRIVATE KEY`）、PKCS#12/PFX 容器与在线网络 OCSP/AIA/CDP 拉取（全离线设计）。
- 非 SM2 证书链（RSA / ECDSA P-256）签名验证与 OS 证书库写入。

## 验证

- `tests/Ofdrw.Tests/OfdCertificateTrustTests.cs`（8 专项：PEM 往返与 SEC1 短标量、3 级 CA→Intermediate→Leaf 链与确定性、自签锚点与 `NOT_VERIFIED`、`UTCTime`/`GeneralizedTime` 边界、离线 CRL 吊销与 CRL 篡改、`BasicConstraints`/`pathLen`/`KeyUsage` 与签名篡改、`OfdDocumentSigning` 与 `OfdIntegrityProtection` 集成与预算拒绝）。
- `scripts/acceptance_certificate_trust.py`（29 项独立验收：CLI 3 级链生成/验证、签章与完整性包 `--trust-anchor`/`--intermediate`/`--crl` 验证、OpenSSL 3.5.9 生成 SM2 Root CA/SEC1/PKCS#8/Leaf 双向交叉验签，29/29 通过）。
