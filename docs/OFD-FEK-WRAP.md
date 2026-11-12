# OFD 文件加密密钥（FEK）包装/解包原语（GM/T 0099-2020 附录 C）

## 范围

`Ofdrw.Tool.OfdFekProtection`（`src/Ofdrw.Tool/OfdFekProtection.cs`）与 CLI
`fek-kat` / `fek-wrap` / `fek-unwrap`：对 OFD **每用户文件加密密钥 FEK 的包装/解包密码步骤**做
**有界托管实现**，独立按 GM/T 0099-2020 附录 C 与 GB/T 32918.3-2016 5.4.3 KDF 编写，无原生提供器；
**原样组合**已交付的 `Sm3ReferenceDigest`（GB/T 32905）、`Sm4BlockCipher`（GB/T 32907，CBC/PKCS#7）、
`Sm2Encryption`（GB/T 32918.4，裸 C1C3C2）与 `Sm2CipherStructure`（GB/T 35276-2017 7.2 DER），
不修改任何被组合原语。对应上游 `ofdrw-crypto` 的 `UserPasswordEncryptor`/`UserPasswordDecryptor`
与 `UserCertEncryptor`/`UserCertDecryptor`（`ProtectionCaseID` 1.1.1 / 1.1.2）。

本增量只交付**FEK 包装/解包原语本身**，**不是 OFD 文档加密容器**：不做
`OFDEncryptor`/`OFDDecryptor`、不做 `EncryptInfo`/`DecyptSeed`/`UserInfo` 的 XML（反）序列化与
`decryptseed.dat` 容器读写、不做包集成、不做完整性保护或密钥管理——这些是后续增量。
调用方自带**合成密钥**；本模块不读取任何真实私钥、证书或真实文档，无网络。
`userCert` 作为**不透明 DER 载体**原样携带：本原语**不解析**它、**不从中提取公钥**、
**不校验** `publicKey` 与之对应（调用方责任）。

- `DeriveKek(password, limits?)`：由口令推导 16 字节 KEK = `SM3-KDF(password_UTF8, 16)`。
- `PasswordWrap(password, fek, iv, userName, userType?, limits?)`：口令包装（1.1.1），
  `EncryptedWK = SM4-CBC-PKCS7(KEK, IV, FEK[16])`（32 字节），IV 明文携带，返回 `OfdFekUserInfo`。
- `PasswordUnwrap(password, userInfo, limits?)`：口令解包（1.1.1），返回 `FekUnwrapResult(Fek[16], Iv[16])`；
  口令错误或数据损坏以 `InvalidDataException` 显式拒绝（对应上游“口令解密失败：口令错误或数据损坏”）。
- `CertWrap(publicKey, fek, iv, userCert, userName, userType?, limits?)`：证书包装（1.1.2），随机 nonce，
  `EncryptedWK = SM2Cipher DER(SM2-encrypt(publicKey, FEK[16]))`（C1C3C2），**只加密 16 字节 FEK**，IV 明文携带。
- `CertWrapWithFixedK(publicKey, fek, iv, k, userCert, userName, userType?, limits?)`：固定 nonce 证书包装，
  **仅用于标准已知答案测试**；固定/重用 `k` 会泄露共享秘密，切勿用于真实密钥。
- `CertUnwrap(privateKey, userInfo, limits?)`：证书解包（1.1.2），解析 `EncryptedWK` DER → 裸 C1C3C2 → SM2 解密；
  畸形 DER 报“cannot parse EncryptedWK DER”，错误密钥/篡改报“key mismatch or corrupt data”。
- `OfdFekLimits(MaxPasswordChars = 4096, MaxEncryptedWkBytes = 1 MiB, MaxCertificateBytes = 1 MiB)`：输入预算，超限显式拒绝。
- `FekUnwrapResult`：恢复的 FEK 与 IV，二者均校验为**恰好 16 字节**并防御性克隆（对应上游 `DecryptResult`）。
- `OfdFekUserInfo(EncryptCaseId, Iv, EncryptedWk, UserName?, UserType?, UserCert?)`：对应上游 `UserInfo`
  元素字段的**内存载体**（非 XML）；`UserType` 原样携带（缺省 null，上游读取时默认 "User"），
  口令模式 `UserCert` 为 null，证书模式为不透明 DER。
- 常量 `FekSize = IvSize = KekSize = 16`、`PasswordCaseId = "1.1.1"`、`CertCaseId = "1.1.2"`。

## 算法（GM/T 0099-2020 附录 C / GB/T 32918.3-2016 5.4.3）

```
口令保护（1.1.1）：
  KEK = KDF(password_UTF8, 16 字节)
  EncryptedWK = SM4-CBC-PKCS#7(KEK, IV[16], FEK[16])   → 32 字节（16 字节明文 + 整块填充）
  IV 明文携带；UserName 必填非空；UserCert = null

证书保护（1.1.2）：
  C1C3C2 = SM2-encrypt(publicKey, FEK[16])             （GB/T 32918.4，随机或固定 nonce k）
  EncryptedWK = SM2Cipher DER(C1C3C2)                  （GB/T 35276-2017 7.2 SEQUENCE{x,y,hash,cipherText}）
  只加密 16 字节 FEK；IV 明文携带；UserName 必填非空；UserCert = 不透明 DER 载体

KDF(Z, klen)：ct = 1；对 i = 1..ceil(klen/256 比特)：Ha_i = SM3(Z || ct(4 字节大端))，ct++；
  拼接 Ha_1||Ha_2||… 截断到 klen。口令 KEK 取 Z = password_UTF8、klen = 128 比特（16 字节），
  即 KEK = SM3(password_UTF8 || 0x00000001)[0..16]，与 Sm2Encryption.Kdf 计数器约定一致。

解包：
  口令：KEK = KDF(password_UTF8,16)；FEK = SM4-CBC-decrypt(KEK, IV, EncryptedWK)；校验 PKCS#7 与 FEK/IV 各 16 字节
  证书：解析 EncryptedWK DER → C1C3C2；FEK = SM2-decrypt(privateKey, C1C3C2)；校验 C3 与 FEK/IV 各 16 字节
```

- 口令 KEK 与 SM2 加密 KDF 共用同一 SM3 计数器约定；独立 Python 参考、OpenSSL SM3 与固定向量三重核对一致。
- 证书模式 `EncryptedWK` 是**真正的 GB/T 35276 SM2Cipher DER**，OpenSSL 可用对应 SM2 私钥直接解出 16 字节 FEK；
  反向 OpenSSL 加密的 FEK 密文也能被本 CLI 解包（独立 acceptance 双向核验）。
- FEK/IV 固定 16 字节（SM4 分组/密钥长度）；`FekUnwrapResult` 对二者长度严格校验并克隆，杜绝别名篡改。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 口令必须**非空**且 `≤ MaxPasswordChars`（UTF-16 字符）；`userName` 必须**非空**（口令/证书两模式皆然，对应上游）。
- FEK 与 IV 必须**各恰好 16 字节**；证书模式 `userCert` 必须**非空**且 `≤ MaxCertificateBytes`。
- 公钥必须 65 字节、`0x04` 前缀、坐标 `< p`、在曲线上（复用 `Sm2Encryption`/`Sm2Curve` 校验）；
  私钥 32 字节标量 `∈ [1, n-2]`；固定 `k` 32 字节 `∈ [1, n-1]`。
- 解包校验保护案例号（`EncryptCaseId` 必须等于该模式期望值）、IV 16 字节、`EncryptedWK` 非空且 `≤ MaxEncryptedWkBytes`。
- 口令错误/损坏（PKCS#7 校验失败）、`EncryptedWK` 非 16 倍数、证书 DER 畸形、SM2 `C3` 校验失败（篡改或错误密钥）均拒绝。
- 预算 `MaxPasswordChars` 必须 1..65536、`MaxEncryptedWkBytes`/`MaxCertificateBytes` 必须 1..64 MiB，否则 `ArgumentOutOfRangeException`。
- CLI 另限：FEK/IV 必须 32 hex、公钥 130 hex、私钥/`k` 64 hex、`userCert`/`EncryptedWK` 1..1048576 字节（2..2097152 hex）；
  报告 ≤ 4 MiB；非法十六进制由 `Convert.FromHexString` 抛 `FormatException`；`fek-wrap`/`fek-unwrap` 模式必须为 `password`/`cert`。

## 已知答案（合成夹具，独立重算 + OpenSSL 核验）

口令向量（`userName="alice"`、`userType="Owner"`）：

- password = `ofd-fek-password`，FEK = `000102030405060708090a0b0c0d0e0f`，IV = `101112131415161718191a1b1c1d1e1f`
- KEK = `b24fe62891c10b497f282c4067f9b7fa`
- EncryptedWK（32 字节）= `23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167`

证书向量（`userName="bob"`、`userType=null`，复用 GB/T 32918.4 公开示例私钥/nonce）：

- dB = `1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0`，
  k = `4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f`
- 公钥 = `04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119`
- FEK = `0f0e0d0c0b0a09080706050403020100`，IV = `1f1e1d1c1b1a19181716151413121110`
- EncryptedWK（SM2Cipher DER，123 字节）= `3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb02210084b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c0420465b75dddd985c2e8948c7b46fdc9bca78126179f3eabd0bfb5ac032570710680410bd0b46c748314a04f1121ecb2f9af717`
- userCert（**合成不透明载体占位，非真实证书**，34 字节）= `3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274`

示例私钥/nonce 是公开标准常量，FEK/IV/口令/userCert 为虚构合成占位，**不是真实密钥或证书**。
所有值由独立 Python（SM3 + SM4-CBC + SM2 + KDF + SM2Cipher DER）从上述输入重算，并经 OpenSSL 双向核验；
`fek-kat` 报告两模式的 KEK/公钥/EncryptedWK/解包往返与重算值并给出匹配布尔，全部匹配退出 0，否则退出 1。
第二组口令夹具（UTF-8 口令 `second-口令-pw-éñ`、不同 FEK/IV、无 userType）与第二组证书夹具
（不同密钥/FEK/IV/nonce、带 userType）验证 KDF 计数器、UTF-8 编码与 DER 包装。所有命令在 `Scope` 中声明这是
**有界 FEK 包装/解包原语**，**不是** OFD 文档加密容器、`UserInfo`/`DecyptSeed` XML、包集成或完整性保护。

## 明确不覆盖

OFD 文档加密容器流程（`OFDEncryptor`/`OFDDecryptor`、`EncryptInfo`/`DecyptSeed`/`UserInfo` XML 序列化与
`decryptseed.dat` 读写、包集成、内容 SM4-CBC 加解密编排、完整性保护、密钥管理）、`userCert` 的 X.509 解析与
公钥匹配/信任校验、SM2 密钥交换、PEM/私钥文件加载、真实证书/私钥读取。
被组合原语见 [SM4-CIPHER.md](SM4-CIPHER.md)、[SM2-ENCRYPTION.md](SM2-ENCRYPTION.md)、
[SM2-CIPHER-STRUCTURE.md](SM2-CIPHER-STRUCTURE.md)、[SM2-SIGNATURE.md](SM2-SIGNATURE.md)；
证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)，SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)。

## 验证

- `tests/Ofdrw.Tests/OfdFekProtectionTests.cs`（10 专项：口令 KAT、证书 KAT、口令/证书随机往返、
  载体字段（案例号/IV/UserCert/UserType）、KEK 独立推导（`SM3(utf8||0x00000001)[..16]`）、
  `FekUnwrapResult` 16 字节校验与克隆、拒绝（空口令/空用户名/坏长度/错误口令/篡改/错误密钥/畸形 DER/案例号不符）、
  预算拒绝、样例生成）。
- `samples/documents/ofd-fek-wrap/`（合成 `ofd-fek-kat.json`：口令 + 证书两模式固定向量；
  私钥为公开示例或虚构占位，userCert 为合成不透明载体）。
- `scripts/acceptance_ofd_fek_wrap.py`（独立 Python SM3 + SM4-CBC/PKCS#7 + SM2 加密 + GB/T 32918.3 KDF +
  GB/T 35276 SM2Cipher DER 实现，逐字段重算并与发布 CLI JSON 全等；提交样例复核；第二组口令/证书独立夹具交叉核对；
  随机 nonce 证书包装独立解密；UTF-8 口令 KDF 循环；当 OpenSSL 3.x 支持 SM2/SM3 时双向互操作——
  CLI 证书 `EncryptedWK` 由 OpenSSL 解出 FEK、OpenSSL 加密的 FEK 由 CLI 解包、SM3 一致；
  空口令/空用户名/坏长度/离曲线公钥/空证书/坏 `k`/错误口令/篡改/畸形 DER/坏模式等约 23 项拒绝退出 1）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归；
  被组合的 SM4/SM2 加密/SM2Cipher 原语未改动，专项回归确认无退化。