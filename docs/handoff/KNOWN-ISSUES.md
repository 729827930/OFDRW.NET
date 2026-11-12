# 真实失败与未验证事项

当前293：GB/T 35275 SignedData/ContentInfo只读DER结构解析（gm第九增量）：`SignedDataStructure.Parse`按GB/T 35275-2017 8.1/6.10解析外层ContentInfo信封、SignedData{version1,digestAlgorithms SET,contentInfo,[0]证书可选,[1]CRL可选,signerInfos SET}、内层data contentInfo与SignerInfo{issuerAndSerialNumber,digestAlgorithm,[0]认证属性可选,digestEncryptionAlgorithm,encryptedDigest,[1]非认证属性可选}为类型化记录，`OidName`映射GM+PKCS#7/CMS+RSA/SHA/属性OID；**纯结构层不做密码学**：被签名原文/encryptedDigest(SM2Signature)/证书/CRL全不透明（仅长度+SHA-256），属性只报存在性与个数，不验签/不重建签名/不做证书链/信任/CRL/OCSP/不读私钥/不读真实SignedValue/证书/不读写签名或加密OFD包，`CryptographicStatus`恒NOT_VERIFIED（忠实保持上游SignedData.java仅ASN.1结构、getSignCert仅serial+DN查找非链校验的分层）；因与PKCS#7/CMS同构同时接受标准与GM signedData/data OID（IsGmOid标明）以便OpenSSL CMS互操作；DER比上游更严（定长最小/version必1/字段顺序固定/outer-inner OID必signedData-data/内层必[0] EXPLICIT OCTET STRING即attached与上游SignedDataBuilder恒封装原文一致、detached CMS拒绝/signerInfos必需且最后无尾随/证书CRL元素必SEQUENCE/各预算显式拒绝）；复用DerReader与7个X509Structure解码器（本轮private→internal放宽，行为不变，X.509专项acceptance复跑零回归）；不读真实私钥/证书、不联网、不读写签名或加密OFD包；OFD文档签名容器（GBT35275DSContainer/SignedValue读写）、验签原语、证书链/信任/CRL/OCSP、OFD文档加解密容器（FEK/IV/KDF/SM2包裹/EncryptInfo/DecyptSeed）、SM2密钥交换、SES写入仍缺。8专项、全套2002、publish 27文件两构建一致、独立acceptance_signed_data.py（按规范独立Python DER编码/行走逐字段JSON全等+提交样例复核+多签名者/无证书变体+OpenSSL 3.5.9真实CMS互操作{合成req -x509 rsa:2048+cms -sign -md sha256 -nodetach封装PKCS#7经C#解析逐字段与Python全等、asn1parse行走GM夹具}+11拒绝探针，51检查全过）、X509/SM2Cipher/SM2加密/SM2签名/SM4/SES v1/v4/v5回归及常规acceptance 23项通过。 [范围与位置](../SIGNED-DATA-STRUCTURE.md) · [证据](../verification/increment-293-signeddata.json)
当前292：ASN.1 SM2Cipher结构封装（gm第八增量）：`Sm2CipherStructure`按GB/T 35276-2017 7.2解析/构建`SEQUENCE{XCoordinate INTEGER,YCoordinate INTEGER,HASH OCTET STRING(32),CipherText OCTET STRING}`并与GM/T 0009-2012裸C1C3C2（0x04‖x1‖y1‖C3‖C2，97字节头）双向转换，新增最小DER编码器`DerWriter`（DerReader对偶，此前SES/X509只读故无编码器）；**纯结构层不做密码学**：不加密/解密/KDF、不验C1在曲线上、不验C3标签，坐标域范围/在曲线/C3完整性/明文恢复由`Sm2Encryption.Decrypt`负责，`CryptographicStatus`恒NOT_VERIFIED（忠实保持上游SM2Cipher.java仅ASN.1包装、加解密由BouncyCastle SM2Engine完成分层）；DER比上游更严（定长最小/恰好4元素/坐标非负最小≤32字节/HASH恰32字节/CipherText非空有界/无尾随，上游fromC1C3C2仅读前缀不校验）；紧预算MaxDepth4/MaxSequenceElements8/MaxNodes16、输入与密文各1MiB；不读真实私钥/证书、不联网、不读写加密OFD包；OFD文档加解密容器（FEK/IV/KDF/SM2包裹/EncryptInfo/DecyptSeed）、SM2密钥交换、证书链/信任/CRL/OCSP、GB/T 35275 SignedData容器、SES写入仍缺。8专项、全套1994、publish 27文件两构建一致、独立acceptance_sm2_cipher.py（按规范独立Python DER+SM2+SM3 KDF逐字段JSON全等+第二70字节多块fixture与坐标编码边界交叉核对+OpenSSL 3.5.9双向互操作6项全真含C#重包装逐字节复现OpenSSL DER与OpenSSL解密C#包装KAT+19拒绝探针）、SM2加密/SM2签名/SM4/X509/SES v1/v4/v5回归及常规acceptance 23项通过。 [范围与位置](../SM2-CIPHER-STRUCTURE.md) · [证据](../verification/increment-292-sm2cipher.json)
当前291：SM2公钥加密有界托管原语（gm第七增量）：`Sm2Encryption`按GB/T 32918.4（sm2p256v1、256位素域、Jacobian坐标）独立实现SM2加密/解密，复用`Sm3ReferenceDigest`；从`Sm2Signature`提取共享`Sm2Curve`，签名公开API与8/8专项零回归。加密输出GM/T 0009-2012裸`C1‖C3‖C2`（C1=k·G、C2=M⊕KDF(x2‖y2)、C3=SM3(x2‖M‖y2)，97字节头），解密验C1在曲线上、重算C3标签匹配才接受；提供`GenerateKeyPair`/`DerivePublicKey`/`Encrypt`/`EncryptWithFixedK`/`Decrypt`。CLI`sm2-enc-kat`跑固定nonce示例向量（三布尔全匹配），`sm2-enc-keygen`/`sm2-encrypt`/`sm2-enc-fixed`/`sm2-decrypt`用调用方合成密钥。**仅密码原语，非OFD文档加解密容器**：不生成FEK/IV、不做口令KDF、不做SM2密钥包裹进EncryptInfo/DecyptSeed、不做ASN.1 SM2Cipher(GB/T 35276)封装、不做密钥交换、不做完整性/密钥管理、不读真实私钥/证书；非空消息（KDF全零拒绝）、私钥/公钥/nonce长度、点不在曲线上、密文<97字节、C3标签不匹配（篡改/错密钥）、消息1..64MiB预算显式拒绝；解密是真实原语判定，不设误导性`CryptographicStatus`，以`Scope`+匹配布尔表达；只用合成/公开标准示例密钥，无真实文档加解密互操作声明；OFD文档加解密容器（FEK/IV/KDF/SM2包裹/EncryptInfo）、ASN.1 SM2Cipher封装、密钥交换、证书链/信任/CRL/OCSP、GB/T 35275 SignedData容器、SES写入仍缺。9专项、全套1986、publish 27文件两构建一致、独立acceptance_sm2_enc.py（按规范独立Python SM3+仿射SM2+KDF逐字段JSON全等+第二70字节多块fixture交叉核对+OpenSSL 3.5.9双向互操作7项全真含CLI/OpenSSL密文互解+篡改C3/C2/错密钥/坏点/越界/超限/空消息18拒绝探针）、SM2签名/SM4/X509/SES v1/v4/v5回归及常规acceptance 23项通过。 [范围与位置](../SM2-ENCRYPTION.md) · [证据](../verification/increment-291-sm2enc.json)
当前290：SM2数字签名有界托管原语（gm第六增量）：`Sm2Signature`按GB/T 32918（sm2p256v1、256位素域、Jacobian坐标）独立实现SM2-with-SM3签名/验签，复用`Sm3ReferenceDigest`，提供`GenerateKeyPair`/`DerivePublicKey`/`ComputeZA`/`Sign`/`SignWithFixedK`/`Verify`；CLI`sm2-kat`跑GB/T 32918.5附录A.2标准已知答案（ZA/e/r/s四项布尔全匹配），`sm2-keygen`/`sm2-sign`/`sm2-sign-fixed`/`sm2-verify`用调用方合成密钥/ID。**仅密码原语，非OFD文档验签**：不做证书链/信任校验、不做SM2加密(C1C3C2)/密钥交换、不解析SignedInfo/SignedValue容器、不读真实私钥；私钥/公钥/签名/nonce长度、点不在曲线上、r/s越界、userID≤8191、消息1..64MiB预算显式拒绝；SM2 verify是真实原语判定，不设误导性`CryptographicStatus`，以`Scope`+`Valid`/匹配布尔表达；只用合成/公开标准示例密钥，无真实文档验签互操作声明；SM2加密(C1C3C2)、OFD文档加解密容器、证书链/信任/CRL/OCSP、SES写入仍缺。8专项、全套1977、publish 27文件两构建一致、独立acceptance_sm2.py（按规范独立Python仿射SM2+SM3逐字段JSON全等+第二fixture交叉核对+OpenSSL 3.5.9双向互操作含验C# CLI真实签名+篡改/坏密钥/坏公钥/越界/超限拒绝）、SM4/X509/SES v1/v4/v5回归及常规acceptance 23项通过。 [范围与位置](../SM2-SIGNATURE.md) · [证据](../verification/increment-290-sm2.json)
当前289：SM4分组密码有界托管原语（gm第五增量）：`Sm4BlockCipher`按GB/T 32907-2016实现128位分组/密钥32轮SM4，提供裸分组`EncryptBlock`/`DecryptBlock`与`EncryptCbc`/`DecryptCbc`（CBC/PKCS7，与上游OFDEncryptor唯一使用的SM4/CBC/PKCS7对齐）；CLI`sm4-kat`跑标准附录A已知答案（单分组681edf34…、100万次迭代595298c7…均匹配），`sm4-cipher`用调用方合成密钥/IV做CBC原语。**仅密码原语，非OFD文档加解密**：不生成FEK/IV、不做口令KDF/SM2密钥包裹、不解析EncryptInfo/DecyptSeed、不做完整性保护或密钥管理；`CryptographicStatus`恒`NOT_VERIFIED`；密钥/IV/分组长、PKCS7填充、非16倍数/空密文、1..64MiB预算显式拒绝；只用合成/公开标准示例密钥，不读真实私钥、无真实文档加解密互操作声明；SM2验签、OFD文档加解密容器、证书链/信任、SES写入仍缺。7专项、全套1969、publish 27文件两构建一致、独立acceptance_sm4.py（按规范独立Python SM4逐字段JSON全等含100万次迭代+第二fixture/空明文交叉核对+短密钥/IV/非16倍数/空密文/坏hex/坏操作/超限/篡改填充拒绝）、X509与SES v1/v4/v5回归及常规acceptance 23项通过。 [范围与位置](../SM4-CIPHER.md) · [证据](../verification/increment-289-sm4.json)
当前288：X.509证书只读DER结构解析（gm第四增量）：`X509Structure.ParseCertificate`按RFC 5280解析Certificate/TBSCertificate（version默认v1、serialNumber、issuer/subject RDNSequence、validity UTCTime/GeneralizedTime CHOICE、SPKI、v2/v3可选uniqueID、v3扩展），DirectoryString支持Printable/UTF8/IA5/BMP并拒绝T61/Universal；证书/签名值/公钥/扩展值/算法参数不透明，CLI只报长度+SHA-256，`CryptographicStatus`恒`NOT_VERIFIED`；DER比上游更严（负序列号/非最短编码/v1带扩展/outer与TBS算法OID不一致/T61/截断均拒绝）；不验签、不做链校验、不读真实证书私钥、无真实证书互操作声明；SM2验签、证书链/信任、CRL/OCSP、PEM加载、SES写入仍缺。从SesStructure提取共享DerReader，SES v1/v4/v5零回归（1954旧例全绿）。8专项、全套1962、publish 27文件两构建一致、独立acceptance_x509_cert.py（逐字段JSON全等+第二fixture交叉核对+负序列号/算法不一致/v1带扩展/T61/截断拒绝）、SES v1/v4/v5回归与常规acceptance 23项通过。 [范围与位置](../X509-CERTIFICATE.md) · [证据](../verification/increment-288-x509-cert.json)
当前287：SES v5只读DER结构解析（gm第三增量）：v5 SESeal/SES_Signature类型化解析，与v4唯一结构差异是印章新增可选第五字段[0] EXPLICIT BIT STRING timeStamp（header/TBS version=5，其余与v4同形）；证书/签名值/两级时间戳/图片不透明，CLI只报长度+SHA-256；DER比上游更严（非最短编码/UTCTime充当GeneralizedTime/PrintableString非法字符/[0]多元素或裸BIT STRING第五字段/坏扩展均拒绝）；不验签、不读真实证书私钥、无真实印章互操作声明；SES写入、SM2/证书ASN.1仍缺。自287起v1/v4/v5全部支持，CLI不支持分支对已识别版本不可达，未知顶层元数抛InvalidDataException退出1。8专项、全套1954、publish 27文件两构建一致、独立acceptance_ses_v5.py（含v1+v4回归/坏certListType/裸第五字段/未知元数/截断）与常规acceptance 23项通过；acceptance_ses.py与acceptance_ses_v4.py不支持探针由v5改未知元数（v5现已支持，285/286证据保持历史）。 [范围与位置](../SES-STRUCTURE.md) · [证据](../verification/increment-287-ses-v5.json)
当前286：SES v4只读DER结构解析（gm第二增量）：v4 SESeal/SES_Signature类型化解析（GeneralizedTime、certListType CHOICE证书/摘要列表、seal级cert/signAlgID/signedValue、TBS与签名可选[0]扩展/时间戳），v5识别后显式拒绝；证书/签名值/时间戳/图片不透明，CLI只报长度+SHA-256；DER比上游更严（非最短编码/UTCTime充当GeneralizedTime/PrintableString非法字符/[0]多元素/坏扩展均拒绝）；不验签、不读真实证书私钥、无真实印章互操作声明；v5解析、SES写入、SM2/证书ASN.1仍缺。8专项、全套1946、publish 27文件两构建一致、独立acceptance_ses_v4.py（含v1回归/v5拒绝/截断）与常规acceptance 23项通过；acceptance_ses.py不支持版本探针由v4改v5（v4现已支持，285证据保持历史）。 [范围与位置](../SES-STRUCTURE.md) · [证据](../verification/increment-286-ses-v4.json)
当前285：SES v1只读DER结构解析（gm首增量）：v1 SESeal/SES_Signature类型化解析，v4/v5识别后显式拒绝；证书/签名值/时间/图片不透明，CLI只报长度+SHA-256；DER比上游更严（非最短编码/GeneralizedTime/OCTET STRING时间/坏扩展/吞错均拒绝）；不验签、不读真实证书私钥、无真实印章互操作声明；v4/v5解析、SES写入、SM2/证书ASN.1仍缺。8专项、全套1938、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../SES-STRUCTURE.md) · [证据](../verification/increment-285-ses-v1.json)
当前284：PDF→OFD最小文本转换：仅文本简单PDF（简单/Type0 ToUnicode、Tf/Td/TD/Tm/TL/T*/Tj/TJ/'/"）生成最小OFD，caller提供TTF，重开逐页核对；DocID内容哈希、无日期，逐字节可复现；图形/cm/旋转剪切/Type3/缺字形/越界/超限拒绝，TJ字距不应用于定位，无任意PDF兼容声明。修复283引号算子词法不可达（旧记录保留）；acceptance.py stderr改errors=replace以记录中文Windows的OEM码页运行时异常（断言不变）。6+6专项、全套1930、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../PDF-INPUT.md) · [证据](../verification/increment-284-pdf-ofd.json)
当前283：PDF简单字体文本提取：简单字体WinAnsi/ToUnicode与Type0 ToUnicode双字节；Type3/无ToUnicode拒绝；不写OFD、不重建版式。5专项、全套1923、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../PDF-INPUT.md) · [证据](../verification/increment-283-pdf-text.json)
当前282：PDF输入第一阶段（只读结构探测）：`inspect-pdf`解析经典xref/trailer/页面树/MediaBox/Contents，Flate解压统计内容字节；**不提取文本、不写OFD**；加密/xref流/损坏/截断/不支持过滤器拒绝。4专项、全套1918、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../PDF-INPUT.md) · [证据](../verification/increment-282-pdf-input.json)
当前281：CID CFF真正缩短：FDArray/Private偏移重写、固定点布局、OTTO表重写；LayoutFont 118608→40496、CFF集合OTC 216232→38592、non-CID 764→752；FontTools加载/re-save通过。6+12专项、全套1914、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-281-cid-cff-shortening.json)
当前280：非CID CFF INDEX重建缩短（首版，764→752字节）：未用charstring单字节endchar、重建INDEX、重编码Top DICT绝对偏移、重写OTTO表；Tool优先Shorten、CID回退等长cull；CID FDArray/FDSelect/Private偏移重写仍未做。6+12专项、全套1914、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-280-cff-shortening.json)
当前279：Non-CID CFF覆盖（合成fixture + 等长cull/包重写验证）；**未交付CFF INDEX缩短**（task-27 pending）。5+12专项、全套1913、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-279-cff-noncid.json)
当前278：CFF集合端到端覆盖（OTC→ExtractFace→等长cull→包替换）：CFF集合样例OTC216232→独立OTTO116704，文本/PNG/CLI一致；**未交付CFF INDEX缩短/偏移重写**。4+11专项、全套1911、publish 27文件两构建一致、独立acceptance与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-278-cff-collection.json)
当前277：CFF等长CharStrings清空子集（首版）：未用字形endchar等长填充、used逐字节保留、glyph ID/偏移/长度不变，重写sfnt校验和；包重写对CFF改用cull，CFF+重编号/cmap裁剪拒绝；CFF2/raw CFF/TTC/损坏拒绝。3+10专项、全套1909、publish 27文件两构建一致、独立acceptance（118608等长、752未用填充、A/B不变、文本/PNG一致）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-277-cff-subset.json)
当前276：混合文档不支持字体显式跳过（opt-in）：`SkipUnsupportedFonts`/CLI`--skip-unsupported-fonts`仅子集支持字体，CFF等保留原字节并记录SkipReason；默认仍严格拒绝；不是CFF子集支持。专项8+9、全套1905、publish 27文件两构建一致、独立acceptance（mixed仅改TTF、CFF不变、报告1替换1跳过、文本/PNG一致）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-276-font-subset-mixed-skip.json)
当前275：集合字体face提取与子集写回：TTC/OTC先ExtractFace独立sfnt再TrueType子集，包内替换独立子集字体，其余部件不变；缺失face/CFF集合/越界/损坏/超限拒绝。新增自有单面TTC fixture与collection样例；专项8+8、全套1904、publish 27文件两构建一致、独立acceptance（TTC880→772/glyph3、文本/PNG一致）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-275-font-subset-collection.json)
当前274：TrueType复合字形闭包子集：保留复合字形的全部组件（深度≤8、组件≤100000，循环/越界拒绝）；重编号时改写组件glyphIndex并保留flags/变换字节；未引用复合字形可清空。专项8+7、全套1903、publish 27文件两构建一致、独立acceptance（复合字体680字节/glyph3、组件改写为紧凑base、文本/PNG一致、CLI一致）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-274-font-subset-composite.json)
当前273：TrueType完整子集第一阶段（glyph重编号，opt-in）：`RenumberGlyphs`紧凑glyph0+used到新ID，重写glyf/loca/hmtx/hhea/maxp/cmap/post/head与校验和；复合字形/非format4-12 cmap/损坏/裁空映射拒绝；CLI`--compact-glyphs`默认关闭。专项7+6、全套1901、publish 27文件两构建一致、独立acceptance（1188→1108、glyphCount12→3、A/V新ID1/2、文本/PNG不变）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-273-font-subset-compact.json)
当前272：TrueType子集cmap裁剪（opt-in，保留glyph ID）：`PruneCmap`删除已清空字形的编码、保留used映射/glyph ID，重建format4/12与编码记录偏移；format14等不支持/损坏/裁空子表拒绝；CLI`--prune-cmap`默认关闭，包重写仍只替换字体载荷。专项6+5、全套1899、publish 27文件两构建一致、独立acceptance（1364→1188、cmap12→3、A/V映射不变、文本/PNG不变、CLI一致、PDF/覆盖拒绝/源不变）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-272-font-subset-cmap.json)
当前271：字体子集写回OFD包（仅字体载荷替换）：`OfdFontSubsetter.Build`/CLI`subset-fonts`只替换被文本引用的TrueType FontFile载荷，其余部件逐字节不变；新包重开核对文档/页数，源/目标不覆盖保护；CFF/集合/保留复合字形/坏字体/超限拒绝且无部分输出；未裁剪cmap/hmtx、未重编号、非PDF-A。4专项、全套1897、publish 27文件两构建一致、独立`acceptance_font_subset_package.py`（仅字体部件变化、FontTools、export-text一致、PNG像素一致、PDF有效、覆盖拒绝、源不变）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-271-font-subset-package.json)
当前270：TrueType保留glyph ID的字体子集写入首版（真实字体字节，未写OFD包）：`TtfSubsetter.Subset`复制除glyf/loca外表、未用字形空轮廓、保留字形逐字节、glyph顺序/cmap/hmtx不变，重写loca/glyf与sfnt校验和/head.checkSumAdjustment；CFF/OTTO、TTC/OTC、截断/越界/保留复合字形拒绝；不重编号/不裁剪cmap/hmtx、非PDF-A/OFD-A。5专项、全套1893、publish 27文件两构建一致、独立`acceptance_ttf_subset.py`（sfnt逐表+整字体校验和、FontTools glyphCount/cmap/hmtx/used轮廓一致、未用空轮廓、1568→1364）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-WRITING.md) · [证据](../verification/increment-270-ttf-subset.json)
当前269：字体子集只读报告扩展至Composite展开与注解外观文本（仍不写字体）：新增四类TextObject计数与Composite/Annotation实例计数，按嵌入字体数据路径/face去重，恒ReadOnly/SubsetWritingSupported=false；不写不改字体、不裁剪、不读系统字体/网络、不输出文本；缺失字体/坏字体/超限拒绝。6专项、全套1888、publish 27文件两构建一致、独立`acceptance_font_subset_report.py`扩展（全XML计数、类别1/1/1/1、FontTools、无文本泄露、broken退出1）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-REPORT.md) · [证据](../verification/increment-269-font-subset-extended.json)
当前268：字体子集化只读使用报告（不写字体）：`ReadFontSubsetReport`/CLI`inspect-font-subset`对页面+首层模板TextObject按嵌入字体数据路径/face聚合glyphCount、去重usedGlyphCount/usedUnicodeScalars、missingGlyphScalars与CFF/嵌入权限/显式CGTransform标志；恒ReadOnly/SubsetWritingSupported=false；不写不改字体、不裁剪、不读系统字体/网络；缺失字体/坏字体/超限拒绝；注解/Composite/PDF文本不在范围。5专项、全套1887、publish 27文件两构建一致、独立`acceptance_font_subset_report.py`（XML标量+FontTools 757/757/12核对、CLI计数、无文本泄露、broken退出1）与常规acceptance 23项通过。 [范围与位置](../FONT-SUBSET-REPORT.md) · [证据](../verification/increment-268-font-subset-report.json)
当前267：全新克隆冷启动验收（验证轮）：从origin/main浅克隆`027105f`到空目录，源跟踪`scripts/dev-env.ps1`与克隆内CLI Home/测试资产；冷构建0警告/0错误、全套1882/1882、publish 27文件、平台矩阵58/58、常规acceptance 23项通过，文档输出与提交参考逐字节一致。**已知限制**：克隆内官方SDK下载超时，回退既有隔离SDK10.0.403（未完成独立SDK引导）；跨目录发布二进制非位级一致（27文件中23个DLL/PDB/exe不同、Licenses一致），未解决前不宣称跨目录二进制复现；仅Windows x64。 [范围与位置](../FRESH-CLONE.md) · [证据](../verification/increment-267-fresh-clone.json)
当前266：平台与互操作验收矩阵（验证轮，不新增API）：Windows隔离SDK10.0.403+空PATH发布产物，独立HOME/TMP/DOTNET_CLI_HOME下两次运行29条命令×2，覆盖URI/Stamp/Extensions/RowSpan/多源簇区域/非Goto动作/多源簇文本/多行表头/OFD-A引用闭包/签名链诊断/摘要链（含多文档）；25输出/次字节一致且两跑一致；19输入OFD独立ZIP CRC/XML校验；全套1882/1882、常规acceptance 23项通过。矩阵通过不代表任意文档/平台通过；Windows-only、Linux渲染器/GUI/PDF-UA/完整验签仍NOT_VERIFIED；模块/源码状态不变（0/9/5、0/212/358）。 [范围与位置](../ACCEPTANCE-MATRIX.md) · [证据](../verification/increment-266-acceptance-matrix.json)
当前265：签名声明引用摘要比较支持多文档作用域：按一基文档号选择DocBody签名索引，越界/无签名显式拒绝；多文档时对其他文档签名元数据做有界跨文档部件别名检查（共享索引/描述/SignedValue或损坏声明均拒绝）；逐文档Relative链与逐签名摘要比较、NOT_VERIFIED/UNAUTHENTICATED、不读SignedValue/证书私钥、不修复均不变。5专项、全套1882、publish 27文件两构建一致、独立`acceptance_signature_digest_chains.py`扩展与常规acceptance 23项通过。 [范围与位置](../SIGNATURE-DIGEST-CHAINS.md) · [证据](../verification/increment-265-signature-multi-document.json)
当前264：签名声明引用摘要比较支持已解析Relative链：先做链结构验证（缺失/自引用/环/超深拒绝），再逐签名比较其References（显式SHA256/SHA-256/SM3、32字节、规范绝对FileRef；不读SignedValue/证书私钥）；结果携带ChainDepth/Relative，报告含SignatureCount/Roots/MaxChainDepth，状态恒NOT_VERIFIED、Scope为UNAUTHENTICATED；mismatch仍exit2/AllListedDigestsMatch=false，不修复。6专项、全套1877、publish 27文件两构建一致、独立`acceptance_signature_digest_chains.py`（Python SHA256重算+CLI链深/mismatch exit2/broken退出1）与常规acceptance 23项通过。 [范围与位置](../SIGNATURE-DIGEST-CHAINS.md) · [证据](../verification/increment-264-signature-digest-chains.json)
当前263：签名SignedInfo未解释子树只读结构摘要：Seal/StampAnnot/Parameters/Provider.ExtendData记录名称/命名空间/深度/属性数/文本字符数（单字段≤256节点、深度≤8、属性≤64、文本≤4096、序列化≤16Ki，合计≤512节点）；不输出文本值/URL/外部目标、不解释、不访问；注释/PI/超限拒绝；摘要进入链报告与CLI`inspect-signature-chains`/`inspect-signatures`，状态仍`NOT_VERIFIED`，既有签名行为不变。5专项、全套1871、publish 27文件两构建一致、独立`acceptance_signature_diagnostics.py`与常规acceptance 23项通过。 [范围与位置](../SIGNATURE-DIAGNOSTICS.md) · [证据](../verification/increment-263-signature-extra-summaries.json)
当前262：OFD签名索引只读结构诊断：`ReadSignatureDiagnostics`解析声明索引与`Relative`链（深度/根/顺序），报告未声明方法/日期/CheckMethod、不可解析日期、声明0字节SignedValue、未解释SignedInfo字段；缺失/自引用/环/超深Relative显式拒绝；状态恒`NOT_VERIFIED`，不打开SignedValue内容、不算摘要、不验签/证书/时间戳、不联网。新CLI`inspect-signature-chains`，`inspect-signatures`/摘要比较不变。6专项、全套1866、publish 27文件两构建一致、独立`acceptance_signature_diagnostics.py`与常规acceptance 23项通过。 [范围与位置](../SIGNATURE-DIAGNOSTICS.md) · [证据](../verification/increment-262-signature-diagnostics.json)
当前261：Document Extensions/Versions有界只读约定：`OfdExtensions`（元素≤256/属性≤1024/深度≤16/文本≤64Ki/序列化≤256Ki；注释/PI/非空白文本/容器属性/空/重复拒绝）只保留XML infoset，不执行/联网/解释；`Version`限定1..16 ASCII数字与点无空段、`DocType`1..32可打印ASCII。PDF/SVG/HTML静态转换需显式`OmitDocumentExtensions`（CLI`--omit-document-extensions`）否则拒绝，不静默丢弃；文档重写型编辑/合并继续拒绝扩展。6专项、全套1860、publish 27文件两构建一致、独立`acceptance_extensions_versions.py`与常规acceptance 23项通过。 [范围与位置](../EXTENSIONS-VERSIONS.md) · [证据](../verification/increment-261-extensions-versions.json)
当前260：OFD-A预检新增第24条规则`REFERENCE_CLOSURE`：XML部件引用闭包/自包含深度（Document→CommonData/Pages/TemplatePage→Page/Template/Res→FontFile/MediaFile/ICC载荷、注解外观、附件载荷）；悬空目标/重复页或模板ID/未声明模板/注解页ID不匹配=ERROR，不可达XML=WARN；深度默认16（1..64）与XML/引用/问题预算；不打开载荷、不解析内联内容/资源ID、不修复、不签名。7专项、全套1854、publish 27文件两构建一致、独立`acceptance_reference_closure.py`（clean/broken/orphan三态、退出码2/0、24规则）与常规acceptance 23项通过。规则总数23→24，旧8处计数与2处宽选助手同步更新并保留原记录。 [范围与位置](../REFERENCE-CLOSURE.md) · [证据](../verification/increment-260-reference-closure.json)
当前259：多源字符簇区域查询保守子集：仅完整不等计数多源簇、仅按源基线原点半开矩形命中、整簇返回一次且不返回逐字符坐标，不用输出字形间距冒充源坐标；模板/复合需显式include；等计数歧义/非水平/缺显式X/Y/非整簇/源超256继续拒绝。6专项、全套1847、publish 27文件两构建一致、独立`acceptance_cluster_regions.py`（Python重算源基点、无Characters字段、PDF字节一致、Pillow）与常规acceptance 23项通过。 [范围与位置](../CLUSTER-REGIONS.md) · [证据](../verification/increment-259-cluster-regions.json)
当前258：多行重复表头支持表头带内 RowSpan：表头单元格纵向合并不跨入正文行，合并后的表头组每页绘制一次、背景覆盖整组高；表头可结合 ColumnSpan/富文本/Content/图片/垂直对齐/MinimumHeight，表头带超高或无法与正文组同页时拒绝。正文 RowSpan 保持既有整页连接组；SplitOversizedText/Content 仍拒绝 RowSpan 与非零 MinimumHeight；跨行分割、任意嵌套表格与完整 Java Table/Div 等价仍未支持。7专项、全套1841、publish 27文件两构建一致、独立`acceptance_header_rowspan.py`（6页全部重复合并表头、PDF/SVG字节重生成、Pillow）与常规acceptance 23项通过。1项旧表头RowSpan拒绝探针改为跨入正文仍拒绝并保留原记录。 [范围与位置](../HEADER-ROWSPAN.md) · [证据](../verification/increment-258-header-rowspan.json)
当前257：非Goto/URI对象动作改为只读容错：GotoA/Sound/Movie/页面PO/DO、非CLICK自动事件与未知动作不再让页面加载整体失败，而由`OfdPage.UnsupportedActions`/`OfdReader.GetPageUnsupportedActions`/`UnsupportedActionUsage`记录（页面+首层模板实例）；不执行/不联网/不导航，PDF不输出、静态SVG容忍且无锚点，CLI inspect-links报告。合并/页面组合与链接编辑遇到这类文档明确拒绝；结构非法（重复/组合/非直接宿主/隐藏/缺Event/外来命名空间）、URI scheme限制与内部Goto行为保持。5专项、全套1834、publish 27文件两构建一致、独立`acceptance_unsupported_actions.py`（由8个动作、7个未支持实例、1个URI/0Dest、merge拒绝、PNG）与常规acceptance 23项通过。5项旧"Event=PO必须拒绝"探针改为"缺Event仍拒绝"并保留原记录。动作真实语义与媒体/页面切换、PDF阅读器/GUI交互仍NOT_VERIFIED。 [范围与位置](../UNSUPPORTED-ACTIONS.md) · [证据](../verification/increment-257-unsupported-actions.json)

当前256：补齐直接宿主对象`CLICK` `URI`外部链接的只读读取/检查与PDF `/URI`链接输出（`/A << /S /URI /URI (..) /Base (..) >>`，无`/Dest`）；URI/Base 限可打印ASCII与 http/https/mailto/相对引用，拒绝 javascript/data/file、协议相对、控制字符、组合/自动/多动作与 GotoA/Sound/Movie/PO/DO；页面加载不再因 URI 动作整体失败。Reader 新增`GetPageExternalLinks`/`ExternalObjectLinkUsage`，模板首层实例、旋转/复制/裁剪/合并保留；SVG 仍需显式`--omit-object-links`静态省略。7专项、全套1829、publish 27文件两构建一致、独立`acceptance_uri_actions.py`（Python ZIP/XML/PDF/PNG、恶意 scheme 拒绝）与常规acceptance 23项通过。两项旧探针把“URI 必须拒绝”改为“javascript: 必须拒绝”，原记录保留。URI从不执行/联网；PDF阅读器与GUI点击、跨应用策略、IDN/百分号规范化仍NOT_VERIFIED。 [范围与位置](../URI-ACTIONS.md) · [证据](../verification/increment-256-uri-actions.json)

当前255：补齐上游 `AnnotType` 的 Stamp 静态外观与 `Annot.Subtype`/`Parameters` 有界保留：分组 PageBlock 或单个直叶子接入既有 Path/Text/Image 外观管线，读/渲染/PDF/SVG/HTML flatten/编辑移动旋转复制合并保留 `Type=Stamp` 与外观身份；混合叶子、超过预算的 extras、Link 类型继续明确拒绝。7专项与全套1822通过；Windows publish 27文件两构建一致；新增 `scripts/acceptance_stamp_annotations.py` 以独立 Python ZIP/XML/PDF/PNG 核对并通过，常规 acceptance 23项通过。三项旧探针（Stamp 拒绝/Subtype 拒绝）按新契约改为仍不支持的 Link/空 Subtype，原失败记录保留；**不存在任何电子签章/证书/验签/时间戳语义，真实带签章文档仍受签名输入整体拒绝限制**。[范围与位置](../STAMP-ANNOTATIONS.md) · [证据](../verification/increment-255-stamp-annotations.json)

当前254：Windows x64 首次完整实测（2026-11-08）：Release 构建 0 warning/0 error；全套 1815/1815 通过；27 个发布文件两次强制非增量 publish 逐字节一致；空 PATH 发布 CLI 的 inspect/create/convert-pdf/render 通过；`scripts/acceptance.py` 23 项检查通过（Python 3.12.10 + FontTools 4.61.1 + Pillow 12.3.0）。首轮 6 项 Windows 失败已定位为平台字节形式并修复为宿主无关序列化：PDF 内容流、SVG 序列化固定 LF，ZIP 中央目录固定提交参考中的 Unix 元数据；原失败记录保留、阈值未改。重新生成的确定输入文档中 322/328 与提交 Linux 参考逐字节一致；6 份 svg-diagonal 测试输入仅 OFD.xml 随机 DocID 不同（显式非确定输入）。Windows 程序集/PDB/apphost/deps.json 属平台构建产物，不作跨平台字节等价声明；macOS、GUI/受限 HTML 实际显示、PDF-UA、广泛厂商互操作及远端 CI 仍 NOT_VERIFIED。 [Windows 冷启动记录](../handoff/windows-cold-start.json) · [254 证据](../verification/increment-254-windows-portability.json)

当前253：ccmp已实现有界GSUB1/2/4/extension7；Writer/Flow支持单标量及UTF16源长度≠输出字形数的完整多源码簇，均要求名义横向定位。等计数歧义、非名义GPOS/offset、复杂脚本及多源簇逐字符区域坐标仍未支持。[当前边界](../OVERLAP-CLUSTER-TEXT.md)。以下按轮次列出的数字为历史验收记录，不能作为当前功能缺失判断；原始冻结证据不改写。

251推进簇模型：字体GSUB2可返回共享UTF16原文簇，插入不递归，部分重组范围归并，完整重组保留源字符。251当时Writer/Flow尚拒绝最终多字形簇；该限制已由252单标量及253不等计数多源簇子集部分替代，等计数歧义和非名义定位仍拒绝；最终单字形重组贯通中文多页输出编辑。5专项、1800全套、23发布检查及独立23HB/FontTools(含非BMP)、8OFD对象、92CLI/28PDF页/42同后端零差通过。旧type2输入未改，旧严格失败保留。 [范围及核心后续](../DECOMPOSITION-CLUSTERS.md) · [证据](../verification/increment-251-decomposition-clusters.json)

250多行重复表头API支持0–16前导行，统一整行/正文跨行组/超高文字图文分片，保留原逻辑索引和旧字符串0/1入口字节；6专项、1795全套和23发布检查通过。独立FontTools/四页计划核对40文字行及108网格边界，74CLI/32PDF页/48同后端零差通过。表头RowSpan仍缺；250阶段的ccmp分解缺口已由251–253部分补齐，旧失败及未验边界保持。 [范围](../MULTI-ROW-HEADERS.md) · [证据](../verification/increment-250-multi-row-headers.json)

249显式简单整形新增有界ccmp前置阶段（GSUB1/4/extension7），保留原文簇并接入固定文字/段落/表格；4专项、1789全套及23发布检查通过。独立20HarfBuzz/FontTools字形度量、8OFD对象、87CLI/28PDF页/42同后端零差通过。249当时类型2分解尚拒绝，现已由251–253覆盖有界子集；附标/上下文/复杂整形仍拒绝，旧严格失败及未验范围保留。 [范围](../CCMP-SHAPING.md) · [证据](../verification/increment-249-ccmp-shaping.json)

248高层API/CLI创建与更新2–32段显式文字批注，独立位置、同样式，保留ID和透明页块；4专项、1785全套、23发布检查通过，独立60CLI/20PDF页/30同后端零差与FontTools字距核对通过。初始资源后缀分类探针错误已记录纠正；旧严格失败及未验边界不变。 [范围](../TEXT-CODE-EDITING.md) · [证据](../verification/increment-248-text-code-editing.json)

247补齐chunky GrayAlpha8 TIFF，明确非关联alpha，贯通中文OFD导入显示/PDF/SVG/旋转合并；4专项、1781全套和23发布检查通过。39libTIFF原始样本+独立公式一致，65CLI/8PDF页/12同后端零差；Pillow16异常+23直接RGBA严格差异保留，探针exit1。非完整TIFF、非全库视觉通过。 [范围](../TIFF-GRAY-ALPHA.md) · [证据](../verification/increment-247-gray-alpha-tiff.json)

246透明嵌套页块中的2–64笔路径批注，保留分支/空组/绘制顺序/隐藏笔画和全部ID，支持编辑转换合并。6专项、10旧分组、1777全套及23发布检查通过；独立75CLI/26PDF页/39同后端零差、8路径几何和99身份核对通过。仅透明组去除对照；244原6项默认失败、旧77PDF字节及其他旧失败未清除。 [能力与限制](../GROUPED-PATH-ANNOTATIONS.md) · [证据](../verification/increment-246-grouped-path-annotations.json)

245定位原生圆端帽/连接的14边采样相位差，新增显式四象限模式（CLI --round-strokes quadrants），13组原生零差；为保留137冻结画笔，默认6项失败不改。精确扫描逐轮廓缓冲保持原4MiB限制。7专项、1771全套及23发布检查通过；独立最小SVG4失败/2通过仅限定本机RSVG/Cairo，非全库视觉通过。 [原因和限制](../ROUND-STROKE-PHASE.md) · [证据](../verification/increment-245-round-stroke-phase.json)

244新增6项严格视觉失败：缩放旋转及合并对应页Native20通道/max2、RSVG24/max2、Cairo24/max2。源/裁剪/其余页及额外已变换坐标正文控制通过，原CTM控制失败仍保留；未完全定位，不能宣称后端无缺陷。独立探针原先误要求导入前后资源ID相同，已改为解析对应RGB8定义并精确比较颜色/alpha，原失败记录保留。全部旧参考和视觉失败不变；多路径仅同框、同视口直接路径，混合/分组/高层添加API仍未实现。

243功能/同后端对照通过，不代表跨后端/全库视觉通过。原38mm窄框/X18反向字形越界仍拒绝，初始模板计数/单位CTM探针错误有记录。旧242Gray16参考解码、LittleCMS/HarfBuzz、旧77 PDF字节差异及所有旧失败、NOT_VERIFIED、平台/冷启动/HTML/CI未验保持。 [范围](../READING-DIRECTION-REPLACEMENT.md)。

242参考探针明确exit1：Pillow12.3.0有8份MM/MinIsWhite解码错误、36份直接RGBA零差失败max255；36份输出精确符合公开整数夹值0..255模型，非全16位线性转移。Java Debian21.0.12.1有22份16位Predictor2明确拒绝，另22份严格显示一致。独立libTIFF44样本/65536公式及12同后端控制通过，不抹去上述失败或扩大到所有版本。旧77 PDF字节不等及其他旧失败/NOT_VERIFIED/冷启动/CI/平台边界保持。 [范围](../TIFF-GRAY16.md)。

241新输入最初Cairo678/max116、RSVG2/max1已冻结；只省略新多段外观完全覆盖Boundary的冗余视口，24最终同后端零差通过，实际小裁剪与旧单段单位变换保持。不是通用Cairo问题全部解决。旧77 PDF字节不等、其他旧严格视觉失败、NOT_VERIFIED、HTML/冷启动/CI及平台未验边界不变。 [范围](../MULTI-CODE-TEXT-ANNOTATIONS.md)。

240只补内存草稿目录移除；删除引用目标可能使文档失效，CLI明确标记未做图验证。239旧77 PDF字节不等继续保留，首差异来源不等于全部差异已解释。本轮不修改PDF渲染或冻结参考，旧视觉失败/冷启动/CI限制不变。

239追加检查：旧77 planar-TIFF/source.pdf 原字节比较为false（37684对36878B），不是本轮新样例失败。首差异为c19cbae9早已加入的PDF字形透明组，已证明该提交早于239基线；4个图像流原字节一致。未推导所有字节差异或跨后端完全等价，参考文件未改。[记录](../verification/increment-239-completion.json)。

239无新增已知产品/视觉失败。44Pillow与36方向1的Java严格像素一致，12同后端控制零差，不是全后端/全格式保证。初始测试截断Pillow多页末尾填充而非数据，已按实际条带边界修正并保留失败；产品未放宽。所有旧严格失败及冷启动/HTML/CI未知保持。

238未新增已知产品/视觉失败；原测试相对路径构造错误、PDF共享资源重复计数错误已修正，原失败保留。新12组同后端零差及原始像素流通过不是跨后端或全库视觉通过。旧LittleCMS/HarfBuzz等严格失败及冷启动/HTML/CI未知保持。

237无新增已知产品/视觉失败；首轮样例缺字和探针空白比较错误已修正，保留原失败及精确原因。现在还直接解码PDF TJ/ToUnicode核对原空格。简单表格整形不是rich/复杂脚本，旧HarfBuzz4项、LittleCMS10项严格失败继承未变。

236没有新增已知视觉失败；21新混合表格及27旧文本表格同后端控制零差，不代表跨后端通过。初次测试辅助代码nullable Box编译错误已修正，原日志保留。RowSpan/MinimumHeight拆分、嵌套/行内图片/复杂整形未实现；LittleCMS原10项严格失败及其他旧失败继承未放宽。

235无新增已知产品/视觉失败；24同后端控制通过，不是全库视觉通过。默认Substitution拒绝仍在，需显式选择；图片批注和HTML等入口未开放选项。ImageMask尺寸必须匹配所选图；单host ReplaceImage遇替代声明拒绝。LittleCMS234十项strict失败及其限定证据继承，未重跑。

234新增LittleCMS2.19/Pillow12.3.0原零差10失败max1、13通过；NOOPTIMIZE仍10失败，独立线性sRGB公式23例一致，目标colorants量化值有差异，但不是全部根因证明或产品全面无缺陷证明。30同后端控制零差。拒绝灰度/16位ICC、非意图1、LUT/HDR/CMYK；原失败及冷启动/HTML/Actions边界不变。

233新控制12同后端零差；首轮测试ID类型编译失败、独立探针绝对BaseLoc解析失败均保留并修正。Pillow getdata弃用警告非产品错误。显式ImageMask暂拒绝，PNG透明度支持；不是脱敏/任意对象编辑。旧失败及冷启动/HTML/Actions边界保持。

232新增27同后端零差，未新增视觉失败。首轮测试编译、缺少测试字体字形及MaxDecorations预算断言错误原日志保留。审查发现新重载导致旧第四参数0编译歧义，已改为第六必填参数并补编译回归，原错误日志保留。新拆行仅显式纯文本/rich cells，非任意表格或Java Div等价；旧失败和冷启动/HTML/Actions边界未重验。

231新控制12同后端零差，没有新增视觉失败；独立工具有Pillow12.3 getdata弃用警告，不影响本次结果。原始测试编译失败保留。共享资源替换保留旧载荷，非脱敏；只验证选中声明/新图，不保证其他未知内容能转换。旧失败及冷启动/HTML/Actions边界保持。

230提交后额外原始ZIP比较失败：layout-text默认元数据生成随机DocID。逐部件检查证明仅OFD.xml的DocID不同，其余字节相同；4份固定输入PDF仍逐字节通过。原失败与独立结构/PDF核验分别保留在[追加记录](../verification/increment-230-completion.json)，不声称该CLI随机输出整包可复现。

230：新控制18同后端零差；初始V负偏移宽度和CLI默认字号分页预期错误保留于[证据](../verification/increment-230-shaped-flow.json)。不是跨后端视觉或复杂整形通过。贪心簇断行可保守拒绝，硬段16384UTF16、行1024映射及共享预算限制保持。旧失败和未验范围不变。

229本轮严格控制20项零差，无新增视觉失败；首轮测试辅助代码3失败的原日志保存在紧凑证据中。此处范围是缓存XML的内存子树提交，不是全容器、自动引用/排版修复或磁盘事务。旧失败及冷启动/HTML/Actions限制保持。 [范围](../DIRECTORY-XML-FLUSH.md)、[证据](../verification/increment-229-directory-flush.json)。

228新注释缩放初始33项对照中12项失败（RSVG最大1、Cairo最大130）；已定位并移除完全包含Boundary的冗余裁剪，保持原输入/阈值后33项全零。初始输出与证据保留，较小裁剪仍生效。这不关闭226等旧失败。路径缩放仍要求精确可表示，1.3倍等输入可能拒绝；不是完整注释等价。

227在明确选择后静态省略受支持对象链接，未新增视觉失败。不是可交互SVG或接受任意Actions；旧226的RSVG145/max2和既有独立失败继续保持，未重复改判。[范围](../SVG-OBJECT-LINK-OMISSION.md)。

226新增严格未通过：RSVG裁剪后适配纸张145通道/max2（原生/Cairo对应控制零差）。独立手写图片SVG在librsvg2.60.0/Cairo1.18.4复现相同带符号差值；原失败和exit1保留，不推导所有版本无产品问题。SVG未指定省略选项的导航/链接及超PhysicalBox的PDF印刷提示仍拒绝。[记录](../verification/increment-226-page-fit.json)。

本页是可执行的分流清单，不是所有历史断言的穷举。旧结果记录当时版本；没有新回放不能断言旧差异在当前二进制仍完全相同。不得修改阈值、输入或参考来“变绿”，也不能把预期exit1算作全视觉通过。

| 项目 | 已确认状态和证据 | 下一步/边界 |
|---|---|---|
| legacy kern覆盖字距 | [214 JSON](../verification/increment-214-legacy-kern.json)：18规范/FontTools一致，HarfBuzz10.2.0为14一致/4不同。AV规范覆盖后1175units，参考1055符合累加；[源码与数值依据](../LEGACY-KERN.md) | 保留原失败；不要让产品违背覆盖语义去适配参考。没有新版本/新假设无需重复整轮实验 |
| RLE4奇数原始索引段 | [215 JSON](../verification/increment-215-rle-bmp.json)：44产品/自生成/JDK21.0.12.1一致；Pillow12.3.0为39一致/5异常。已安装Python解码路径对字节数向下取整漏最后半字节 | 原文件和探针exit1保留。只限定该版本/路径，不泛化所有Pillow，不修改系统库掩盖失败 |
| 当前原始105 Cairo170/max187案例 | [VISUAL-STATUS](../VISUAL-STATUS.md)记录160用原输入重放已经零差；只移除Glyph Group的独立对照会恢复170/max187 | **不要再把该特定当前版本案例写成仍未修复**。旧冻结PDF仍保留旧失败；不等于任意裁剪/透明已解决 |
| 默认8ppm端帽/边缘精度 | [VISUAL-PRECISION](../VISUAL-PRECISION.md)、[STROKE-BOUNDARIES](../STROKE-BOUNDARIES.md) | 默认路径与可选SourceSpace存在明确限制；局部修复不等于全页原参考通过 |
| 圆点线PDF | [ROUND-DOTS](../ROUND-DOTS.md)、[PDF-SOURCE-DOTS](../PDF-SOURCE-DOTS.md)、[PDF-CURVE-DOTS](../PDF-CURVE-DOTS.md) | 可选source circles/显式曲线flatness关闭特定Cairo差异，默认literal dash及Splash差异不能随之改判 |
| SVG文字裁剪/渐变 | [SVG-TEXT-CLIPS](../SVG-TEXT-CLIPS.md)、[SVG-DIAGONAL-EXTENTS](../SVG-DIAGONAL-EXTENTS.md) | 独立SVG对照与跨Native/PDF比较不同；既有2070/2152等及小通道差异只按各自输入/版本解释 |
| JPEG/PNG/TIFF/GIF参考差异 | [JPEG-EXPORT](../JPEG-EXPORT.md)、[PNG16](../PNG16.md)、[PNG-NORMALIZATION](../PNG-NORMALIZATION.md)、[TIFF-PALETTE](../TIFF-PALETTE.md)、[INCREMENT-69](../INCREMENT-69.md)、[INCREMENT-73](../INCREMENT-73.md) | 保留IDCT、色键/量化、Java交错和灰度等限定结论；例如211的Java调色板139通道/max1仍失败。部分更早原始载荷已删除，不能承诺每条都能复放 |

当前216显式UVS和217显式启用的普通段落UVS自动换行/分页通过；220已显式接入富文本/表格UVS；完整IVD注册表/复杂文字整形及跨span选择仍未实现。该局部通过不重分类上表历史失败。

224新增画布四向定位与字距已验证；无竖排GSUB/vmtx、复杂整形或BiDi。独立Java参考隔离了字体宽度来源，不能扩称AWT/font加载等价。旧全视觉失败不重分类。

225的30组GPOS single/pair新样例与HarfBuzz一致，不改变214旧legacy-kern四项失败。新增范围只在显式简单整形入口；Flow/Canvas普通文字不自动整形，上下文、marks及通用特性选择仍缺。

## 不可写成已验收

- 本次新克隆的首次SDK构建因NuGet-Migrations命名互斥锁目录EROFS失败，未完成冷测试/publish；不得以原环境1602项通过代替。见 [冷启动记录](cold-start.json)。Windows 后续已另行完成冷构建/全套/publish/CLI/acceptance 实测，见 [windows-cold-start.json](windows-cold-start.json)；那条 Linux 阻塞记录保持不变。

- Windows 已完成 2026-11-08 的单机冷启动、构建、全套测试、publish、空 PATH CLI 与 pinned FontTools/Pillow 验收；**这不等于** macOS、GUI/受限 HTML 实际显示、PDF-UA、广泛厂商互操作或跨平台视觉像素等价，也未被远端 CI 验证。
- HTML实际显示曾被浏览器管理员策略拒绝。静态结构/资源检查不等于显示通过；不能换地址、协议、工具或环境来绕过该拒绝。未来需要正常获准的验收条件。
- Actions读取被拒，不能换API/凭据绕路。工作流文件存在、Git推送成功都不能推导远端CI成功。
- 原环境曾拒绝受限进程元数据、特定缓存/规范/源文件访问；不要为清理或诊断重新探测/绕过。正常新环境的权限以其明确配置为准，不能把新克隆当绕过旧目标限制的方法。
- SHA256/SM3摘要一致仅证明所比较字节一致，不证明签名、身份、信任链或时间；输出仍NOT_VERIFIED。
- 普通文本源提取/对象删除不是可见字形提取、OCR或不可逆脱敏。

每次处理差异，先冻结输入SHA256、源码提交、参考工具版本和原判定；再做一个独立控制区分产品缺陷/比较条件/外部实现。仅有数值拟合不能冒充源码证明。缺原输入时标“历史记录，当前未复现”，不要伪造恢复。

218显式多页TIFF扫描件通过所列独立页链/像素控制；默认单图API仍拒绝多页，SubIFDs/共享范围/BigTIFF/tiles/ICC/alpha仍未覆盖。多页归档标签不保证完整原始扫描文档，转换不做OCR。此前参考版本差异未重跑或重分类。

219显式附件命名空间合并通过有界验收；`merge-ofd`/编辑器未自动启用该政策，同名书签冲突和附件内部业务引用仍需调用方明确处理。新样例首轮因字体子集缺“二”失败，已改用其支持的数字标签且保留初始记录，不是放宽字体缺字或视觉门槛。旧严格失败与平台/CI/冷启动未知状态不变。

220新增测试曾有分页构造不足及文化敏感StartsWith误判选择符的问题，已保留失败并针对性修正测试，未改产品阈值或冻结参考。当前6专项和独立控制通过，但单字形控制复用输出位置，不能替代所有布局的独立证明；同后端零差不消除旧跨后端差异。

221书签命名空间的XML/PDF跳转和同后端外观核验通过；未消除旧跨后端失败。首轮新测试编译CS8604警告已修正测试注解，日志摘要保留；没有修改视觉门槛。独立工具验证与主会话审查不等于第二位AI审核。

221提交后空PATH探针首轮遗漏DOTNET_ROOT而未找到已安装运行时，未产生输出；明确指向既有安装目录后重跑成功且OFD原字节一致。属于调用环境错误，不是安装/权限或产品缺陷；记录在221完成证据中。

222原样例仅把Size由4改6、未同步DeltaX，pypdf正文严格比较出现字间空格；原失败OFD/PDF及记录保留。示例调用方同步DeltaX后独立验收通过，不是缓存自动修复排版，也没有放宽文本或像素判定。首轮新测试还曾误用ExtractText文档索引，已保留编译/运行失败并修正测试；产品不作此修复。旧视觉/平台失败不重分类。

222封存前还发现测试预览把原始RGB以PNG扩展名写出，Pillow拒绝解码；现已显式PNG编码，并验证解码像素与原RGB及CLI渲染逐字节一致。原错误哈希和原因保存在222记录；不是产品像素修复，也不改旧视觉门槛。

222末次全套曾因操作者复用已有输出目录触发15项目标已存在拒绝；没有放宽覆盖保护或测试，失败逐项记录在222验证记录中。后续使用空目录重跑，最终结果见同一记录。

223：多文档PDF同名书签的默认拒绝原记录保留；显式NamespaceBookmarks才解除该有界转换障碍。新增测试初次编译误用不存在的类型名，已改为已有DocumentBody。独立PDF内容/导航与同Cairo控制通过，不重分类任何既有跨后端失败或平台未验。
