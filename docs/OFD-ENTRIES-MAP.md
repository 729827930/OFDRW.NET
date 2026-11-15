# OFD entriesmap.dat 明密文映射表文件结构（GM/T 0099-2020 附录 C 图 C.3）

## 范围

`Ofdrw.Tool.OfdEntriesMap`（`src/Ofdrw.Tool/OfdEntriesMap.cs`）与 CLI
`inspect-entries-map` / `build-entries-map`：对 OFD **`entriesmap.dat` 明密文映射表 XML 的读/写结构层**做
**有界托管实现**，按 GM/T 0099-2020 附录 C（图 C.3）的 `EncryptEntries`/`EncryptEntry` 元素编写，
复用已交付的 `Ofdrw.Core.OfdXml`（命名空间 `http://www.ofdspec.org/2016`、前缀 `ofd`、紧凑 UTF-8 无 BOM 序列化、
有界加载），**不修改任何被组合分量**。对应上游 `ofdrw-core` 的
`org.ofdrw.core.crypto.encryt.EncryptEntries`/`EncryptEntry`（`ofdrw-core/src/main/java/org/ofdrw/core/crypto/encryt/...`），
`ID`/`Path`/`EPath`/`DecryptSeedLoc` 在上游均为 `ST_Loc`（`org.ofdrw.core.basicType.ST_Loc`）不透明容器引用。

本增量只交付 **`entriesmap.dat` 的 XML 结构读写**，**不是 OFD 文档加密容器**：
不做 `OFDEncryptor`/`OFDDecryptor` 编排、不做包集成、不做内容 SM4-CBC 加解密、不做完整性保护或密钥管理——
这些是后续增量。`ID`/`Path`/`EPath`/`DecryptSeedLoc` 作为**不透明 ST_Loc 容器引用**原样携带：
`ID` 与增量 300 `Encryptions.xml` 的 `EncryptInfo ID` 对应（标识同一次加密操作），`DecryptSeedLoc` 指向
增量 299 `decryptseed.dat`（缺省表示使用父 `EncryptInfo` 声明的公共密钥数据）。本结构层**不解析任何路径**、
**不执行任何密码学**，不读取任何真实私钥、证书或真实文档，无网络。

- `EntriesMapRecord Parse(byte[] xml, EntriesMapLimits? limits = null)`：有界加载 → 校验根 `EncryptEntries` →
  读取零个或多个 `EncryptEntry`，返回内存记录（空 `EncryptEntries` 根合法，对应上游 `addEncryptEntry` 之前）。
- `byte[] ToXml(EntriesMapRecord record, EntriesMapLimits? limits = null)`：校验记录 → 规范化紧凑序列化。
  `ToXml(Parse(规范样例))` 与样例**逐字节相等**；非规范输入（属性/子元素乱序、异前缀、空白填充）被归一化。
- `EntriesMapLimits(MaxEntries = 4096, MaxTextChars = 4096, MaxXmlCharacters = 4 MiB)`：输入预算，超限显式拒绝。
- 记录：`EntriesMapRecord(Id, Entries)`、`EntriesMapEntry(Path, EPath, DecryptSeedLoc?)`。

**与描述符层（300）的关键差异（已记录）**：`EncryptEntries` 在上游**没有 `maxID` 投影**（不同于 `Encryptions.maxID`），
故本层**不提供 `MaxId`**；`ID` 与每个 `Path`/`EPath`/`DecryptSeedLoc` 属性值**逐字携带（绝不 Trim）**，
因此不透明容器路径（含前后空白、XML 特殊字符）可逐字节往返。300 对 `Parameter.Value`/`EncryptScope` 做 Trim，
本层不做——这是有意为之的更窄、更忠实于 ST_Loc 语义的行为。

## 结构与规范化（GM/T 0099-2020 附录 C 图 C.3 / OfdXml 序列化约定）

```
EncryptEntries (根)
  属性：ID（必填非空，不透明加密操作标识，与 EncryptInfo ID 对应）
  子元素：EncryptEntry（0..MaxEntries）
EncryptEntry（仅属性，无子元素、无文本）
  属性：Path（必填非空，加密前包内绝对路径）、EPath（必填非空，加密后密文绝对路径）、
        DecryptSeedLoc（可选，存在则非空；本条目自有密钥数据文件路径，缺省用父 EncryptInfo 公共密钥数据）
```

规范化序列化（`OfdXml.Serialize`，与 298/299/300/SES 等既有写路径一致）：

- 声明 `<?xml version="1.0" encoding="utf-8"?>`（双引号、无 standalone、`?>` 前无空格）。
- 根 `<ofd:EncryptEntries ID="…" xmlns:ofd="http://www.ofdspec.org/2016">`；空根（零条目）自闭合
  `<ofd:EncryptEntries ID="…" xmlns:ofd="…" />`。根属性顺序 **ID 先、xmlns:ofd 后**。
- `EncryptEntry` 属性顺序 **Path、EPath、DecryptSeedLoc?**；无子元素/文本，恒自闭合 `<ofd:EncryptEntry … />`。
- 紧凑（无缩进/换行）、UTF-8 无 BOM、**无尾随换行**；属性值中 `& < > "` 转义（`'` 保留字面量），
  CR 实体化（`NewLineHandling.Entitize`）。
- 属性值**逐字携带**：前后空白与特殊字符原样保留，`ToXml(Parse(ToXml(r))) == ToXml(r)` 对任意记录成立。
- `DecryptSeedLoc` 为 null 表示**缺省属性**（不写），非 null 表示存在（必非空）。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 根必须为 `EncryptEntries`（命名空间 `http://www.ofdspec.org/2016`）；`ID` 必填非空且 `≤ MaxTextChars`。
- `EncryptEntry.Path`/`EPath` 必填非空且 `≤ MaxTextChars`；`DecryptSeedLoc` 存在则非空且 `≤ MaxTextChars`。
- 元素/属性白名单校验：根未知属性、根未知子元素、根混合文本（游离文本）、`EncryptEntry` 未知属性、
  `EncryptEntry` 子元素、`EncryptEntry` 文本均拒绝（`EncryptEntry` 仅属性）。
- 加载有界：DTD 禁止、无外部解析器、字符数 `≤ MaxXmlCharacters`、深度 `≤ 256`（`OfdXml`）；
  节点总数 `≤ 1 + MaxEntries`，属性/文本经 `XmlConvert.VerifyXmlChars` 校验。
- 预算范围：`MaxEntries` 0..65536、`MaxTextChars` 1..65536、`MaxXmlCharacters` 1..16 MiB，
  否则 `ArgumentOutOfRangeException`。
- CLI 另限：输入/spec ≤ 4 MiB；报告 ≤ 4 MiB；输出 `FileMode.CreateNew`（已存在则拒绝）。
- `ToXml` 先 `ValidateRecord`/`ThrowIfNull`；`Entries` 不得为 null（可为空），元素不得为 null，
  `Path`/`EPath` 不得为 null。

## 已知答案（合成夹具，独立重算 + 字节核对）

映射元数据为**合成**（非真实密钥/证书/文档）：

单条目（`EncryptEntries ID="1"`、一个 `EncryptEntry Path="/Doc_0/Res/image.png" EPath="/Doc_0/Res/image.png.enc"`，
无 `DecryptSeedLoc`，表示使用公共密钥数据）：

- 规范 XML（**207 字节**，SHA-256 `696c6951c062d6620b58b60a7055633e5aca1d8cef01db0253f25c5264a9a026`），`EntryCount=1`。

多条映射（在单条目之上追加 `Content.xml` 条目带自有 `DecryptSeedLoc="decryptseed-2.dat"`，
以及 UTF-8 路径条目 `/文档_0/资源/图片.png` → `/文档_0/资源/图片.png.enc`，共 3 条）：

- 规范 XML（**440 字节**，SHA-256 `59ba920cd4c4521ba75eb03972318c17e4298426544ce18c6c279c72f8b2c1be`），`EntryCount=3`。

所有规范 XML 由**独立 Python**（手工按上述序列化约定拼装，非复用 C#）重算，与发布 CLI `build-entries-map` 输出
及提交样例**逐字节全等**；`xml.etree` 独立重解析核对每个 `EncryptEntry` 的 `Path`/`EPath`/`DecryptSeedLoc` 属性
及“仅属性、无子元素/文本”约束。第二组夹具（不透明非数字 UTF-8 ID `op-éñ`、**逐字保留**的填充路径
`"  /Doc_0/Res/a&b.png  "`、需转义的 XML 特殊字符 `/x"y<z>`、带自有 seed 的条目、UTF-8 路径）与空根夹具
（零条目自闭合）验证多条目、UTF-8 编码、逐字携带、转义与空根。
`CryptographicStatus` 恒为 `STRUCTURE_ONLY`；所有命令在 `Scope` 中声明这是**有界 entriesmap.dat 结构层**，
**不是** OFD 文档加密容器编排、包集成、内容加解密或完整性保护。

## 明确不覆盖

OFD 文档加密容器流程（`OFDEncryptor`/`OFDDecryptor` 编排、包集成、内容 SM4-CBC 加解密、完整性保护、密钥管理）、
`ID`/`Path`/`EPath`/`DecryptSeedLoc` 路径解析、FEK 的实际解包（由 298 `OfdFekProtection` 负责）、
`DecryptSeedLoc` 指向的 `decryptseed.dat` 内容解析（由 299 负责）、真实证书/私钥读取。
被组合分量见 [OFD-ENCRYPTIONS.md](OFD-ENCRYPTIONS.md)（300 Encryptions.xml 描述符结构层，`ID` 对应其 `EncryptInfo ID`）、
[OFD-DECRYPT-SEED.md](OFD-DECRYPT-SEED.md)（299 decryptseed.dat 结构层，`DecryptSeedLoc` 指向它）、
[OFD-FEK-WRAP.md](OFD-FEK-WRAP.md)（298 FEK 包装/解包原语）、[SM4-CIPHER.md](SM4-CIPHER.md)、
[SM2-ENCRYPTION.md](SM2-ENCRYPTION.md)；证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/OfdEntriesMapTests.cs`（10 专项：单条目 KAT、多条目 KAT、读写往返/字节稳定（含空根）、
  `EncryptEntry` 字段（Path/EPath 必填、DecryptSeedLoc 可选）、`ID` 必填/不透明/逐字（含填充与非数字）、
  属性值逐字与 XML 转义（`& < > "`，`'` 字面量）、归一化（乱序/异前缀/单引号声明/空白填充，属性值不 Trim）、
  拒绝（约 22 探针：畸形/错根/异命名空间/缺 ID/空 ID/根未知属性/根未知子元素/根混合文本/条目缺 Path/缺 EPath/
  空 Path/空 EPath/空 DecryptSeedLoc/条目未知属性/条目子元素/条目文本/DTD/写侧 null）、预算拒绝、样例生成）。
- `samples/documents/ofd-entries-map/`（合成 `single-entries-map.xml`、`multi-entries-map.xml`、
  `ofd-entries-map-kat.json`、`README.md`；映射元数据为虚构，路径为不透明容器引用）。
- `scripts/acceptance_ofd_entries_map.py`（独立 Python 手工规范 XML 拼装 + `xml.etree` 独立重解析，
  逐字段/逐字节与发布 CLI JSON 全等；提交样例复核；第二组 UTF-8/逐字填充/转义/空根夹具交叉核对；
  非规范输入归一化与属性值逐字保留；约 24 项畸形/坏 spec/输出已存在/参数计数拒绝退出 1；**不做密码学**）。
- 全套独立测试与发布对（同提交字节可复现、跨提交仅 SourceRevisionId 差异）复核零回归；
  被组合的 `OfdXml` 未改动，本增量不调用 299/300 代码，专项回归确认无退化。