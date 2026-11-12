# SES v4/v5 电子印章/签章有界写入构建器

## 范围

`Ofdrw.Tool.SesStructureBuilder`（`src/Ofdrw.Tool/SesStructureBuilder.cs`）与 CLI
`build-ses`：对国密 **SES 电子印章/签章数据结构 v4（GB/T 38540-2020）与 v5（GM/T 0031-2025）**做
**有界只写 DER 组装**，镜像上游 `ofdrw-gm` 的 `org.ofdrw.gm.ses.v4/v5`
`SESeal/SES_SealInfo/TBS_Sign/SES_Signature.toASN1Primitive`，是只读
[`SesStructure`](SES-STRUCTURE.md) v4/v5 解析器的**结构对偶**：把完整读模型记录重新编码为 DER，
布局与解析器所接受的完全一致。本增量只交付**结构写入层本身**：把印章信息、不透明证书/签名值/时间戳/图片数据
组装为类型化 DER，供诊断与上层签章容器使用。

**这是纯结构组装，不做任何密码学**：不签名、不验签、不做 SM3 摘要、不加密、不做证书链/信任/CRL/OCSP 校验、
不读取或解密任何私钥、不读取任何真实印章/证书/`SignedValue`/私钥、不读写任何签名或加密 OFD 包。
证书、签名值、`dataHash`、`timeStamp` 与图片数据全部作为**记录中的不透明字节**原样拷贝。
因此构建出的结构状态恒为 `NOT_VERIFIED`。上游同样只是 ASN.1 组装（签名数学与证书校验由 BouncyCastle 与签章容器完成），
本端口忠实保持这一分层。

- `BuildSealV4(SesV4Seal, limits?)`：重编码 v4 印章 `esealInfo/cert/signAlgID/signedValue`（4 字段，v4 印章**无**印章级 `timeStamp`）。
- `BuildSignatureV4(SesV4Signature, limits?)`：重编码 v4 签章 `toSign/cert/signatureAlgID/signature/[0] timeStamp`（`timeStamp` 可选）。
- `BuildSealV5(SesV5Seal, limits?)`：重编码 v5 印章 `esealInfo/cert/signAlgID/signedValue/[0] timeStamp`（`timeStamp` 可选）。
- `BuildSignatureV5(SesV5Signature, limits?)`：重编码 v5 签章 `toSign/cert/signatureAlgID/signature/[0] timeStamp`（`timeStamp` 可选）。
- `SesBuilderLimits`：`MaxOutputBytes = 8 MiB`、`MaxOpaqueBytes = 4 MiB`、`MaxStringChars = 4096`、`MaxExtensions = 256`、`MaxCerts = 4096`；每项计数/字节预算超限显式拒绝。
- 复用同程序集 `DerWriter`（本增量以**纯新增**方式扩展出 `BitString/Boolean/Ia5String/Utf8String/PrintableString/GeneralizedTime`，既有 `Integer/OctetString/Sequence/Set/Oid/ExplicitTag/ImplicitSet` 一字未改）与 `SesStructure` 的读模型记录及 `Parse*V4/V5`（用于回读往返）。

## 结构（GB/T 38540-2020 / GM/T 0031-2025，与上游 toASN1Primitive 同构）

```
SESeal ::= SEQUENCE {
    eSealInfo       SES_SealInfo,
    cert            OCTET STRING,          -- 不透明证书 DER，原样拷贝
    signatureAlgID  OID,                   -- sm2SignWithSm3 = 1.2.156.10197.1.501
    signatureValue  BIT STRING,            -- 不透明签名值（unused-bits 八位组 0）
    timeStamp       [0] EXPLICIT BIT STRING OPTIONAL   -- 仅 v5 印章可有；v4 印章恒无
}

SES_SealInfo ::= SEQUENCE {
    header      SES_Header,                -- SEQUENCE { IA5"ES", INTEGER version, IA5 vid }
    esID        IA5String,
    property    SES_ESPropertyInfo,        -- SEQUENCE { type INT, name UTF8, certListType INT, certList, createDate GT, validStart GT, validEnd GT }
    picture     SES_ESPictrueInfo,         -- SEQUENCE { type IA5, data OCTET, width INT, height INT }
    extDatas    ExtensionDatas OPTIONAL    -- 普通 SEQUENCE（非标签），与 TBS_Sign 的 [0] EXPLICIT 不同
}

TBS_Sign ::= SEQUENCE {
    version      INTEGER,                  -- v4=4 / v5=5
    eseal        SESeal,
    timeInfo     GeneralizedTime,          -- YYYYMMDDHHMMSSZ
    dataHash     BIT STRING,
    propertyInfo IA5String,
    extDatas     [0] EXPLICIT ExtensionDatas OPTIONAL
}

SES_Signature ::= SEQUENCE {
    toSign          TBS_Sign,
    cert            OCTET STRING,
    signatureAlgID  OID,
    signatureValue  BIT STRING,
    timeStamp       [0] EXPLICIT BIT STRING OPTIONAL
}

ExtData ::= SEQUENCE { extnID OID, critical BOOLEAN, extnValue OCTET STRING }   -- 恒 3 元素（critical 即使 FALSE 也写出）
```

- **certList 选择**：`certListType = 1` → `SEQUENCE OF OCTET STRING`（证书）；`certListType = 2` → `SEQUENCE OF CertDigestObj`，`CertDigestObj = SEQUENCE { type PrintableString, value OCTET STRING }`。其它值显式拒绝。
- **时间形式**：v4/v5 属性日期与 `timeInfo` 一律 `GeneralizedTime`（`0x18`，15 字符 `YYYYMMDDHHMMSSZ`）；`UTCTime` 与其它形式拒绝（v1 才用 `UTCTime`，本写入路径不覆盖 v1）。
- **标签**：`SEQUENCE=0x30`、`INTEGER=0x02`、`OID=0x06`、`OCTET STRING=0x04`、`BIT STRING=0x03`（前导 unused-bits 八位组 `0x00`）、`BOOLEAN=0x01`（`0xFF` 真/`0x00` 假）、`IA5String=0x16`、`UTF8String=0x0C`、`PrintableString=0x13`、`GeneralizedTime=0x18`；`timeStamp` 与 TBS `extDatas` 用 EXPLICIT `[0]` → `0xA0`（单个被包裹子节点），`SES_SealInfo extDatas` 用**普通 SEQUENCE**。
- **两处固有规范化**（源于读模型 + 上游忠实写入）：空 `Extensions` 列表按**缺省**输出（读模型不区分缺省与空）；2 元素 critical-缺省的 `ExtData` 规范化为 3 元素（上游 `ExtData.toASN1Primitive` 恒写 critical）。已提交 v4/v5 样例的 `ExtData` 均为 critical=TRUE（3 元素）且 `SES_SealInfo` 无 `extDatas`，故 `Build(Parse(sample))` 逐字节相等，不触及这两处边界。

## 严格性与拒绝（每项显式抛错，CLI 退出码 1）

- 顶层记录非空；`header.Id` 必须为 `"ES"`，`header.Version` 必须等于方法期望版本（v4=4 / v5=5），`TBS_Sign.version` 同样须等于期望版本；不符显式拒绝。
- `certListType` 必须为 1 或 2；图片宽高/类型/印章类型等非负；`GeneralizedTime` 必须为规范 15 字符形式且字段范围合法。
- 每个不透明字段（证书/图片数据/签名值/`dataHash`/`timeStamp`/扩展值/certList 元素）≤ `MaxOpaqueBytes`；IA5/Printable ≤ `MaxStringChars` 字符、UTF8 ≤ `MaxStringChars` 字符；`Extensions` 计数 ≤ `MaxExtensions`；certList 计数 ≤ `MaxCerts`；最终 DER ≤ `MaxOutputBytes`。
- 字符集：IA5String 仅 ASCII、PrintableString 仅 ASN.1 可打印集、UTF8String 拒绝非法代理对（`DerWriter` 编码层显式抛错）。
- CLI 另限：`build-ses` 输入文件 ≤ 8 MiB；可选 `outFile.der` 以 `FileMode.CreateNew` 打开（**已存在则拒绝**，不覆盖）；报告 ≤ 4 MiB；构建后与输入逐字节比对，`RoundTripMatches` 为假则退出码 1；**v1 输入显式 `NotSupportedException`**（v1 读模型有损，写入不在范围）。

## 合成已知答案（结构夹具，非真实印章）

`samples/documents/ses-write/` 由独立纯 Python DER 编码器**从规范重算**（不是从 C# 实现反推），与已提交只读样例逐字节相等：

- `seal-v4-built.dat`（168 字节，SHA-256 `00ad458d…`）：与 `../ses-v4/seal-v4.dat` 逐字节相等。
- `signature-v4-built.dat`（254 字节，SHA-256 `9fc4864d…`）：与 `../ses-v4/signature-v4.dat` 逐字节相等。
- `seal-v5-built.dat`（175 字节，SHA-256 `cf6f7819…`）：与 `../ses-v5/seal-v5.dat` 逐字节相等。
- `signature-v5-built.dat`（262 字节，SHA-256 `22a30f26…`）：与 `../ses-v5/signature-v5.dat` 逐字节相等。
- 证书（`070707`/`040302`）、签名值（`abcd`/`ccdd`）、`dataHash`（`05060708`）、`timeStamp`（`1122`/`eeff`）与图片数据（`GIF89a`）均为**合成占位字节**，**不是真实印章/证书/签名**；印章名 `测试专用章V4/V5` 为合成 UTF8 字符串。
- **不声称与任何已发布标准印章 DER 逐字节相等**；所有命令在 `Scope` 中声明这是**只写结构层**、`NOT_VERIFIED`，**不是** OFD 文档签章容器、签名/验签原语或证书信任评估。

## 明确不覆盖

v1 印章/签章写入（读模型 `SesProperty` 仅存 `CertListCount`，有损，无法逐字节重建）、
签名/验签数学（SM2 见 [SM2-SIGNATURE.md](SM2-SIGNATURE.md)）、SM3 摘要、证书链/信任/CRL/OCSP 校验、
真实印章/证书/`SignedValue`/私钥读取（increment-80 约束）、
OFD 文档签章完整流程（`SignedValue`/`SignedInfo` XML 读写、印章外观、包写入）、
OFD 文档加密容器流程（FEK/IV/KDF/SM2-wrap/`EncryptInfo`/加密包读写）、SM2 密钥交换、
规范化 DER SET-OF 排序、PEM/私钥文件加载。
只读结构解析见 [SES-STRUCTURE.md](SES-STRUCTURE.md)，GB/T 35275 SignedData 写入见 [SIGNED-DATA-BUILDER.md](SIGNED-DATA-BUILDER.md)，
签名生产见 [SIGNED-DATA-SIGN.md](SIGNED-DATA-SIGN.md)，证书结构见 [X509-CERTIFICATE.md](X509-CERTIFICATE.md)。

## 验证

- `tests/Ofdrw.Tests/SesStructureBuilderTests.cs`（9 专项：`KatSealV4/KatSignatureV4/KatSealV5/KatSignatureV5` 四个已提交样例 `Build(Parse(sample))` 逐字节相等且测试本地独立编码器重现同样字节、`Variations` digest certList/印章级 extDatas/缺省 timeStamp 可选分支对独立编码器往返、`FieldEquality` 逐字段保全、`Refusals` 空/版本不符/certListType/负宽高/畸形时间/非 ASCII/非法 Printable/TBS 版本拒绝、`Budgets` 输出/不透明/字符/扩展/证书预算拒绝与边界、`Samples` 样例生成）。测试用公共 API + `SesStructureTests` 独立 DER 辅助交叉验证（测试程序集无 `InternalsVisibleTo`，不直接访问 `internal` 写入器）。
- `samples/documents/ses-write/`（合成 `*-built.dat` 与 `ses-write-kat.json`；每项 `RoundTripMatches = true`、`DerHex`/`DerSha256` 为独立重算模型，`CryptographicStatus = NOT_VERIFIED`）。
- `scripts/acceptance_ses_write.py`（独立 Python DER 编码/行走：四个已提交样例 CLI 输出与独立重算及已提交字节逐字节相等并比对约 12 个报告字段；4 个可选分支夹具独立重算往返；经 `inspect-ses` 回读版本全等；提交构建样例复核；OpenSSL 3.x `asn1parse` 独立行走确认良构；8 个拒绝探针 {v1 印章/v1 签章/截断/尾随字节/空输入/超尺寸/错误参数个数/输出已存在}；164 检查全过 = 156 正 + 8 拒绝，8 个 `asn1parse` 良构布尔全真）。
- 按风险比例验证（本增量纯新增）：Release 构建 + 9 专项 + 本 acceptance 对单次发布 + 全套独立测试一次（2036/2036）+ 定向 SES v1/v4/v5 只读回归（4/6/8）与 `signed_data_builder`（`DerWriter` 消费者，64/64）回归 + 常规 acceptance 23 项，publish 27 文件两构建逐字节一致，确认 `DerWriter` 新增与 `SesStructureBuilder` 零回归；不做全量 gm 回归重复、不做提交后 blanket 复跑（提交后仅 git-show blob 回读 + 快进推送）。