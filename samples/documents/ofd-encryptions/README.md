# OFD Encryptions.xml 解密入口文件结构样例（合成）

本目录是**有界 OFD Encryptions.xml 解密入口描述符结构层**（GM/T 0099-2020 附录 C.3）的合成夹具，
对应 `Ofdrw.Tool.OfdEncryptions` 与 CLI `inspect-encryptions` / `build-encryptions`。

- `single-encryptions.xml`：单次加密操作，`EncryptInfo ID="1"`，`Provider Name="ofdrw-crypto"`
  （`Company="ofdrw.org"`、`Version="2.5.0"`），`EncryptScope="All"`，`EncryptDate="2021-07-13T18:10:12"`，
  `DecryptSeedLoc="decryptseed.dat"`、`EntriesMapLoc="entriesmap.dat"`，无 `Parameters`/`Relative`。
- `chained-encryptions.xml`：在 single 之上追加第二次操作 `EncryptInfo ID="2" Relative="1"`，
  UTF-8 提供者名 `合成-加密器`、`ProtocolVer="2.0"`、不透明 Base64 `ExtendData`（`0102030405`）、
  三个 `Parameter`（`algorithm=SM4-CBC`、`名字=值-éñ`、空值 `empty`），`MaxId=2`。
- `ofd-encryptions-kat.json`：两个夹具的规范 XML、字节数、SHA-256、`EncryptInfoCount`/`MaxId`。

`DecryptSeedLoc`/`EntriesMapLoc`/`ID` 是**不透明容器引用**（指向增量 299 `decryptseed.dat` /
增量 301 `entriesmap.dat`），本结构层**不解析任何路径、不做任何密码学**；`Provider`/`Parameters`/`ExtendData`
是**不透明扩展元数据**，不读取任何真实密钥/证书/文档，无网络。

规范序列化约定（`OfdXml.Serialize`）：紧凑、UTF-8 无 BOM、双引号声明、`ofd` 前缀、根 `xmlns:ofd`、
子元素 `EncryptInfo[]`；`EncryptInfo` 属性顺序 `ID`/`Relative?`，子元素顺序
`Provider`/`EncryptScope`/`Parameters?`/`EncryptDate?`/`DecryptSeedLoc`/`EntriesMapLoc`;
`Provider` 属性顺序 `Name`/`Company?`/`Version?`/`ProtocolVer?` 后接可选 `ExtendData`；
空元素自闭合（`<ofd:Parameters />`、`<ofd:Parameter Name="…" />`）、无尾随换行。
`ToXml(Parse(规范样例))` 与样例逐字节相等；非规范输入（属性/子元素乱序、异前缀、空白填充）被归一化到该规范形式。

复现：`python scripts/acceptance_ofd_encryptions.py --emit-samples`（写出本目录），
或 `--published <dir> --work-dir <new> --dotnet-root <sdk>` 对发布 CLI 做独立逐字节核验。
**这不是** OFD 文档加密容器编排（`OFDEncryptor`/`OFDDecryptor`）、`entriesmap.dat` 内容、包集成、
内容加解密或完整性保护——那些是后续增量。
