# OFD decryptseed.dat 密钥描述文件结构（GM/T 0099-2020 附录 C.2）

## 范围

`Ofdrw.Tool.OfdDecryptSeed`（`src/Ofdrw.Tool/OfdDecryptSeed.cs`）与 CLI
`inspect-decrypt-seed` / `build-decrypt-seed`：对 OFD **`decryptseed.dat` 密钥描述 XML 的读/写结构层**做
**有界托管实现**，按 GM/T 0099-2020 附录 C.2 的 `DecyptSeed`/`UserInfo`/`ExtendParams`/`Parameter` 元素编写，
复用已交付的 `Ofdrw.Core.OfdXml`（命名空间 `http://www.ofdspec.org/2016`、前缀 `ofd`、紧凑 UTF-8 无 BOM 序列化、
有界加载）与增量 298 的 `OfdFekUserInfo` 载体，**不修改任何被组合分量**。对应上游 `ofdrw-crypto` 的
`DecyptSeed`/`UserInfo`/`ExtendParams`/`Parameter`（`ofdrw-crypto/src/main/java/org/ofdrw/crypto/...`）。

本增量只交付 **`decryptseed.dat` 的 XML 结构读写与到 298 FEK 原语的载体桥接**，**不是 OFD 文档加密容器**：
不做 `EncryptInfo`/`Encryptions`/`entriesmap.dat`、不做 `OFDEncryptor`/`OFDDecryptor` 编排、不做包集成、
不做内容 SM4-CBC 加解密、不做完整性保护或密钥管理——这些是后续增量。调用方自带**合成载体**；
本模块**不执行任何密码学**，不读取任何真实私钥、证书或真实文档，无网络。`EncryptedWK`/`IVValue`/`UserCert`
作为**不透明字节**原样携带（Base64 编解码），本结构层**不解包** FEK、**不解析**证书、**不校验**密钥对应关系。

- `DecryptSeedRecord Parse(byte[] xml, DecryptSeedLimits? limits = null)`：有界加载 → 校验根 `DecyptSeed` →
  读取 `ID`/`EncryptCaseId`、一个或多个 `UserInfo`、一个 `ExtendParams`，返回内存记录。
- `byte[] ToXml(DecryptSeedRecord record, DecryptSeedLimits? limits = null)`：校验记录 → 规范化紧凑序列化。
  `ToXml(Parse(规范样例))` 与样例**逐字节相等**；非规范输入（属性/子元素乱序、异前缀、空白填充）被归一化。
- `DecryptSeedRecord FromFekUsers(string id, IReadOnlyList<OfdFekUserInfo> users, IReadOnlyList<DecryptSeedParameter>? extendParams = null, DecryptSeedLimits? limits = null)`：
  由 298 FEK 载体构造记录（要求所有载体 `EncryptCaseId` 一致，`extendParams` 缺省为空）。
- `OfdFekUserInfo[] ToFekUsers(DecryptSeedRecord record, DecryptSeedLimits? limits = null)`：还原为 298 FEK 载体，
  回填 `record.EncryptCaseId`；`Iv` 缺省为 16 字节零（对应上游 `getIVValue` 缺省），供 `OfdFekProtection` 解包。
- `DecryptSeedLimits(MaxUserInfos = 256, MaxParameters = 256, MaxEncryptedWkBytes = 1 MiB, MaxCertificateBytes = 1 MiB, MaxTextChars = 4096, MaxXmlCharacters = 4 MiB)`：输入预算，超限显式拒绝。
- 记录：`DecryptSeedRecord(Id, EncryptCaseId, UserInfos, ExtendParams)`、
  `DecryptSeedUserInfo(UserName?, UserType?, UserCert?, EncryptedWk, Iv?)`、`DecryptSeedParameter(Name, Value?)`。
- 常量 `PasswordCaseId = "1.1.1"`、`CertCaseId = "1.1.2"`（取自 `OfdFekProtection`）。

## 结构与规范化（GM/T 0099-2020 附录 C.2 / OfdXml 序列化约定）

```
DecyptSeed (根)
  属性：ID（必填非空）、EncryptCaseId（必填 ∈ {1.1.1, 1.1.2}）
  子元素：UserInfo（1..MaxUserInfos）、ExtendParams（恰好 1）
UserInfo
  属性：UserName（可选，存在则非空）、UserType（可选 ∈ {Owner, User}）
  子元素：IVValue（可选，Base64，解码后恰好 16 字节）、
          EncryptedWK（必填，Base64，1..MaxEncryptedWkBytes）、
          UserCert（案例 1.1.2 必填、1.1.1 禁止；Base64，1..MaxCertificateBytes）
ExtendParams
  子元素：Parameter（0..MaxParameters）
Parameter
  属性：Name（必填非空）；文本值：可选，Trim 后为空则视为 null
```

规范化序列化（`OfdXml.Serialize`，与 298/SES 等既有写路径一致）：

- 声明 `<?xml version="1.0" encoding="utf-8"?>`（双引号、无 standalone、`?>` 前无空格）。
- 根 `<ofd:DecyptSeed ID="…" EncryptCaseId="…" xmlns:ofd="http://www.ofdspec.org/2016">`，
  属性顺序 **ID、EncryptCaseId，命名空间声明最后**。
- `UserInfo` 属性顺序 UserName、UserType（仅在非 null 时出现）；子元素顺序 **IVValue?、EncryptedWK、UserCert?**。
- `ExtendParams` 无子元素时自闭合 `<ofd:ExtendParams />`（`/>` 前有空格）。
- `Parameter` 有值 `<ofd:Parameter Name="…">值</ofd:Parameter>`，空值/缺省自闭合 `<ofd:Parameter Name="…" />`。
- 紧凑（无缩进/换行）、UTF-8 无 BOM、**无尾随换行**；文本中 `& < >` 转义、CR 实体化（`NewLineHandling.Entitize`）。
- `ToXml` 对 `Parameter.Value` 先 `Trim`、空则不写文本，保证 `ToXml(Parse(ToXml(r))) == ToXml(r)` 对任意记录成立。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 根必须为 `DecyptSeed`；`ID` 必填非空且 `≤ MaxTextChars`；`EncryptCaseId` 必填且 ∈ {1.1.1, 1.1.2}（否则 `NotSupportedException`）。
- `UserInfo` 至少 1 个、至多 `MaxUserInfos`；`ExtendParams` 恰好 1 个；`Parameter` 至多 `MaxParameters`。
- `UserName` 存在则非空且 `≤ MaxTextChars`；`UserType` 存在则 ∈ {Owner, User}（否则 `NotSupportedException`）。
- `EncryptedWK` 必填、Base64 解码后 `1..MaxEncryptedWkBytes`；`IVValue` 存在则解码后**恰好 16 字节**。
- 案例 1.1.2 `UserCert` 必填非空且 `≤ MaxCertificateBytes`；案例 1.1.1 **禁止** `UserCert`。
- Base64 必须为**规范**形式（基本字符集、无空白、无填充歧义）：解码后重编码须与原文全等，否则拒绝。
- 元素/属性白名单校验：未知属性、未知子元素、混合文本（元素内游离文本）、重复 `EncryptedWK`/`ExtendParams` 均拒绝。
- 加载有界：DTD 禁止、无外部解析器、字符数 `≤ MaxXmlCharacters`、深度 `≤ 256`（`OfdXml`）；节点总数有界。
- 预算范围：`MaxUserInfos` 1..4096、`MaxParameters` 0..4096、`MaxEncryptedWkBytes`/`MaxCertificateBytes` 1..64 MiB、
  `MaxTextChars` 1..65536、`MaxXmlCharacters` 1..16 MiB，否则 `ArgumentOutOfRangeException`。
- CLI 另限：输入/spec ≤ 4 MiB；hex 载荷长度/奇偶校验（IV 必须 32 hex，WK/UserCert 2..2097152 hex）；
  非法 hex 由 `Convert.FromHexString` 抛 `FormatException` → `InvalidDataException`；报告 ≤ 4 MiB。
- `FromFekUsers` 要求所有载体 `EncryptCaseId` 一致；`ToFekUsers`/`ToXml` 先 `ValidateRecord`。

## 已知答案（合成夹具，独立重算 + 字节核对）

载体载荷**复用增量 298 FEK 已知答案常量**（合成，非真实密钥/证书）：

口令种子（`ID="1"`、`EncryptCaseId="1.1.1"`、`UserName="alice"`、`UserType="Owner"`、空 `ExtendParams`）：

- IV = `101112131415161718191a1b1c1d1e1f`（Base64 `EBESExQVFhcYGRobHB0eHw==`）
- EncryptedWK（32 字节）= `23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167`
  （Base64 `I9uegAXivOZ5Ou2ezOAGObvK1ST38SMcCqAmqjWsQWc=`）
- 规范 XML（**353 字节**，SHA-256 `dc8f719249b5c4c127afa98c20d92a4d8f38faec34e448de64f2243115e78f91`）
- 桥接解包（经 298 `PasswordUnwrap`，口令 `ofd-fek-password`）→ FEK `000102030405060708090a0b0c0d0e0f`

证书种子（`ID="2"`、`EncryptCaseId="1.1.2"`、`UserName="bob"`、`UserType=null`、
`ExtendParams` = `algorithm=SM4-CBC` + 空值 `empty`）：

- IV = `1f1e1d1c1b1a19181716151413121110`（Base64 `Hx4dHBsaGRgXFhUUExIREA==`）
- EncryptedWK（SM2Cipher DER，123 字节）= `3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb…`
- UserCert（**合成不透明载体占位，非真实证书**，34 字节）= `3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274`
- 规范 XML（**633 字节**，SHA-256 `5814518106f5ccba43d18b3ecb96a4d45c1e0958dea7e0f1d617936dc605c7f0`）
- 桥接解包（经 298 `CertUnwrap`，示例私钥 `1649ab77…0da0`）→ FEK `0f0e0d0c0b0a09080706050403020100`

所有规范 XML 由**独立 Python**（手工按上述序列化约定拼装，非复用 C#）从 298 载体常量重算，
与发布 CLI `build-decrypt-seed` 输出及提交样例**逐字节全等**；`xml.etree` 独立重解析核对每个属性/子元素/Base64 载荷。
第二组夹具（多用户、UTF-8 用户名 `用户-éñ`、缺省 IV/UserType、含值/空值/填充 `Parameter`）与第二组证书夹具
（`UserType="User"`、不同不透明载体）验证多用户、UTF-8 编码、缺省字段与 Trim 归一化。
`CryptographicStatus` 恒为 `STRUCTURE_ONLY`；所有命令在 `Scope` 中声明这是**有界 decryptseed.dat 结构层**，
**不是** OFD 文档加密容器、包集成、内容加解密或完整性保护。

## 明确不覆盖

OFD 文档加密容器流程（`EncryptInfo`/`Encryptions`/`entriesmap.dat` XML 与读写、`OFDEncryptor`/`OFDDecryptor` 编排、
包集成、内容 SM4-CBC 加解密、完整性保护、密钥管理）、FEK 的实际解包（由 298 `OfdFekProtection` 负责，本层只桥接载体）、
`UserCert` 的 X.509 解析与公钥匹配/信任校验、真实证书/私钥读取。
被组合分量见 [OFD-FEK-WRAP.md](OFD-FEK-WRAP.md)（298 FEK 包装/解包原语）、
[SM4-CIPHER.md](SM4-CIPHER.md)、[SM2-ENCRYPTION.md](SM2-ENCRYPTION.md)、
[SM2-CIPHER-STRUCTURE.md](SM2-CIPHER-STRUCTURE.md)；证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/OfdDecryptSeedTests.cs`（10 专项：口令种子 KAT、证书种子 KAT、读写往返、
  `FromFekUsers`/`ToFekUsers` 桥接、载体字段（案例号/IV/UserCert/UserType）、归一化（乱序/异前缀/空白）、
  拒绝（约 24 探针：畸形/错根/缺 ID/缺案例/缺 WK/缺 ExtendParams/无 UserInfo/重复 WK/重复 ExtendParams/
  未知属性/未知子元素/混合文本/坏 UserType/IV 非 16/Base64 空白/字符集/1.1.2 缺 UserCert/1.1.1 带 UserCert/DTD/写侧）、
  预算拒绝、样例生成）。KAT 同时经 298 `PasswordUnwrap`/`CertUnwrap` 桥接解包恢复 FEK/IV。
- `samples/documents/ofd-decrypt-seed/`（合成 `password-seed.dat`、`cert-seed.dat`、`ofd-decrypt-seed-kat.json`、`README.md`；
  载体为 298 公开示例/虚构占位，`UserCert` 为合成不透明载体）。
- `scripts/acceptance_ofd_decrypt_seed.py`（独立 Python 手工规范 XML 拼装 + `xml.etree` 独立重解析，
  逐字段/逐字节与发布 CLI JSON 全等；提交样例复核；第二组多用户/UTF-8 与证书夹具交叉核对；
  非规范输入归一化；约 22 项畸形/超限/坏 hex/坏案例/缺字段拒绝退出 1；**不做密码学**，
  载体解包由 `acceptance_ofd_fek_wrap.py` 与单元测试独立证明）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归；
  被组合的 `OfdXml` 与 298 FEK 原语未改动，专项回归确认无退化。