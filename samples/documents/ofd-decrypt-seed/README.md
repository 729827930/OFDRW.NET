# OFD decryptseed.dat 密钥描述文件结构样例（合成）

本目录是**有界 OFD decryptseed.dat 密钥描述 XML 结构层**（GM/T 0099-2020 附录 C.2）的合成夹具，
对应 `Ofdrw.Tool.OfdDecryptSeed` 与 CLI `inspect-decrypt-seed` / `build-decrypt-seed`。

- `password-seed.dat`：口令保护案例 `1.1.1`，`ID="1"`，单用户 `alice`/`Owner`，空 `ExtendParams`。
- `cert-seed.dat`：证书保护案例 `1.1.2`，`ID="2"`，单用户 `bob`，含 `UserCert` 与两个 `Parameter`
  （`algorithm=SM4-CBC`、空值 `empty`）。
- `ofd-decrypt-seed-kat.json`：两个种子的规范 XML、字节数、SHA-256、十六进制载体载荷与桥接解包结果。

`EncryptedWK`/`IVValue`/`UserCert` 的 Base64 载荷是**增量 298 FEK 已知答案的不透明载体**
（口令 SM4-CBC WK、证书 SM2Cipher DER WK），由独立 Python 从规范/分量手工拼装；本结构层**不做任何密码学**。
`UnwrappedFek`/`UnwrappedIv` 记录这些载体经 298 原语解包得到的 FEK（由 `acceptance_ofd_fek_wrap.py`
与 299 单元测试独立证明）。`userCert` 是**合成不透明占位，非真实证书**；不读取任何真实密钥/证书，无网络。

规范序列化约定（`OfdXml.Serialize`）：紧凑、UTF-8 无 BOM、双引号声明、`ofd` 前缀、
根属性顺序 `ID`/`EncryptCaseId` 后接 `xmlns:ofd`、子元素 `UserInfo[]` 后接 `ExtendParams`、
`UserInfo` 子元素顺序 `IVValue?`/`EncryptedWK`/`UserCert?`、空元素自闭合（`<ofd:ExtendParams />`）、无尾随换行。
`ToXml(Parse(规范样例))` 与样例逐字节相等；非规范输入（属性/子元素乱序、异前缀、空白填充）被归一化到该规范形式。

复现：`python scripts/acceptance_ofd_decrypt_seed.py --emit-samples`（写出本目录），
或 `--published <dir> --work-dir <new> --dotnet-root <sdk>` 对发布 CLI 做独立逐字节核验。
**这不是** OFD 文档加密容器（`EncryptInfo`/`Encryptions`/`entriesmap.dat`/`OFDEncryptor`/`OFDDecryptor`）、
包集成、内容加解密或完整性保护——那些是后续增量。
