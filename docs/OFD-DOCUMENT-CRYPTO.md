# OFD 文档加解密容器（GM/T 0099-2020 附录 C：`OFDEncryptor`/`OFDDecryptor`）

## 范围

`Ofdrw.Tool.OfdDocumentCrypto`（`src/Ofdrw.Tool/OfdDocumentCrypto.cs`）与 CLI
`inspect-encrypted-ofd` / `encrypt-ofd` / `decrypt-ofd`：对 OFD **文档加解密容器编排**做
**有界托管实现**，按 GM/T 0099-2020 附录 C 镜像上游 `ofdrw-crypto` 的
`OFDEncryptor` / `OFDDecryptor` / `ContainerPath` / `ContainerFileFilter`，**原样组合**已交付的：

- `Sm4BlockCipher`（289，GB/T 32907 SM4-CBC-PKCS#7 内容加解密）
- `OfdFekProtection`（298，FEK 包装/解包原语：口令 `1.1.1` / 证书 `1.1.2`）
- `OfdDecryptSeed`（299，`decryptseed.dat` XML 读写与 FEK 载体桥接）
- `OfdEncryptions`（300，`Encryptions.xml` 解密入口描述符 XML 读写与 `MaxId`）
- `OfdEntriesMap`（301，`entriesmap.dat` 明密文映射表 XML 读写）
- `OfdPackage` / `OfdPackageBuilder` / `PackagePath`（有界 ZIP 容器与路径规范化）

所有被组合分量**均未修改**。

### 核心 API

- `OfdEncryptedPackageInspection Inspect(OfdPackage package, OfdDocumentCryptoLimits? limits = null)`：
  只读检查加密 OFD 的 `Encryptions.xml`、`decryptseed.dat` 与 `entriesmap.dat` 元数据（无需口令/私钥），
  校验 `Relative` 链无缺失/自引用/环、无路径别名或越界，并在反向链序下确认每个 `EPath` 存在。
  `CryptographicStatus` 恒为 `ENCRYPTED_UNVERIFIED`。
- `OfdEncryptResult Encrypt(OfdPackage sourcePackage, OfdEncryptOptions options, OfdDocumentCryptoLimits? limits = null)`：
  对选定包部件（默认除 `OFD.xml` 与既有加密元数据外全部部件，支持 `PartFilter`）使用 16 字节 FEK/IV 做 SM4-CBC-PKCS#7 加密，
  写入 `EPath`（默认加后缀 `.enc`），为同一保护案例（`1.1.1` 口令或 `1.1.2` 证书/SM2 公钥）的 1..N 个接收者包装 FEK 写入
  `decryptseed.dat`（默认 `/Encrypt_<id>/decryptseed.dat`），写入 `entriesmap.dat`（默认 `/Encrypt_<id>/entriesmap.dat`），
  并新建或追加 `Encryptions.xml`（再次加密时自动设置 `Relative` 指向前一次操作 ID）。
  支持随机 FEK/IV，亦支持调用方显式固定 FEK/IV/nonce `k`/`EncryptDate` 用于已知答案与确定性构建。
- `OfdDecryptResult Decrypt(OfdPackage encryptedPackage, IReadOnlyList<OfdDecryptionCredential> credentials, OfdDocumentCryptoLimits? limits = null)`
  及便捷入口 `DecryptWithPassword` / `DecryptWithPrivateKey`：
  校验 `Encryptions.xml` 与 `Relative` 链，按拓扑反向顺序（外层先解、内层后解）解包 FEK/IV（包括每条目独有 `DecryptSeedLoc` 覆盖），
  SM4-CBC 解密每个 `EPath` 写回 `Path`，清除所有已解密密文与加密元数据（包含 `Encryptions.xml`、`decryptseed.dat`、`entriesmap.dat`），
  在内存中完成全部校验与解密后输出可读明文 OFD 包；`CertificateTrustStatus` 恒为 `NOT_VERIFIED`。
- `OfdDocumentCryptoLimits`：`MaxEncryptInfos=64`、`MaxEntriesPerOperation=4096`、`MaxTotalEntries=16384`、
  `MaxUserInfosPerSeed=256`、`MaxPartBytes=16MiB`、`MaxWorkBytes=128MiB`、`MaxSeedsPerOperation=256`。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 必须存在 `OFD.xml`；`OFD.xml`、`Encryptions.xml` 与加密元数据绝不被加密或作为 `EncryptEntry` 目标。
- 单次 `Encrypt` 操作的接收者不可混用口令（`1.1.1`）与证书（`1.1.2`）（因 `DecyptSeed` 根属性 `EncryptCaseId` 单值约束）。
- 校验 `Relative` 链：重复 ID、缺失目标、自引用、循环引用均拒绝。
- 校验路径安全：`Path`/`EPath` 须为规范绝对包路径，拒绝 `..` 逃逸、反斜杠、控制字符、重复路径、`Path == EPath`、
  `DecryptSeedLoc == EntriesMapLoc`、跨层元数据别名或未加密部件碰撞。
- 口令错误、私钥错误、指定 `userName` 不匹配、密文篡改（PKCS#7 失败）、`EncryptedWK` 损坏、`entriesmap.dat ID` 与
  `EncryptInfo ID` 不一致、缺少密文部件均原子拒绝，无部分输出；CLI 输出使用 `FileMode.CreateNew`（已存在拒绝）。

## 明确不覆盖

- X.509 证书链/信任锚/CRL/OCSP/有效期校验（`1.1.2` 模式下 `UserCert` 作为不透明 DER 载体携带，`CertificateTrustStatus` 恒为 `NOT_VERIFIED`）。
- PEM / PKCS#12 私钥文件加载（由调用方提供 32 字节合成/测试标量或 `Encrypt` 公钥）。
- OFD 加密完整性签名容器（`GMProtectSigner` / `OFDIntegrity` / `ProtectSigner`）。
- 真实文档、真实私钥或真实证书读取；无网络访问。

## 验证

- `tests/Ofdrw.Tests/OfdDocumentCryptoTests.cs`（8 专项：口令 `1.1.1` 真实 OFD 往返与 `OfdReader` 可读性、证书 `1.1.2` 真实 OFD 往返、
  多接收者解包与 `userName` 过滤、链式 `Relative` 多层加密与局部 `PartFilter`、每条目 `DecryptSeedLoc` 覆盖解密与清理、
  0 字节部件与固定 FEK/IV/k 字节确定性、错口令/错密钥/篡改密文/坏链/路径穿越/别名拒绝、预算范围与超限拒绝）。
- `samples/documents/ofd-document-crypto/`（合成 `source.ofd`、`encrypted-password.ofd`、`encrypted-cert.ofd`、
  `ofd-document-crypto-kat.json`、`README.md`）。
- `scripts/acceptance_ofd_document_crypto.py`（独立纯 Python SM3 + SM4-CBC + SM2 + DER + `xml.etree` + `zipfile` 双向交叉核对 +
  OpenSSL 3.5.9 `pkeyutl -decrypt` 解包 `EncryptedWK` 与 `enc -sm4-cbc` 密文核验 + 链式多层 + 每条目 seed + 约 20 项拒绝探针，38 检查全过）。
- 全套独立测试、两次发布字节一致性核对、以及 `OfdFekProtection` / `OfdDecryptSeed` / `OfdEncryptions` / `OfdEntriesMap` / `Sm4BlockCipher` 定向回归零退化。
