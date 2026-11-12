# SM2 公钥加密原语（GB/T 32918.4，sm2p256v1）

## 范围

`Ofdrw.Tool.Sm2Encryption`（`src/Ofdrw.Tool/Sm2Encryption.cs`）与 CLI
`sm2-enc-kat` / `sm2-enc-keygen` / `sm2-encrypt` / `sm2-enc-fixed` / `sm2-decrypt`：对国密 SM2
椭圆曲线公钥加密做**有界托管实现**，独立按 GB/T 32918.4 算法编写，无原生提供器；
摘要复用同程序集内部 `Sm3ReferenceDigest`（GB/T 32905），曲线运算复用与签名共享的
`Sm2Curve`（sm2p256v1，Jacobian 坐标）。对应上游 `ofdrw-gm` 通过 BouncyCastle 使用的
`SM2Cipher`（`SM2Engine` 模式 `C1C3C2`）。本增量只交付**公钥加密/解密原语本身**，
输出 GM/T 0009-2012 裸 `C1C3C2` 布局，**不是 OFD 文档加密容器**：不做文件加密密钥
FEK/IV/KDF/SM2-wrap/`EncryptInfo` 流程、不做 ASN.1 `SM2Cipher`（GB/T 35276-2017 7.2）
`SEQUENCE` 包装、不做 SM2 密钥交换、不读写任何加密 OFD 包。调用方自带**合成密钥**；
本模块不读取任何真实密钥、证书、私钥或真实文档。

- `GenerateKeyPair()`：随机私钥标量 `d ∈ [1, n-2]` 及其公钥点，返回 `Sm2KeyPair(PrivateKey[32], PublicKey[65])`。
- `DerivePublicKey(privateKey)`：由 32 字节私钥标量推导 65 字节非压缩公钥 `0x04||X||Y`。
- `Encrypt(publicKey, message, limits?)`：随机 nonce `k` 加密（GB/T 32918.4），返回裸 `C1||C3||C2`。
- `EncryptWithFixedK(publicKey, message, k, limits?)`：固定 nonce 加密，**仅用于标准已知答案测试**；固定/重用 `k` 会泄露共享秘密，切勿用于真实密钥。
- `Decrypt(privateKey, cipherText, limits?)`：解密裸 `C1C3C2`，返回明文；对畸形密钥/密文、离曲线 `C1`、全零 KDF、`C3` 校验失败（篡改或错误密钥）或预算超限抛错。
- `Sm2Limits(MaxMessageBytes = 1 MiB)`：消息预算（与签名共用同一记录），超限显式拒绝。
- 常量 `FieldSize = 32`、`PrivateKeySize = 32`、`PublicKeySize = 65`、`HashSize = 32`、`OverheadSize = 97`（`0x04||x1(32)||y1(32)||C3(32)` 头部，`C2` 之前）。

## 算法（GB/T 32918.4，曲线 sm2p256v1）

```
曲线：y² = x³ + ax + b mod p（256 位素域，余因子 1）
p  = FFFFFFFE FFFFFFFF FFFFFFFF FFFFFFFF FFFFFFFF 00000000 FFFFFFFF FFFFFFFF
a  = p - 3
b  = 28E9FA9E 9D9F5E34 4D5A9E4B CF6509A7 F39789F5 15AB8F92 DDBCBD41 4D940E93
n  = FFFFFFFE FFFFFFFF FFFFFFFF FFFFFFFF 7203DF6B 21C6052B 53BBF409 39D54123
Gx = 32C4AE2C 1F198119 5F990446 6A39C994 8FE30BBF F2660BE1 715A4589 334C74C7
Gy = BC3736A2 F4F6779C 59BDCEE3 6B692153 D0A9877C C62A4740 02DF32E5 2139F0A0

加密（M 非空，PB 为接收方公钥点）：
  k ∈ [1, n-1]，C1 = k·G（编码 0x04||x1||y1，65 字节）
  (x2,y2) = k·PB
  t = KDF(x2||y2, len(M)·8 比特)（t 全零则重选 k）
  C2 = M XOR t
  C3 = SM3(x2 || M || y2)
  输出 = C1 || C3 || C2（GM/T 0009-2012 裸布局）

KDF(Z, klen)：ct = 1；对 i = 1..ceil(klen/256)：Ha_i = SM3(Z || ct(4 字节大端))，ct++；
  拼接 Ha_1||Ha_2||… 并截断到 klen 比特（本原语消息按字节对齐，取 klen/8 字节）。

解密（dB 为接收方私钥标量）：
  解析 C1（校验 0x04 前缀、坐标 < p、在曲线上），(x2,y2) = dB·C1
  t = KDF(x2||y2, len(C2)·8)（t 全零则拒绝）
  M = C2 XOR t
  u = SM3(x2 || M || y2)；当且仅当 u == C3 接受，否则拒绝
```

- 标量乘采用 **Jacobian 坐标**（`X:Y:Z`，仿射 `x=X/Z², y=Y/Z³`，`Z=0` 为无穷远点），
  每次标量乘只做一次模逆（`ModPow(Z, p-2, p)`），与签名原语共享 `Sm2Curve`；
  与独立 Python 仿射参考、OpenSSL 及固定 nonce 示例向量三重核对一致。
- 私钥标量范围 `[1, n-2]`；随机 `k` 经 `RandomNumberGenerator` 拒绝采样取 `[1, n-1]`。
- 公钥/`C1` 校验：65 字节、`0x04` 前缀、`x,y < p`、在曲线上（`y² ≡ x³+ax+b`）；余因子 1 故在曲线即阶 `n`。
  解密时 `C1` 是临时公钥点 `k·G`，格式与公钥相同，复用同一 `ParsePublicPoint` 校验。
- 密文表示为**裸 `C1||C3||C2`**（`C1` 65 字节、`C3` 32 字节、`C2` 与明文等长）；
  上游 ASN.1 `SM2Cipher SEQUENCE{INTEGER x, INTEGER y, OCTET STRING hash, OCTET STRING cipherText}`
  属容器层，不在本原语内（独立 acceptance 自行转 DER 与 OpenSSL 互操作）。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 私钥必须 32 字节且标量 `∈ [1, n-2]`；固定 `k` 必须 32 字节且 `∈ [1, n-1]`。
- 公钥必须 65 字节、`0x04` 前缀、坐标 `< p`、在曲线上；否则拒绝。
- 消息必须**非空**（空消息在随机 nonce 循环之前拒绝，避免零长 KDF 导致的全零流死循环）；
  消息超过 `MaxMessageBytes` 拒绝；`MaxMessageBytes` 必须 1..64 MiB。
- 密文必须 `≥ 97` 字节（`C1||C3` 头部）；`C1` 离曲线、共享秘密为无穷远点、KDF 全零均拒绝。
- `C3` 校验失败（密文篡改或错误私钥）拒绝；固定 `k` 产生退化共享秘密或全零 KDF 拒绝。
- CLI 另限：私钥/`k` 必须 64 hex、公钥 130 hex；消息 1..8192 字节（2..16384 hex）、
  密文 98..8289 字节（196..16578 hex）；报告 ≤ 4 MiB；非法十六进制由 `Convert.FromHexString` 抛 `FormatException`。

## 已知答案（GB/T 32918.4-2016 附录 A.2 示例输入，公开标准常量）

- `dB = 1649AB77A00637BD5E2EFE283FBF353534AA7F7CB89463F208DDBC2920BB0DA0`
- 公钥 `PB = 04 || 191BFF81…5044DCB1 || E2F7888A…855EF119`
- M = `encryption standard`（`656e6372797074696f6e207374616e64617264`，19 字节）
- `k = 4C62EEFD6ECFC2B95B92FD6C3D9575148AFA17425546D49018E5388D49DD7B4F`
- 独立重算并 OpenSSL 核验的裸密文：
  - `C1 = 0411c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb84b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c`
  - `C3 = 0137e757931553826a245a0baef73e2a693a861c6e93509cda65c2b97c0ab2ed`
  - `C2 = d76b28b93a4b3765997a3bbc58f998731d0aa2`
  - `C1C3C2`（116 字节）= `C1 || C3 || C2`
- 示例私钥/nonce 是公开标准常量，**不是真实密钥**。本向量按上述**示例输入独立重算**并经
  OpenSSL 双向核验，**不声称与某份已发布标准密文逐字节相等**（标准附录密文排版与裸 `C1C3C2`
  字节序存在差异）；`sm2-enc-kat` 报告推导公钥/密文/解密往返与重算值并给出匹配布尔，
  全部匹配退出 0，否则退出 1。第二组合成夹具（40 字节消息，跨 2 个 KDF 块）验证计数器与截断。
  所有 SM2 加密命令在 `Scope` 中声明这是**裸原语**，**不是** OFD 文档加密容器、ASN.1 `SM2Cipher` 包装或密钥交换。

## 明确不覆盖

OFD 文档加密容器流程（FEK/IV/KDF/SM2-wrap/`EncryptInfo`/加密包读写）、
ASN.1 `SM2Cipher`（GB/T 35276-2017 7.2）`SEQUENCE` 包装与 DER breadth、SM2 密钥交换、
PEM/私钥文件加载、真实证书/私钥读取、SM2 签名（见 [SM2-SIGNATURE.md](SM2-SIGNATURE.md)）。
SM4 见 [SM4-CIPHER.md](SM4-CIPHER.md)，SM3 见 `Sm3ReferenceDigest`，
SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/Sm2EncryptionTests.cs`（9 专项：固定 nonce 示例 KAT、跨多 KDF 块夹具、
  公钥推导与曲线成员、随机 nonce 加解密往返、多块长度往返 {31,32,33,63,64,65,100,256,1000}、
  篡改 `C3`/`C2`/错误密钥/离曲线 `C1` 拒绝、非法标量/点/范围/空消息拒绝、消息预算拒绝、样例生成）。
- `samples/documents/sm2-encryption/`（合成 `sm2-enc-kat.json`：固定 nonce 示例 + 第二组跨块合成向量；
  私钥均为公开示例或虚构占位）。
- `scripts/acceptance_sm2_enc.py`（独立 Python SM2 加密 + KDF 实现，逐字段重算并与发布 CLI JSON 全等；
  提交样例复核；第二组独立多块合成夹具交叉核对；`sm2-enc-keygen`/`sm2-encrypt` 随机输出独立推导公钥并解密；
  当 OpenSSL 3.x 支持 SM2/SM3 时经 GB/T 35276 `SM2Cipher` DER 包装/解包双向互操作并核验 C# CLI 实际密文；
  坏密钥/坏公钥/离曲线/空消息/超尺寸消息与密文/篡改 `C3`/非法 hex 拒绝）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归。