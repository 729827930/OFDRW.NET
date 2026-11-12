# SM2Cipher ASN.1 结构封装（GB/T 35276-2017 7.2）

## 范围

`Ofdrw.Tool.Sm2CipherStructure`（`src/Ofdrw.Tool/Sm2CipherStructure.cs`）、最小 DER 编码器
`Ofdrw.Tool.DerWriter`（`src/Ofdrw.Tool/DerWriter.cs`）与 CLI
`inspect-sm2-cipher` / `sm2-cipher-wrap` / `sm2-cipher-unwrap`：对国密 SM2 密文的
**ASN.1 `SM2Cipher` 结构**做**有界只读解析与构建**，镜像上游 `ofdrw-gm` 的
`SM2Cipher.java`（`org.ofdrw.gm.sm2strut.SM2Cipher`，GBT 35276-2017 7.2 加密数据格式）。
本增量只交付**结构包装层本身**：在 DER `SEQUENCE` 与 GM/T 0009-2012 裸 `C1C3C2`
（`0x04||x1(32)||y1(32)||C3(32)||C2`，即 [SM2-ENCRYPTION.md](SM2-ENCRYPTION.md) 中
`Sm2Encryption` 原语产出的布局）之间双向转换。

**这是纯结构层，不做任何密码学**：不加密、不解密、不做 KDF、不校验 `C1` 是否在曲线上、
不校验 `C3` 标签。坐标的域范围/在曲线校验、`C3` 完整性校验与明文恢复都由
`Sm2Encryption.Decrypt` 负责，因此解析出的结构状态恒为 `NOT_VERIFIED`。上游
`SM2Cipher.java` 同样只是 ASN.1 包装（加解密数学由 BouncyCastle `SM2Engine` 完成），
本端口忠实保持这一分层。调用方自带**合成密钥/密文**；本模块不读取任何真实密钥、证书、
私钥或真实文档，也不读写任何加密 OFD 包。

- `Parse(der, limits?)`：把 DER `SM2Cipher` 解析为类型化记录 `Sm2Cipher`；对畸形 DER、错误元素数/标签、非最小或负坐标、`HASH` 非 32 字节、空或超预算 `CipherText`、尾随字节或输入预算超限抛错。
- `ToDer(cipher, limits?)`：把记录编码回最小 DER；对字段长度畸形或预算超限抛错。
- `ToC1C3C2(cipher, limits?)`：把记录转换为裸 `C1C3C2`（`0x04||x1||y1||C3||C2`）。
- `FromC1C3C2(c1c3c2, limits?)`：把裸 `C1C3C2` 拆分为记录；校验 `0x04` 前缀、固定字段宽度与非空有界 `C2`，**不**校验在曲线/`C3`。
- `Sm2Cipher(XCoordinate[32], YCoordinate[32], Hash[32], CipherText[])`：坐标为 32 字节左补零无符号大端幅值，`Hash` 为 32 字节 SM3 标签，`CipherText` 保持不透明。
- `Sm2CipherLimits(MaxInputBytes = 1 MiB, MaxCipherTextBytes = 1 MiB)`：输入与密文预算，超限显式拒绝。
- 常量 `CoordinateSize = 32`、`HashSize = 32`、`C1C3C2Overhead = 97`（`0x04||x1(32)||y1(32)||C3(32)` 头部，`C2` 之前）。
- `DerWriter`：`DerReader` 的最小编码对偶——定长最小长度、非负最小 `INTEGER`、原生 `OCTET STRING` 与 `SEQUENCE`；只发出 `SM2Cipher` 所需的形式。

## 结构（GB/T 35276-2017 7.2）

```
SM2Cipher ::= SEQUENCE {
    XCoordinate   INTEGER,               -- C1 点 x 坐标（无符号，≤ 32 字节幅值）
    YCoordinate   INTEGER,               -- C1 点 y 坐标（无符号，≤ 32 字节幅值）
    HASH          OCTET STRING SIZE(32), -- 明文 SM3 标签 C3
    CipherText    OCTET STRING           -- 密文 C2（与明文等长，非空）
}

裸 C1C3C2（GM/T 0009-2012）= 0x04 || x1(32) || y1(32) || C3(32) || C2
  ToC1C3C2：直接写 32 字节左补零幅值（不是 DER INTEGER 内容，可能含前导 0x00）。
  FromC1C3C2：读 0x04 前缀，x1=raw[1..33]、y1=raw[33..65]、C3=raw[65..97]、C2=raw[97..]。
```

- **DER `INTEGER` 编码**：坐标以无符号大端幅值存储；编码时剥去前导零，若首字节最高位为 1 则前置一个 `0x00`（保证非负且最小）。例如 `x=0x11c8…`（最高位 0）编码为 `02 20 ‖ 32 字节`，`y=0x84b5…`（最高位 1）编码为 `02 21 00 ‖ 32 字节`；小值 `1` 编码为 `02 01 01`，零编码为 `02 01 00`。
- **定长最小长度**：`< 0x80` 用单字节；否则用最短长形式（`0x81/0x82…`）。多千字节 `CipherText` 在编码器与 `DerReader` 两侧都走长形式。
- 解析复用共享只读 `DerReader`（定长最小长度、拒绝高标签号/不定长/非最小长形式/构造 `OCTET STRING`），并施加紧预算（`MaxDepth=4, MaxSequenceElements=8, MaxNodes=16`）。
- 与上游差异（**更严格**）：上游 `fromC1C3C2` 仅读掉前缀字节、不做任何校验；本端口要求 `0x04` 前缀、恰好 4 个元素、坐标非负最小且 ≤ 32 字节、`HASH` 恰 32 字节、`CipherText` 非空有界、无尾随字节。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 根必须为 `SEQUENCE` 且恰好 4 个元素；坐标必须为 `INTEGER`，`HASH`/`CipherText` 必须为原生 `OCTET STRING`（`0x04`，拒绝构造 `0x24`）。
- 坐标 `INTEGER` 必须 1..33 字节、非负（首字节最高位 0）、最小编码（拒绝冗余前导 `0x00`/`0xFF`）；幅值 ≤ 32 字节。
- `HASH` 必须恰 32 字节；`CipherText` 必须非空且 ≤ `MaxCipherTextBytes`；输入 ≤ `MaxInputBytes`；根后无尾随字节。
- `FromC1C3C2` 要求 `≥ 98` 字节、`0x04` 前缀、非空 `C2`；`ToDer`/`ToC1C3C2` 校验记录字段宽度（坐标/`Hash` 各 32 字节、`CipherText` 非空有界）。
- CLI 另限：`inspect-sm2-cipher` 文件 ≤ 1 MiB；`sm2-cipher-wrap` 输入 98..8289 字节（196..16578 hex）；`sm2-cipher-unwrap` 输入 1..8350 字节（2..16700 hex）；报告 ≤ 4 MiB；非法十六进制由 `Convert.FromHexString` 抛 `FormatException`。

## 已知答案（包装 291 固定 nonce 示例向量）

`Kat` 块包装 [SM2-ENCRYPTION.md](SM2-ENCRYPTION.md) 的 GB/T 32918.4-2016 附录 A.2 示例输入
（公开标准常量，**不是真实密钥**）独立重算并经 OpenSSL 核验的裸 `C1C3C2`（116 字节）：

- `C1C3C2 = 0411c88ae0…ca5c9c ‖ 0137e757…c0ab2ed ‖ d76b28b93a4b3765997a3bbc58f998731d0aa2`
- 对应最小 DER（126 字节）：
  `307c 0220 11c88ae0…389efb 022100 84b52d34…ca5c9c 0420 0137e757…c0ab2ed 0413 d76b28b9…1d0aa2`
  （`SEQUENCE(124)`：`INTEGER x(32)`、`INTEGER y(33, 前导 0x00)`、`OCTET STRING hash(32)`、`OCTET STRING C2(19)`）。
- `Synthetic` 块包装第二组 40 字节消息合成向量（DER 147 字节，`SEQUENCE` 长形式 `30 81 90`）。
- 该 DER 由独立 Python DER 编码器重算并与发布 CLI 逐字节比对；**不声称与某份已发布标准密文 DER 逐字节相等**，而是按示例输入独立重算并经 OpenSSL 双向核验。所有命令在 `Scope` 中声明这是**结构包装层**，`NOT_VERIFIED`，**不是** OFD 文档加密容器、加解密原语或密钥交换。

## 明确不覆盖

SM2 加解密数学/KDF/在曲线/`C3` 校验（见 [SM2-ENCRYPTION.md](SM2-ENCRYPTION.md) 的 `Sm2Encryption`）、
OFD 文档加密容器流程（FEK/IV/KDF/SM2-wrap/`EncryptInfo`/加密包读写）、SM2 密钥交换、
ASN.1 breadth（其它标签/构造形式/BER）、PEM/私钥文件加载、真实证书/私钥读取、
SM2 签名（见 [SM2-SIGNATURE.md](SM2-SIGNATURE.md)）。SM4 见 [SM4-CIPHER.md](SM4-CIPHER.md)，
SES 印章结构见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/Sm2CipherStructureTests.cs`（8 专项：KAT 包装/解包往返、坐标 `INTEGER` 最小编码边界 {1,2,0x80,0xFF,0,2²⁵⁶-1}、第二组合成夹具往返并解密、严格 DER 结构拒绝 {错误元素数/标签/非最小/负坐标/超长坐标/hash≠32/空密文/构造 OCTET STRING/尾随/非 SEQUENCE}、`C1C3C2` 转换与字段拒绝、预算拒绝与多千字节长形式往返、包装真实 `Sm2Encryption` 随机密文并解密、样例生成）。
- `samples/documents/sm2-cipher/`（合成 `sm2-cipher-kat.json`：`Kat` + `Synthetic` 两块，各含 `C1C3C2`/坐标/`Hash`/`CipherText`/`Der`/`DerBytes`；私钥均为公开示例或虚构占位）。
- `scripts/acceptance_sm2_cipher.py`（独立 Python DER 编码/行走 + SM2 加密 + SM3 KDF 实现，逐字段重算并与发布 CLI JSON 全等；提交样例复核并解密；第二组独立多块合成夹具与坐标编码边界交叉核对；当 OpenSSL 3.x 支持 SM2/SM3 时双向互操作：OpenSSL 加密产出的真实 `SM2Cipher` DER 经 C# 解包后由 Python 与 C# 解密、C# 重包装逐字节复现 OpenSSL DER、C# 加密→包装→OpenSSL 解密、Python 加密→C# 包装→OpenSSL 解密、OpenSSL 解密 C# 包装的 KAT DER；坏 DER/坏 `C1C3C2`/超尺寸/非法 hex 拒绝）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归。