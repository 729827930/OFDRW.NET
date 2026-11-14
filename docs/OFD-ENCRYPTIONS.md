# OFD Encryptions.xml 解密入口文件结构（GM/T 0099-2020 附录 C.3）

## 范围

`Ofdrw.Tool.OfdEncryptions`（`src/Ofdrw.Tool/OfdEncryptions.cs`）与 CLI
`inspect-encryptions` / `build-encryptions`：对 OFD **`Encryptions.xml` 解密入口描述符 XML 的读/写结构层**做
**有界托管实现**，按 GM/T 0099-2020 附录 C.3（图 C.2 / 表 C.2）的
`Encryptions`/`EncryptInfo`/`Provider`/`Parameters`/`Parameter` 元素编写，复用已交付的
`Ofdrw.Core.OfdXml`（命名空间 `http://www.ofdspec.org/2016`、前缀 `ofd`、紧凑 UTF-8 无 BOM 序列化、有界加载），
**不修改任何被组合分量**。对应上游 `ofdrw-core` 的
`Encryptions`/`CT_EncryptInfo`/`Provider`（覆写签名 `Provider` 的 `ProviderName` 属性为 `Name`）/
`signatures.sig.Parameters`/`Parameter`（`ofdrw-core/src/main/java/org/ofdrw/core/...`）。

本增量只交付 **`Encryptions.xml` 的 XML 结构读写**，**不是 OFD 文档加密容器**：
不做 `OFDEncryptor`/`OFDDecryptor` 编排、不做 `entriesmap.dat`（`EncryptEntries`/`EncryptEntry`）内容与读写、
不做包集成、不做内容 SM4-CBC 加解密、不做完整性保护或密钥管理——这些是后续增量。
`DecryptSeedLoc`/`EntriesMapLoc`/`ID` 作为**不透明容器引用**原样携带（分别指向增量 299 `decryptseed.dat` /
增量 301 `entriesmap.dat`），本结构层**不解析任何路径**、**不执行任何密码学**，不读取任何真实私钥、证书或真实文档，
无网络。`Provider`/`Parameters`/`ExtendData` 作为**不透明扩展元数据**携带，本层**不解包** FEK、**不解析**证书。

- `EncryptionsRecord Parse(byte[] xml, EncryptionsLimits? limits = null)`：有界加载 → 校验根 `Encryptions` →
  读取零个或多个 `EncryptInfo`，返回内存记录（空 `Encryptions` 根合法，对应上游 `addEncryptInfo` 之前）。
- `byte[] ToXml(EncryptionsRecord record, EncryptionsLimits? limits = null)`：校验记录 → 规范化紧凑序列化。
  `ToXml(Parse(规范样例))` 与样例**逐字节相等**；非规范输入（属性/子元素乱序、异前缀、空白填充）被归一化。
- `int MaxId(EncryptionsRecord record)`：最大数字 `EncryptInfo` ID，无数字 ID 时为 0（镜像上游 `Encryptions.maxID`，
  忽略非数字/溢出 ID，等价 `NumberFormatException` 被吞掉）。纯只读投影。
- `EncryptionsLimits(MaxEncryptInfos = 256, MaxParameters = 256, MaxExtendDataBytes = 1 MiB, MaxTextChars = 4096, MaxXmlCharacters = 4 MiB)`：输入预算，超限显式拒绝。
- 记录：`EncryptionsRecord(EncryptInfos)`、
  `EncryptionsInfo(Id, Relative?, Provider, EncryptScope, Parameters?, EncryptDate?, DecryptSeedLoc, EntriesMapLoc)`、
  `EncryptionsProvider(Name, Company?, Version?, ProtocolVer?, ExtendData?)`、`EncryptionsParameter(Name, Type?, Value?)`。

## 结构与规范化（GM/T 0099-2020 附录 C.3 / OfdXml 序列化约定）

```
Encryptions (根)
  子元素：EncryptInfo（0..MaxEncryptInfos）
EncryptInfo
  属性：ID（必填非空）、Relative（可选，存在则非空；多次加密时指向前一操作 ID）
  子元素：Provider（恰好 1）、EncryptScope（恰好 1）、Parameters（0..1）、
          EncryptDate（0..1）、DecryptSeedLoc（恰好 1）、EntriesMapLoc（恰好 1）
Provider
  属性：Name（必填非空）、Company/Version/ProtocolVer（可选，存在则非空）
  子元素：ExtendData（可选，Base64，解码后 1..MaxExtendDataBytes）
Parameters
  子元素：Parameter（0..MaxParameters）
Parameter
  属性：Name（必填非空）、Type（可选，存在则非空）；文本值：可选，Trim 后为空则视为 null
EncryptScope / DecryptSeedLoc / EntriesMapLoc：必填非空文本（Trim）
EncryptDate：可选，存在则严格匹配 yyyy-MM-dd'T'HH:mm:ss
```

规范化序列化（`OfdXml.Serialize`，与 298/299/SES 等既有写路径一致）：

- 声明 `<?xml version="1.0" encoding="utf-8"?>`（双引号、无 standalone、`?>` 前无空格）。
- 根 `<ofd:Encryptions xmlns:ofd="http://www.ofdspec.org/2016">`；空根自闭合 `<ofd:Encryptions xmlns:ofd="…" />`。
- `EncryptInfo` 属性顺序 **ID、Relative?**；子元素顺序 **Provider、EncryptScope、Parameters?、EncryptDate?、DecryptSeedLoc、EntriesMapLoc**。
- `Provider` 属性顺序 **Name、Company?、Version?、ProtocolVer?**；`ExtendData` 存在时为唯一子元素，否则自闭合 `<ofd:Provider … />`。
- `Parameters` 无子元素时自闭合 `<ofd:Parameters />`；`Parameter` 有值 `<ofd:Parameter Name="…" Type="…">值</ofd:Parameter>`，空值/缺省自闭合 `<ofd:Parameter Name="…" />`。
- 紧凑（无缩进/换行）、UTF-8 无 BOM、**无尾随换行**；文本中 `& < >` 转义、CR 实体化（`NewLineHandling.Entitize`）。
- `ToXml` 对 `Parameter.Value` 先 `Trim`、空则不写文本，保证 `ToXml(Parse(ToXml(r))) == ToXml(r)` 对任意记录成立。
- `Parameters` 为 null 表示**缺省元素**，非 null（即使空列表）表示**存在元素**（空则自闭合）。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 根必须为 `Encryptions`；`EncryptInfo.ID` 必填非空且 `≤ MaxTextChars`；`Relative` 存在则非空且 `≤ MaxTextChars`。
- `Provider` 恰好 1 个且 `Name` 必填非空；`EncryptScope`/`DecryptSeedLoc`/`EntriesMapLoc` 必填非空（Trim）且 `≤ MaxTextChars`。
- `Provider.Company`/`Version`/`ProtocolVer`、`Parameter.Type` 存在则非空且 `≤ MaxTextChars`。
- `EncryptDate` 存在则严格匹配 `yyyy-MM-dd'T'HH:mm:ss`（往返格式化全等，拒绝时区/单位数月日/非法日期）。
- `ExtendData` 存在则 Base64 解码后 `1..MaxExtendDataBytes`（比上游 `byte[0]` 缺省更严格，已记录）。
- Base64 必须为**规范**形式（基本字符集、无空白、无填充歧义）：解码后重编码须与原文全等，否则拒绝。
- 元素/属性白名单校验：未知属性、未知子元素、混合文本（元素内游离文本）、重复 `Provider`/`EncryptScope`/`Parameters`/`EncryptDate`/`DecryptSeedLoc`/`EntriesMapLoc` 均拒绝。
- 加载有界：DTD 禁止、无外部解析器、字符数 `≤ MaxXmlCharacters`、深度 `≤ 256`（`OfdXml`）；节点总数有界。
- 预算范围：`MaxEncryptInfos` 0..4096、`MaxParameters` 0..4096、`MaxExtendDataBytes` 1..64 MiB、
  `MaxTextChars` 1..65536、`MaxXmlCharacters` 1..16 MiB，否则 `ArgumentOutOfRangeException`。
- CLI 另限：输入/spec ≤ 4 MiB；`ExtendDataHex` 长度/奇偶校验（2..2097152 hex）；
  非法 hex 由 `Convert.FromHexString` 抛 `FormatException` → `InvalidDataException`；报告 ≤ 4 MiB；输出 `FileMode.CreateNew`。
- `ToXml`/`MaxId` 先 `ValidateRecord`/`ThrowIfNull`；`EncryptInfos` 不得为 null（可为空），元素不得为 null。

## 已知答案（合成夹具，独立重算 + 字节核对）

描述符元数据为**合成**（非真实密钥/证书/文档）：

单操作（`EncryptInfo ID="1"`、`Provider Name="ofdrw-crypto"`/`Company="ofdrw.org"`/`Version="2.5.0"`、
`EncryptScope="All"`、`EncryptDate="2021-07-13T18:10:12"`、`DecryptSeedLoc="decryptseed.dat"`、`EntriesMapLoc="entriesmap.dat"`，
无 `Parameters`/`Relative`/`ProtocolVer`/`ExtendData`）：

- 规范 XML（**430 字节**，SHA-256 `e0caf7647d97bea7b5146844d0c1fce1f75f9ddb9a4610059985320109f30f49`），`MaxId=1`。

链式多操作（在单操作之上追加 `EncryptInfo ID="2" Relative="1"`、UTF-8 `Provider Name="合成-加密器"`/`Company="示例公司"`/
`Version="1.0"`/`ProtocolVer="2.0"`、不透明 `ExtendData=0102030405`（Base64 `AQIDBAU=`）、
`Parameters`=`algorithm(string)=SM4-CBC` + `名字=值-éñ` + 空值 `empty`、`EncryptDate="2022-01-02T03:04:05"`、
`DecryptSeedLoc="decryptseed-2.dat"`、`EntriesMapLoc="entriesmap-2.dat"`）：

- 规范 XML（**1026 字节**，SHA-256 `4a04a8860662aa694ffeb32cf7655098abca243a7249763b59dc8442a3bc1aa1`），`MaxId=2`。

所有规范 XML 由**独立 Python**（手工按上述序列化约定拼装，非复用 C#）重算，与发布 CLI `build-encryptions` 输出
及提交样例**逐字节全等**；`xml.etree` 独立重解析核对每个属性/子元素/Base64 载荷。第二组夹具（UTF-8 提供者名
`提供者-éñ`、缺省可选字段、空 `Parameters`、含值/空值/填充 `Parameter`、数字 ID `42`/`7` 验证 `MaxId=42`、
不同不透明 `ExtendData`）验证多操作、UTF-8 编码、缺省字段与 Trim 归一化。
`CryptographicStatus` 恒为 `STRUCTURE_ONLY`；所有命令在 `Scope` 中声明这是**有界 Encryptions.xml 结构层**，
**不是** OFD 文档加密容器编排、`entriesmap.dat` 内容、包集成、内容加解密或完整性保护。

## 明确不覆盖

OFD 文档加密容器流程（`OFDEncryptor`/`OFDDecryptor` 编排、包集成、内容 SM4-CBC 加解密、完整性保护、密钥管理）、
`entriesmap.dat`（`EncryptEntries`/`EncryptEntry`）XML 结构与读写（增量 301）、`DecryptSeedLoc`/`EntriesMapLoc` 路径解析、
FEK 的实际解包（由 298 `OfdFekProtection` 负责）、`Provider`/`ExtendData` 的证书/密钥解析与信任校验、真实证书/私钥读取。
被组合分量见 [OFD-DECRYPT-SEED.md](OFD-DECRYPT-SEED.md)（299 decryptseed.dat 结构层）、
[OFD-FEK-WRAP.md](OFD-FEK-WRAP.md)（298 FEK 包装/解包原语）、[SM4-CIPHER.md](SM4-CIPHER.md)、
[SM2-ENCRYPTION.md](SM2-ENCRYPTION.md)、[SM2-CIPHER-STRUCTURE.md](SM2-CIPHER-STRUCTURE.md)；
证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/OfdEncryptionsTests.cs`（10 专项：单操作 KAT、链式多操作 KAT、读写往返/字节稳定、
  `MaxId` 镜像上游 `maxID`（含非数字/负数/溢出/空）、`Provider` 字段（Name 必填/可选属性/ExtendData）、
  `Parameters` 缺省/空/含值（Type/UTF-8/Trim）、归一化（乱序/异前缀/空白/填充）、
  拒绝（约 24 探针：畸形/错根/缺 ID/空 ID/缺 Provider/缺 EncryptScope/缺 DecryptSeedLoc/缺 EntriesMapLoc/
  空 EncryptScope/重复 Provider/重复 EncryptScope/未知属性/未知子元素/混合文本/Provider 缺 Name/空 Name/
  未知属性/ExtendData Base64 空白/字符集/EncryptDate 时区/单位数月/Parameter 缺 Name/重复 Parameters/DTD/写侧）、
  预算拒绝、样例生成）。
- `samples/documents/ofd-encryptions/`（合成 `single-encryptions.xml`、`chained-encryptions.xml`、
  `ofd-encryptions-kat.json`、`README.md`；描述符元数据为虚构，`ExtendData` 为合成不透明载荷）。
- `scripts/acceptance_ofd_encryptions.py`（独立 Python 手工规范 XML 拼装 + `xml.etree` 独立重解析，
  逐字段/逐字节与发布 CLI JSON 全等；提交样例复核；第二组 UTF-8/缺省/空 Parameters/Trim 夹具交叉核对;
  非规范输入归一化；约 24 项畸形/超限/坏 hex/缺字段拒绝退出 1；**不做密码学**，FEK 解包由
  `acceptance_ofd_fek_wrap.py` 与单元测试独立证明）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归;
  被组合的 `OfdXml` 未改动，本增量不调用 299 代码，专项回归确认无退化。