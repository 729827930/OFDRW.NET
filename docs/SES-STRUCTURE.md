# SES 电子印章结构只读解析（v1/v4）

## 范围

`Ofdrw.Tool.SesStructure`（`src/Ofdrw.Tool/SesStructure.cs`）与 CLI
`inspect-ses <seal-or-signature.dat> [--signature]`：对 GM/T 0031-2014 **v1** 与
GB/T 38540-2020 **v4** 电子印章 `SESeal` 与电子签章 `SES_Signature` 做有界只读 DER 结构解析。

- `DetectSealVersion` / `DetectSignatureVersion`：按上游 `VersionParser` 的元数规则识别
  v1/v4/v5（印章顶层 2→v1、5→v5、4→看 header 版本；签章顶层 2→v1、4..5→看 TBS[1] 内嵌印章 header 版本）。
- `ParseSeal` / `ParseSignature`：仅解析 v1；`ParseSealV4` / `ParseSignatureV4`：仅解析 v4（286）；
  版本不匹配抛 `NotSupportedException`（CLI 输出 `Unsupported: ... v5 ...`，退出码 1；
  CLI 先探测版本再分派 v1/v4 解析器）。
- 解析结果：`SesHeader{Id,Version,Vid}`、`SesProperty{Type,Name,CertListCount,CreateDate,ValidStart,ValidEnd}`、
  `SesPicture{Type,Data,WidthMm,HeightMm}`、`SesExtData{Oid,Critical,Value}`（critical DEFAULT FALSE 可缺省）、
  `SesSignInfo{CertDer,SignatureAlgorithm,SignData}`、`SesTbsSign{Version,Seal,TimeInfo,DataHash,PropertyInfo,CertDer,SignatureAlgorithm}`。
- 证书、签名值、timeInfo/dataHash、印章图片数据一律保持**不透明字节**；CLI 报告只输出长度 + SHA-256，
  不打印原始字节。**不做任何验签、解密、证书链校验、私钥操作或网络访问。**

## ASN.1 模块（与上游 pinned commit 对齐）

上游 `ofdrw-gm/src/main/java/org/ofdrw/gm/ses/v1/`（commit `cfff87a2`）：
`SESeal{esealInfo,signInfo}`；`SES_Header{id IA5 "ES",version INTEGER,vid IA5}`；
`SES_SealInfo{header,esID,property,picture,extDatas OPTIONAL}`；
`SES_ESPropertyInfo{type INTEGER,name UTF8String,certList SEQUENCE,createDate/validStart/validEnd UTCTime}`；
`SES_ESPictrueInfo{type IA5,data OCTET STRING,width,height INTEGER(mm)}`；
`SES_SignInfo{cert OCTET STRING,signatureAlgorithm OID,signData BIT STRING}`；
`SES_Signature{toSign TBS_Sign,signature BIT STRING}`；
`TBS_Sign{version,eseal,timeInfo BIT,dataHash BIT,propertyInfo IA5,cert OCTET,signatureAlgorithm OID}`；
`ExtData{extnID OID,critical BOOLEAN DEFAULT FALSE,extnValue OCTET STRING}`。

## DER 严格性（比上游更严，差异显式拒绝）

- 定长且最短长度编码；拒绝不定长、长型非最短、高 tag 编号形式、根节点后拖尾字节；
- INTEGER 最短编码（拒绝多余前导 0x00/0xFF），长度 1..8 字节；BOOLEAN true 必须为 0xFF；
- IA5String 仅 ASCII；UTF8String 严格 UTF-8；UTCTime 仅 `YYMMDDHHMMSSZ` 且字段范围校验；
- BIT STRING 未用位必须为 0（整字节）；OID 子标识符最短编码、弧值 ≤ uint.MaxValue；
- **不复制上游的非标准容忍**：GeneralizedTime 当 UTCTime、OCTET STRING 充当 timeInfo/dataHash、
  跳过坏扩展、吞掉 signInfo 解析错误——这些输入在本实现中全部显式拒绝。

## 预算（`SesLimits`，每项超限显式拒绝）

输入 ≤ 8 MiB；深度 ≤ 16；单序列元素 ≤ 4096；节点总数 ≤ 100000；字符串 ≤ 4096 字符
（UTF-8 字节 ≤ 4×）；不透明字段 ≤ 4 MiB；扩展数 ≤ 256。CLI 另有输入 8 MiB / 报告 4 MiB 上限。

## 明确不覆盖

v5（GM/T 0031-2025）结构解析、SES 写入/签章生成、SM2 验签、
证书解析、印章图片渲染、OFD Signatures.xml 容器联动（后续增量）。

## 验证

- `tests/Ofdrw.Tests/SesStructureTests.cs`（8 专项：往返、版本识别/拒绝、畸形拒绝、扩展、预算、样例生成）
- `samples/documents/ses-v1/`（合成 `seal.dat`/`signature.dat` + 模型 `seal-report.json`；
  全部证书/签名字节为虚构占位，不含真实印章/证书/私钥）
- `scripts/acceptance_ses.py`：独立 Python DER TLV  walker 重新推导 CLI 报告每个字段并要求 JSON 全等；
  独立构造 v5 形印章要求 `Unsupported`+`v5` 拒绝；截断输入要求退出码 1。
- `docs/verification/increment-285-ses-v1.json`

## 286 追加：v4 只读结构解析

- `ParseSealV4` / `ParseSignatureV4` 解析 GB/T 38540-2020 v4；CLI `inspect-ses` 先探测版本再分派，
  v1 行为不变，v5 仍 `Unsupported` 拒绝。上游 `ofdrw-gm/.../ses/v4/`（同一 pinned commit）：
  `SESeal{esealInfo,cert OCTET,signAlgID OID,signedValue BIT}`（4 字段，无嵌套 signInfo）；
  `SES_SealInfo` 复用 v1 header/picture/extDatas，但 property 为 v4 版；
  `SES_ESPropertyInfo{type,name,certListType,certList,createDate/validStart/validEnd GeneralizedTime}`（7 字段）；
  `certListType` 1→`CertInfoList`（OCTET STRING 序列）、2→`CertDigestList`（`CertDigestObj{type PrintableString,value OCTET}` 序列），其他值拒绝；
  `TBS_Sign{version,eseal,timeInfo GeneralizedTime,dataHash BIT,propertyInfo IA5,[0] EXPLICIT extDatas OPTIONAL}`；
  `SES_Signature{toSign,cert,signatureAlgID,signature BIT,[0] EXPLICIT timeStamp BIT OPTIONAL}`。
- 新增严格解析：GeneralizedTime 仅 `YYYYMMDDHHMMSSZ`（15 字符、数字与字段范围校验，拒绝 UTCTime/缺 Z/小数秒/时区偏移）；
  PrintableString 仅 ASN.1 可打印字符集；显式 `[0]` 必须恰好包裹一个元素且内层 tag 正确。
- v4 记录：`SesV4Property{...,CertListType,Certs,CertDigests,...}`、`SesV4Seal{Info,CertDer,SignatureAlgorithm,SignedValue}`、
  `SesV4TbsSign{...,TimeInfo string,Extensions}`、`SesV4Signature{...,TimeStamp?}`；证书/签名/图片仍不透明。
- 验证：`tests/Ofdrw.Tests/SesV4StructureTests.cs`（8 专项）、`samples/documents/ses-v4/`、
  独立 `scripts/acceptance_ses_v4.py`（逐字段 JSON 全等、v5/坏 certListType/截断拒绝、v1 回归）。
  `acceptance_ses.py` 的不支持版本探针由 v4 改为 v5（v4 自 286 起支持，285 记录保持历史）。
- `docs/verification/increment-286-ses-v4.json`