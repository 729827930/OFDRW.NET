# SM4 分组密码原语（GB/T 32907-2016）

## 范围

`Ofdrw.Tool.Sm4BlockCipher`（`src/Ofdrw.Tool/Sm4BlockCipher.cs`）与 CLI
`sm4-kat` / `sm4-cipher`：对国密 SM4 分组密码做**有界托管实现**，独立按 GB/T 32907-2016
算法编写，无原生提供器。对应上游 `ofdrw-crypto` 通过 BouncyCastle 使用的 SM4 形状
（`OFDEncryptor` 以 `new PaddedBufferedBlockCipher(new CBCBlockCipher(new SM4Engine()), new PKCS7Padding())`
做内容加密，FEK/IV 各 16 字节）。本增量只交付**密码原语本身**，
**不是 OFD 文档加解密**：不生成 FEK/IV、不做口令 KDF、不做 SM2 密钥包装、
不读写 `EncryptInfo`/`DecyptSeed`/`EncryptEntries` 结构、不做完整性保护、不做密钥管理。
调用方自带**合成密钥**；本模块不读取任何真实密钥、证书、私钥或真实文档。

- `EncryptBlock(key, input, output)` / `DecryptBlock(key, input, output)`：单个 16 字节裸块变换（无填充），即 GB/T 32907 核心。
- `EncryptCbc(key, iv, plaintext, limits?)` / `DecryptCbc(key, iv, ciphertext, limits?)`：SM4-CBC + PKCS#7（上游内容加密模式），返回新字节数组。
- `Sm4Limits(MaxInputBytes = 16 MiB)`：输入预算，每项超限显式拒绝。
- 常量 `BlockSize = 16`、`KeySize = 16`。

## 算法（GB/T 32907-2016，与上游 BouncyCastle SM4Engine 对齐）

```
密钥扩展：K0..K3 = MK0..MK3 ^ FK；rk_i = K_{i+4} = K_i ^ T'(K_{i+1} ^ K_{i+2} ^ K_{i+3} ^ CK_i)
轮函数：  X_{i+4} = X_i ^ T(X_{i+1} ^ X_{i+2} ^ X_{i+3} ^ rk_i)，i = 0..31
输出：    (Y0,Y1,Y2,Y3) = (X35,X34,X33,X32)（末四字逆序）
T  = L ∘ τ；T' = L' ∘ τ；τ 为 4 字节 S 盒代换
L(B)  = B ^ (B<<<2) ^ (B<<<10) ^ (B<<<18) ^ (B<<<24)
L'(B) = B ^ (B<<<13) ^ (B<<<23)
FK = {0xA3B1BAC6,0x56AA3350,0x677D9197,0xB27022DC}；CK_{i,j} = (4i+j)*7 mod 256（程序化生成）
解密：与加密同一变换，轮密钥逆序（rk31..rk0）
```

- S 盒为 GB/T 32907 固定 256 字节表；`FK` 固定；`CK` 按公式程序化生成（避免硬编码抄写错误）。
- CBC：逐块 `C_i = E(P_i ^ C_{i-1})`，`C_{-1} = IV`；解密 `P_i = D(C_i) ^ C_{i-1}`。
- PKCS#7：填充长度 `pad = 16 - len % 16`（1..16），追加 `pad` 个值为 `pad` 的字节；
  解密严格校验末字节 `pad ∈ 1..16` 且末尾 `pad` 个字节全等于 `pad`，否则拒绝。
- 裸块变换支持输入/输出同缓冲区（先读完四字输入再写输出）。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 密钥必须 16 字节；CBC IV 必须 16 字节；裸块输入/输出必须 16 字节。
- CBC 密文必须非空且为 16 字节整数倍；PKCS#7 填充非法（`pad=0`、`pad>16`、填充字节不一致）拒绝。
- 输入超过 `MaxInputBytes` 拒绝；`MaxInputBytes` 必须 1..64 MiB。
- CLI `sm4-cipher` 另限：密钥/IV 必须 32 个十六进制字符，数据 ≤ 4096 字节（8192 hex），报告 ≤ 4 MiB；
  非法十六进制由 `Convert.FromHexString` 抛 `FormatException`。

## 已知答案（GB/T 32907-2016 附录 A，公开标准示例）

- 单块：key = plaintext = `0123456789ABCDEFFEDCBA9876543210` → ciphertext `681EDF34D206965E86B3E94F536E4246`。
- 100 万次迭代：同一密钥反复加密 → `595298C7C6FD271F0402F804C33D3F66`。
- 示例密钥是公开标准常量，**不是真实密钥**；`sm4-kat` 报告计算值与标准值并给出匹配布尔，
  全部匹配退出 0，否则退出 1。报告恒置 `CryptographicStatus = "NOT_VERIFIED"`（原语自检不代表任何签名/认证）。

## 明确不覆盖

OFD 文档加解密容器流程（`OFDEncryptor`/`OFDDecryptor`）、FEK/IV 生成与随机数、口令 KDF 派生 KEK、
SM2 证书密钥包装（C1C3C2）、`EncryptInfo`/`DecyptSeed`/`EncryptEntries`/`UserInfo` 等 XML 结构、
完整性保护（`GMProtectSigner`/`GMProtectVerifier`）、`ProtectionCaseID` 方案协商、密钥管理、
ECB/CTR/CFB/OFB 等其他模式、GM/T 系列其他算法。SM2、SM3 提供器 breadth 与证书链/验签亦不在此增量
（SM3 见 `Sm3ReferenceDigest`，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)）。

## 验证

- `tests/Ofdrw.Tests/Sm4CipherTests.cs`（7 专项：单块 KAT、100 万次迭代 KAT、CBC 任意长度往返、
  CBC 链接与 IV 敏感性、PKCS#7 边界与非法填充拒绝、密钥/IV/块长/预算拒绝、样例生成）。
- `samples/documents/sm4-cipher/`（合成 `sm4-kat.json`：标准 KAT + 一组 CBC/PKCS#7 向量；密钥均为公开示例或虚构占位）。
- `scripts/acceptance_sm4.py`（独立 Python SM4 实现，含 T 表加速的 100 万次迭代，逐字段重算并与发布 CLI JSON 全等；
  提交样例复核；第二组独立 CBC 夹具交叉核对；坏密钥/坏 IV/非整块/空密文/坏填充/超尺寸/非法 hex 拒绝）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归。