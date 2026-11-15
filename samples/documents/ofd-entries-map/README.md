# OFD entriesmap.dat 明密文映射表文件结构样例（合成）

本目录是**有界 OFD entriesmap.dat 明密文映射表结构层**（GM/T 0099-2020 附录 C 图 C.3）的合成夹具，
对应 `Ofdrw.Tool.OfdEntriesMap` 与 CLI `inspect-entries-map` / `build-entries-map`。

- `single-entries-map.xml`：单条映射，`EncryptEntries ID="1"`，一个
  `EncryptEntry Path="/Doc_0/Res/image.png" EPath="/Doc_0/Res/image.png.enc"`（无 `DecryptSeedLoc`，
  表示使用父 `EncryptInfo` 声明的公共密钥数据）。
- `multi-entries-map.xml`：在 single 之上追加两条映射——`Content.xml` 条目带自有
  `DecryptSeedLoc="decryptseed-2.dat"`，以及 UTF-8 路径条目 `/文档_0/资源/图片.png`，共 3 条。
- `ofd-entries-map-kat.json`：两个夹具的规范 XML、字节数、SHA-256、`Id`/`EntryCount`。

`ID`/`Path`/`EPath`/`DecryptSeedLoc` 是**不透明 ST_Loc 容器引用**：`ID` 与增量 300 `Encryptions.xml`
的 `EncryptInfo ID` 对应，`DecryptSeedLoc` 指向增量 299 `decryptseed.dat`。本结构层**不解析任何路径、
不做任何密码学**，不读取任何真实密钥/证书/文档，无网络。属性值**逐字携带（绝不裁剪）**，
因此不透明容器路径可逐字节往返。

规范序列化约定（`OfdXml.Serialize`）：紧凑、UTF-8 无 BOM、双引号声明、`ofd` 前缀、根属性顺序
`ID` 后接 `xmlns:ofd`、子元素 `EncryptEntry[]`；每个 `EncryptEntry` 属性顺序 `Path`/`EPath`/`DecryptSeedLoc?`，
无子元素/文本（自闭合）；空根（零条目）自闭合 `<ofd:EncryptEntries ID="…" xmlns:ofd="…" />`、无尾随换行。
`ToXml(Parse(规范样例))` 与样例逐字节相等；非规范输入（属性/子元素乱序、异前缀、单引号声明、空白填充）
被归一化到该规范形式，但属性值内的前后空白被逐字保留。

复现：`python scripts/acceptance_ofd_entries_map.py --emit-samples`（写出本目录），
或 `--published <dir> --work-dir <new> --dotnet-root <sdk>` 对发布 CLI 做独立逐字节核验。
**这不是** OFD 文档加密容器编排（`OFDEncryptor`/`OFDDecryptor`）、包集成、内容加解密或完整性保护——
那些是后续增量。
