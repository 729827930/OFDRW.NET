# SM2 数字签名原语（GB/T 32918，sm2p256v1）

## 范围

`Ofdrw.Tool.Sm2Signature`（`src/Ofdrw.Tool/Sm2Signature.cs`）与 CLI
`sm2-kat` / `sm2-keygen` / `sm2-sign` / `sm2-sign-fixed` / `sm2-verify`：对国密 SM2
椭圆曲线数字签名做**有界托管实现**，独立按 GB/T 32918 算法编写，无原生提供器；
摘要复用同程序集内部 `Sm3ReferenceDigest`（GB/T 32905）。对应上游 `ofdrw-gm`/`ofdrw-sign`
通过 BouncyCastle 使用的 SM2WithSM3 形状（`GBT35275DSContainer` 以 `new SM3.Digest()`
与 `GMObjectIdentifiers.sm2sign_with_sm3` 经 `java.security.Signature` 签名，默认用户 ID
`1234567812345678`）。本增量只交付**公钥签名/验签原语本身**，**不是 OFD 文档签名验证**：
不做证书链/信任校验、不解析 ASN.1/SES 容器、不做 SM2 加密（C1C3C2）、不做密钥交换、
不读写 `SignedData`/`SignerInfo`/`SES_Signature` 结构。调用方自带**合成密钥**；
本模块不读取任何真实密钥、证书、私钥或真实文档。

- `GenerateKeyPair()`：随机私钥标量 `d ∈ [1, n-2]` 及其公钥点，返回 `Sm2KeyPair(PrivateKey[32], PublicKey[65])`。
- `DerivePublicKey(privateKey)`：由 32 字节私钥标量推导 65 字节非压缩公钥 `0x04||X||Y`。
- `ComputeZA(publicKey, userId)`：`ZA = SM3(ENTL || ID || a || b || Gx || Gy || Px || Py)`，返回 32 字节。
- `Sign(privateKey, message, userId, limits?)`：随机 nonce `k` 签名（GB/T 32918.2），返回裸 64 字节 `r||s`。
- `SignWithFixedK(privateKey, message, userId, k, limits?)`：固定 nonce 签名，**仅用于标准已知答案测试**；固定/重用 `k` 会泄露私钥，切勿用于真实密钥。
- `Verify(publicKey, message, signature, userId, limits?)`：验签，返回 `bool`；非法签名返回 `false`，仅对畸形密钥/ID/签名长度或预算超限抛错。
- `Sm2Limits(MaxMessageBytes = 1 MiB)`：消息预算，超限显式拒绝。
- 常量 `FieldSize = 32`、`PrivateKeySize = 32`、`PublicKeySize = 65`、`SignatureSize = 64`；`DefaultUserId = "1234567812345678"u8`。

## 算法（GB/T 32918，曲线 sm2p256v1）

```
曲线：y² = x³ + ax + b mod p（256 位素域，余因子 1）
p  = FFFFFFFE FFFFFFFF FFFFFFFF FFFFFFFF FFFFFFFF 00000000 FFFFFFFF FFFFFFFF
a  = p - 3
b  = 28E9FA9E 9D9F5E34 4D5A9E4B CF6509A7 F39789F5 15AB8F92 DDBCBD41 4D940E93
n  = FFFFFFFE FFFFFFFF FFFFFFFF FFFFFFFF 7203DF6B 21C6052B 53BBF409 39D54123
Gx = 32C4AE2C 1F198119 5F990446 6A39C994 8FE30BBF F2660BE1 715A4589 334C74C7
Gy = BC3736A2 F4F6779C 59BDCEE3 6B692153 D0A9877C C62A4740 02DF32E5 2139F0A0

ZA = SM3(ENTL(2 字节, = ID 位长) || ID || a(32) || b(32) || Gx(32) || Gy(32) || Px(32) || Py(32))
e  = SM3(ZA || M)（作为整数）
签名：k ∈ [1, n-1]，(x1,y1) = k·G，r = (e + x1) mod n（r≠0 且 r+k≠n），
      s = ((1+d)^-1 · (k − r·d)) mod n（s≠0）
验签：r,s ∈ [1, n-1]，t = (r+s) mod n（t≠0），(x1,y1) = s·G + t·PA，R = (e + x1) mod n，R == r
```

- 标量乘采用 **Jacobian 坐标**（`X:Y:Z`，仿射 `x=X/Z², y=Y/Z³`，`Z=0` 为无穷远点），
  每次标量乘只做一次模逆（`ModPow(Z, p-2, p)`），倍点/点加公式见源码；与独立 Python 仿射参考、
  OpenSSL 及标准 KAT 三重核对一致。
- 私钥标量范围 `[1, n-2]`（保证 `1+d` 模 `n` 可逆）；随机 `k` 经 `RandomNumberGenerator` 拒绝采样取 `[1, n-1]`。
- 公钥校验：65 字节、`0x04` 前缀、`x,y < p`、在曲线上（`y² ≡ x³+ax+b`）；余因子 1 故在曲线即阶 `n`。
- 签名表示为**裸 64 字节 `r||s`**（各 32 字节大端）；上游 ASN.1 `SEQUENCE{INTEGER r, INTEGER s}`
  属容器层，不在本原语内（独立 acceptance 自行转 DER 与 OpenSSL 互操作）。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 私钥必须 32 字节且标量 `∈ [1, n-2]`；固定 `k` 必须 32 字节且 `∈ [1, n-1]`。
- 公钥必须 65 字节、`0x04` 前缀、坐标 `< p`、在曲线上；否则拒绝。
- 签名必须 64 字节（长度错误抛错）；`r/s` 越界为**验签失败**（返回 `false`，退出 0），非格式错误。
- 用户 ID `≤ 8191` 字节（ENTL 为 16 位位长）；消息超过 `MaxMessageBytes` 拒绝；`MaxMessageBytes` 必须 1..64 MiB。
- 固定 `k` 产生退化签名（`r=0`、`r+k=n` 或 `s=0`）拒绝。
- CLI 另限：私钥/`k` 必须 64 hex、公钥 130 hex、签名 128 hex；消息 ≤ 8192 字节（16384 hex）、
  用户 ID ≤ 8191 字节（16382 hex）；报告 ≤ 4 MiB；非法十六进制由 `Convert.FromHexString` 抛 `FormatException`。

## 已知答案（GB/T 32918.5-2017 附录 A.2，公开标准示例）

- `dA = 3945208F7B2144B13F36E38AC6D39F95889393692860B51A42FB81EF4DF7C5B8`
- 公钥 `04 || 09F9DF31…56F35020 || CCEA490C…2DA9AD13`
- ID = `1234567812345678`（ENTL=0x0080），M = `message digest`
- `k = 59276E27D506861A16680F3AD9C02DCCEF3CC1FA3CDBE4CE6D54B80DEAC1BC21`
- `ZA = b2e14c5c79c6df5b85f4fe7ed8db7a262b9da7e07ccb0ea9f4747b8ccda8a4f3`
- `e  = f0b43e94ba45accaace692ed534382eb17e6ab5a19ce7b31f4486fdfc0d28640`
- `r  = F5A03B0648D2C4630EEAC513E1BB81A15944DA3827D5B74143AC7EACEEE720B3`
- `s  = B1B6AA29DF212FD8763182BC0D421CA1BB9038FD1F7F42D4840B69C485BBC1AA`
- 示例私钥是公开标准常量，**不是真实密钥**；`sm2-kat` 报告推导公钥/ZA/签名与标准值并给出匹配布尔，
  全部匹配退出 0，否则退出 1。所有 SM2 命令在 `Scope` 中声明这是**裸原语**，
  **不是** OFD 文档签名验证或证书信任校验。

## 明确不覆盖

OFD 文档签名验证容器流程（`SignedData`/`SignerInfo`/`SES_Signature`/`GBT35275Validate`）、
证书链/信任与 CRL/OCSP、ASN.1/DER breadth、SM2 加密（C1C3C2，上游 `SM2Cipher`）、
SM2 密钥交换、PEM/私钥文件加载、真实证书/私钥读取、时间戳、SM2 公钥恢复。
SM4 见 [SM4-CIPHER.md](SM4-CIPHER.md)，SM3 见 `Sm3ReferenceDigest`，
SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/Sm2SignatureTests.cs`（8 专项：标准 A.2 签名 KAT、公钥推导与曲线成员、
  随机 nonce 签验往返、篡改签名/消息/错误密钥/错误 ID 失败、非法标量/点/范围拒绝、
  用户 ID ENTL 边界、消息预算拒绝、样例生成）。
- `samples/documents/sm2-signature/`（合成 `sm2-kat.json`：标准 KAT + 第二组合成密钥向量；
  私钥均为公开示例或虚构占位）。
- `scripts/acceptance_sm2.py`（独立 Python SM2+SM3 实现，逐字段重算并与发布 CLI JSON 全等；
  提交样例复核；第二组独立合成夹具交叉核对；`sm2-keygen`/`sm2-sign` 随机输出独立推导公钥并验签；
  当 OpenSSL 3.x 支持 SM2/SM3 时双向互操作并验证 C# CLI 实际签名；坏密钥/坏公钥/离曲线/坏签名/
  越界 k/超尺寸消息与 ID/非法 hex 拒绝）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归。