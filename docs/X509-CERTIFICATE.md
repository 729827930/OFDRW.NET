# X.509 证书结构只读解析（RFC 5280）

## 范围

`Ofdrw.Tool.X509Structure`（`src/Ofdrw.Tool/X509Structure.cs`）与 CLI
`inspect-cert <certificate.der>`：对 RFC 5280 X.509 证书做**有界只读 DER 结构解析**，
对应上游 gm 通过 BouncyCastle 读取的证书形状（`CertTools.asn1` 把 `certificate.getEncoded()`
解析为 `org.bouncycastle.asn1.x509.Certificate`；`PEMLoader.loadCert` 读取 SM2 证书）。
本增量只解析结构，**不验签、不做证书链/信任/有效期校验、不读私钥、不解密、不联网**。

- `ParseCertificate(byte[] der, X509Limits? limits = null)` → `X509Certificate`。
- 解析结果类型化记录：
  - `X509Certificate{Tbs, SignatureAlgorithm, SignatureValue}`；
  - `X509TbsCertificate{Version, SerialNumber, Signature, Issuer, Validity, Subject, SubjectPublicKeyInfo, IssuerUniqueId?, SubjectUniqueId?, Extensions}`；
  - `X509AlgorithmIdentifier{Algorithm(OID 字符串), Parameters?(不透明完整 TLV，缺省为 null)}`；
  - `X509Name{Rdns}` → `X509Rdn{Attributes}` → `X509Attribute{Type(OID), Name?(常见 OID 友好名), Value, ValueType}`；
  - `X509Validity{NotBefore, NotBeforeKind, NotAfter, NotAfterKind}`（Kind 为 `utcTime`/`generalTime`）；
  - `X509PublicKeyInfo{Algorithm, PublicKey(不透明)}`；`X509Extension{Oid, Critical, Value(不透明)}`。
- **公钥、签名值、算法参数、扩展值一律保持不透明字节**；CLI 报告只输出长度 + SHA-256，
  不打印原始字节，并恒置 `CryptographicStatus = "NOT_VERIFIED"`。序列号以十六进制 + 字节数报告（≤ 20 字节）。

## ASN.1 模块（RFC 5280，与上游 BouncyCastle 证书形状对齐）

```
Certificate        ::= SEQUENCE { tbsCertificate TBSCertificate, signatureAlgorithm AlgorithmIdentifier, signatureValue BIT STRING }
TBSCertificate     ::= SEQUENCE { version [0] EXPLICIT Version DEFAULT v1, serialNumber INTEGER, signature AlgorithmIdentifier,
                                  issuer Name, validity Validity, subject Name, subjectPublicKeyInfo SubjectPublicKeyInfo,
                                  issuerUniqueID [1] IMPLICIT BIT STRING OPTIONAL, subjectUniqueID [2] IMPLICIT BIT STRING OPTIONAL,
                                  extensions [3] EXPLICIT Extensions OPTIONAL }
Version            ::= INTEGER { v1(0), v2(1), v3(2) }
AlgorithmIdentifier::= SEQUENCE { algorithm OID, parameters ANY OPTIONAL }
Name               ::= SEQUENCE OF RelativeDistinguishedName ; RDN ::= SET OF AttributeTypeAndValue ; ATV ::= SEQUENCE { type OID, value DirectoryString }
Validity           ::= SEQUENCE { notBefore Time, notAfter Time } ; Time ::= CHOICE { utcTime UTCTime, generalTime GeneralizedTime }
SubjectPublicKeyInfo::= SEQUENCE { algorithm AlgorithmIdentifier, subjectPublicKey BIT STRING }
Extensions         ::= SEQUENCE SIZE(1..MAX) OF Extension ; Extension ::= SEQUENCE { extnID OID, critical BOOLEAN DEFAULT FALSE, extnValue OCTET STRING }
```

## DER 严格性（比上游更严，差异显式拒绝）

- 复用共享只读 DER TLV walker（`src/Ofdrw.Tool/DerReader.cs`，288 从 `SesStructure` 提取，SES v1/v4/v5 行为不变）：
  定长且最短长度编码；拒绝不定长、长型非最短、高 tag 编号形式、根节点后拖尾字节；深度/节点/序列元素预算。
- `version` 仅接受 0/1/2（报告为 1/2/3）；缺省 `[0]` 视为 v1。
- `serialNumber` 必须非负、最短编码、1..20 字节（`MaxSerialBytes`）；拒绝负数与超预算。
- `DirectoryString` 仅支持 PrintableString/UTF8String/IA5String/BMPString；显式拒绝 TeletexString(T61)/UniversalString 及其他 tag。
  PrintableString 校验 ASN.1 可打印字符集；UTF8String 严格 UTF-8；IA5String 仅 ASCII；BMPString 偶数字节、严格 UTF-16BE（拒绝孤立代理）。
- `Time` 仅 UTCTime `YYMMDDHHMMSSZ` 或 GeneralizedTime `YYYYMMDDHHMMSSZ`，字段范围校验；其他 tag 拒绝。
- BIT STRING（公钥/签名值/uniqueID）未用位必须为 0（整字节）；OID 子标识符最短编码、弧值 ≤ uint.MaxValue；BOOLEAN true 必须 0xFF。
- 版本约束：`issuerUniqueID`/`subjectUniqueID` 仅 v2/v3；`extensions` 仅 v3；可选字段必须按 `[1]→[2]→[3]` 顺序且不重复。
- 结构一致性：外层 `signatureAlgorithm` 的 OID 必须等于 `tbsCertificate.signature` 的 OID（仅结构核对，**非密码学验签**）。
- `Extensions` 至少 1 项；`critical` DEFAULT FALSE 可缺省；扩展值不解释（不解析 keyUsage/basicConstraints 等语义）。

## 预算（`X509Limits`，每项超限显式拒绝）

输入 ≤ 1 MiB；深度 ≤ 16；单序列元素 ≤ 4096；节点总数 ≤ 100000；字符串 ≤ 4096 字符（UTF-8 字节 ≤ 4×）；
不透明字段 ≤ 1 MiB；扩展数 ≤ 256；RDN 数 ≤ 64；单 RDN 属性 ≤ 16；序列号 ≤ 20 字节。
CLI 另有输入 1 MiB / 报告 4 MiB 上限。

## 明确不覆盖

证书/签名验签、证书链与信任锚校验、有效期/吊销（CRL/OCSP）检查、SM2/RSA/EC 公钥解析与密码学运算、
私钥读取、PEM/PKCS#12 容器加载、证书写入/生成、SES 内嵌证书字段的自动联动（SES 仍把 CertDer 当不透明字节；
本模块是独立工具，需调用方显式取出证书 DER 再 `inspect-cert`）。扩展值语义解释亦不覆盖。

## 验证

- `tests/Ofdrw.Tests/X509StructureTests.cs`（8 专项：v3/v1 往返、DirectoryString BMP/UTF8/IA5 与 T61 拒绝、
  v2/v3 uniqueID、算法参数不透明、畸形/不一致拒绝、预算、样例生成）。
- `samples/documents/x509-cert/`（合成 `cert-v3.der`/`cert-v1.der` + 模型 `cert-v3-report.json`；公钥/签名/参数/扩展值均为虚构占位字节）。
- `scripts/acceptance_x509_cert.py`（独立 Python DER walker 逐字段重算并与发布 CLI JSON 全等，含不透明 SHA-256；
  坏输入/版本不一致/截断拒绝；v1 样例回归）。
- 共享 walker 提取后全套测试与 SES v1/v4/v5 独立 acceptance 复核零回归。
- `docs/verification/increment-288-x509-cert.json`