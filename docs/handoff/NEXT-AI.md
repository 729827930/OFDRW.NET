# 给下一位AI的可执行接续说明

290实现SM2数字签名有界托管原语（gm第六增量）：新增`Ofdrw.Tool.Sm2Signature`，按GB/T 32918（sm2p256v1曲线、256位素域、余因子1）独立实现SM2-with-SM3签名/验签（Jacobian坐标、每次标量乘一次求逆；ZA=SM3(ENTL‖ID‖a‖b‖Gx‖Gy‖Px‖Py)、e=SM3(ZA‖M)；签名r=(e+x1)mod n、s=((1+d)^-1·(k−r·d))mod n；验签t=(r+s)mod n、R=(e+x1')mod n==r），复用同程序集`Sm3ReferenceDigest`，提供`GenerateKeyPair`/`DerivePublicKey`/`ComputeZA`/`Sign`（随机k）/`SignWithFixedK`/`Verify`。CLI`sm2-kat`跑GB/T 32918.5附录A.2标准已知答案（dA=3945208F…→ZA=b2e14c5c…、e=f0b43e94…、r=f5a03b06…、s=b1b6aa29…四项布尔全匹配），`sm2-keygen`/`sm2-sign`/`sm2-sign-fixed`/`sm2-verify`用调用方合成密钥/ID。**仅密码原语，非OFD文档验签**：不做证书链/信任校验、不做SM2加密(C1C3C2)/密钥交换、不解析SignedInfo/SignedValue容器、不读真实私钥；私钥32字节d∈[1,n-2]、公钥65字节04‖x‖y且在曲线上、签名64字节r/s∈[1,n-1]、nonce k∈[1,n-1]、userID≤8191、消息1..64MiB预算均显式拒绝；SM2 verify是真实原语判定，故不设误导性`CryptographicStatus`，改以`Scope`+`Valid`/匹配布尔表达；只用合成/公开标准示例密钥，不读真实私钥、不联网。8专项、全套1977、publish 27文件两构建一致、独立`acceptance_sm2.py`（按规范独立Python仿射SM2+SM3逐字段JSON全等、第二独立fixture交叉核对、OpenSSL 3.5.9双向互操作含验C# CLI真实签名与SM3("abc")核对、篡改/坏密钥/坏公钥/越界/超限拒绝）、SM4/X509/SES v1/v4/v5回归acceptance及常规acceptance 23项通过；sm2-signature样例入库。下一步继续P1：SM2加密(C1C3C2)、证书链/验签、OFD文档加解密容器（FEK/IV/KDF/SM2包裹/EncryptInfo）、归档handler、sign容器接口、PDF图形/字体子集；不要重复285/286/287/288/289/290 v1/v4/v5、X.509只读、SM4与SM2签名原语子集。 [范围与位置](../SM2-SIGNATURE.md) · [证据](../verification/increment-290-sm2.json)
289实现SM4分组密码有界托管原语（gm第五增量）：新增`Ofdrw.Tool.Sm4BlockCipher`，按GB/T 32907-2016实现128位分组/密钥、32轮SM4（256字节S盒、FK常量、CK程序化生成、T=L∘τ与密钥扩展T'=L'∘τ、输出反序），提供`EncryptBlock`/`DecryptBlock`裸分组与`EncryptCbc`/`DecryptCbc`（CBC/PKCS7，与上游`ofdrw-crypto` OFDEncryptor唯一使用的SM4/CBC/PKCS7模式对齐）。CLI`sm4-kat`跑标准附录A已知答案自检（key=plain=0123456789abcdeffedcba9876543210→单分组681edf34d206965e86b3e94f536e4246、100万次迭代595298c7c6fd271f0402f804c33d3f66），`sm4-cipher <encrypt|decrypt> <keyHex> <ivHex> <dataHex>`用调用方提供的合成密钥/IV做CBC原语。**仅密码原语，非OFD文档加解密**：不生成FEK/IV、不做口令KDF、不做SM2密钥包裹、不解析EncryptInfo/DecyptSeed、不做完整性保护或密钥管理；`CryptographicStatus`恒`NOT_VERIFIED`；密钥/IV/分组长、PKCS7填充（1..16且全等）、非16倍数密文、空密文、1..64MiB预算均显式拒绝；只用合成/公开标准示例密钥，不读真实私钥、不联网。7专项、全套1969、publish 27文件两构建一致、独立`acceptance_sm4.py`（按规范独立Python SM4逐字段JSON全等含100万次Python迭代、第二独立fixture与空明文交叉核对、短密钥/IV/非16倍数/空密文/坏hex/坏操作/超限/篡改填充拒绝）、X509与SES v1/v4/v5回归acceptance及常规acceptance 23项通过；sm4-cipher样例入库。下一步继续P1：SM2/证书ASN.1 breadth、OFD文档加解密容器（FEK/IV/KDF/SM2包裹/EncryptInfo）、归档handler、sign容器接口、PDF图形/字体子集；不要重复285/286/287/288/289 v1/v4/v5、X.509只读与SM4原语子集。 [范围与位置](../SM4-CIPHER.md) · [证据](../verification/increment-289-sm4.json)
288实现X.509证书只读DER结构解析（gm第四增量）：新增`Ofdrw.Tool.X509Structure.ParseCertificate`与CLI`inspect-cert <certificate.der>`，按RFC 5280解析Certificate/TBSCertificate为类型化记录（version [0] EXPLICIT DEFAULT v1、serialNumber、signature AlgId、issuer/subject Name=RDNSequence、validity UTCTime/GeneralizedTime CHOICE、SubjectPublicKeyInfo、可选[1]/[2] IMPLICIT uniqueID（v2/v3）、[3] EXPLICIT extensions（v3））；DirectoryString CHOICE支持Printable/UTF8/IA5/BMP，T61/Universal显式拒绝；强制outer与TBS签名算法OID相等（仅结构核对，非验签）。从`SesStructure`提取共享`DerReader`/`DerNode`/`DerLimits`（SES v1/v4/v5行为零回归，1954旧例全绿）。证书/签名值/SPKI公钥/扩展值/算法参数保持不透明字节，CLI只报长度+SHA-256，`CryptographicStatus`恒`NOT_VERIFIED`；DER严格性高于上游（非最短INTEGER/OID、负序列号、非最短长度、拖尾、T61、v1带扩展、算法不一致均拒绝）；1MiB输入/深度16/节点10万/序列号≤20字节/RDN≤64等预算显式拒绝。不验签、不做链校验、不读真实证书私钥、不联网；合成fixture。8专项、全套1962、publish 27文件两构建一致、独立`acceptance_x509_cert.py`（Python TLV walker逐字段JSON全等、第二独立fixture交叉核对、负序列号/算法不一致/v1带扩展/T61/截断拒绝）、SES v1/v4/v5回归acceptance与常规acceptance 23项通过；x509-cert样例入库。下一步继续P1：SM2/证书ASN.1 breadth、归档handler、sign容器接口、PDF图形/字体子集；不要重复285/286/287/288 v1/v4/v5与X.509只读子集。 [范围与位置](../X509-CERTIFICATE.md) · [证据](../verification/increment-288-x509-cert.json)
287实现SES v5只读DER结构解析（gm第三增量）：`ParseSealV5`/`ParseSignatureV5`按pinned上游v5源码解析GM/T 0031-2025印章/签章；与v4唯一结构差异是`SESeal`新增可选第五字段`[0]` EXPLICIT BIT STRING timeStamp（v4印章恒4字段），header/TBS version=5，property/sealInfo/picture/certList/extDatas与v4同形，签章与v4同形。CLI`inspect-ses`先探测版本再分派v1/v4/v5，v1/v4行为不变；自287起所有可识别版本均已支持，未知顶层元数（如3字段印章）抛InvalidDataException "Unknown SES seal structure"退出1。证书/签名/图片/两级时间戳仍不透明（长度+SHA-256），不验签、不读真实证书私钥。acceptance_ses.py与acceptance_ses_v4.py不支持探针由v5改未知元数（v5已支持，285/286记录保持历史）。8专项、全套1954、publish 27文件两构建一致、独立acceptance_ses_v5.py（逐字段JSON全等含两级timeStamp、坏certListType/裸BIT STRING第五字段/未知元数/截断拒绝、v1+v4回归）与常规acceptance 23项通过；ses-v5样例入库。下一步继续P1：SM2/证书ASN.1、归档handler、sign容器接口、PDF图形/字体子集；不要重复285/286/287 v1/v4/v5只读子集。 [范围与位置](../SES-STRUCTURE.md) · [证据](../verification/increment-287-ses-v5.json)
286实现SES v4只读DER结构解析（gm第二增量）：`ParseSealV4`/`ParseSignatureV4`按pinned上游v4源码解析GB/T 38540-2020印章/签章（4字段印章、certListType 1证书列表/2杂凑列表CHOICE、GeneralizedTime日期、TBS GeneralizedTime timeInfo、显式[0]可选extDatas/timeStamp）；CLI`inspect-ses`先探测版本再分派v1/v4，v1行为不变，v5仍Unsupported拒绝；新增GeneralizedTime仅YYYYMMDDHHMMSSZ与PrintableString字符集严格校验；证书/签名/图片仍不透明（长度+SHA-256），不验签、不读真实证书私钥。acceptance_ses.py不支持探针由v4改v5（v4已支持，285记录保持历史）。8专项、全套1946、publish 27文件两构建一致、独立acceptance_ses_v4.py（逐字段JSON全等、v5/坏certListType/截断拒绝、v1回归）与常规acceptance 23项通过；ses-v4样例入库。下一步继续P1：gm v5或SM2/证书ASN.1、归档handler、sign容器接口、PDF图形/字体子集；不要重复285/286 v1/v4只读子集。 [范围与位置](../SES-STRUCTURE.md) · [证据](../verification/increment-286-ses-v4.json)
285实现gm模块首增量——SES v1电子印章/签章只读DER结构解析：`Ofdrw.Tool.SesStructure`按上游VersionParser元数规则识别v1/v4/v5（印章2→v1、5→v5、4→header版本；签章2→v1、4..5→TBS[1]内嵌印章header版本），仅解析v1 SESeal/SES_Signature为类型化记录，v4/v5显式NotSupportedException；证书/签名值/timeInfo/dataHash/图片数据保持不透明字节，CLI`inspect-ses`只报长度+SHA-256；DER严格性高于上游（不定长/非最短/GeneralizedTime/OCTET STRING时间/坏扩展跳过/吞signInfo错误均拒绝）；8MiB输入/4MiB不透明字段/深度16/节点10万等预算显式拒绝。不验签、不解密、不读真实证书私钥、不联网；合成fixture。8专项、全套1938、publish 27文件两构建一致、独立acceptance_ses.py（Python DER walker逐字段全等、v4拒绝、截断拒绝）与常规acceptance 23项通过；ses-v1样例入库。下一步继续P1：gm v4/v5或SM2/证书ASN.1、归档handler、sign容器接口、PDF图形/字体子集；不要重复285 v1只读子集。 [范围与位置](../SES-STRUCTURE.md) · [证据](../verification/increment-285-ses-v1.json)
284实现PDF→OFD最小文本转换：`PdfOfdConverter.Convert(pdf,callerTtf)`/CLI`pdf-to-ofd`把仅文本简单PDF（MediaBox、简单/Type0 ToUnicode、Tf/Td/TD/Tm/TL/T*/Tj/TJ/'/"）转为最小OFD（pt→mm、定位文本、嵌入caller字体），重开逐页核对；DocID=PDF SHA-256前32位、无日期，同输入逐字节复现；图形/cm/旋转剪切/Type3/缺字形/越界/超限拒绝。修复283引号算子词法不可达（T*/'/"曾静默跳过）与acceptance.py在中文Windows的stderr解码崩溃（errors=replace，断言不变）。6+6专项、全套1930、publish 27文件两构建一致、独立acceptance_pdf_ofd.py与常规acceptance 23项通过。下一步继续PDF输入图形/字体子集或P1密码学/归档缺口；不要重复284文本子集。 [范围与位置](../PDF-INPUT.md) · [证据](../verification/increment-284-pdf-ofd.json)
276真实文档高频拒绝根因修复：混合文档含可子集TrueType与不支持CFF时，整包重写此前直接失败。新增opt-in `OfdFontSubsetLimits.SkipUnsupportedFonts`/CLI`--skip-unsupported-fonts`：仅子集支持字体，不支持字体保留原字节并在Parts中记录SkipReason，计数Replaced/Skipped且不宣称支持；默认仍严格拒绝。专项8+9、全套1905、publish 27文件两构建一致、独立acceptance（mixed仅改TTF、CFF字节不变、报告1替换1跳过、CLI输出与样例一致、文本/240×160 PNG一致）与常规acceptance 23项通过；mixed样例入库。下一步继续CFF/PDF输入等P1缺口。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-276-font-subset-mixed-skip.json)
275实现集合字体face提取与子集写回：被引用载荷为TTC/OTC时先`SfntFontCollection.ExtractFace(FaceIndex)`得到独立sfnt再走TrueType子集（保留ID或--compact-glyphs），包内替换为独立子集字体，其余部件字节不变；缺失face/CFF集合/越界/损坏/超限拒绝。新增自有单面TTC fixture与original/subset-collection样例；独立acceptance（TTC 880→独立772字节/glyph3、CLI输出一致、文本/240×160 PNG一致）与常规acceptance 23项通过；全套1904。下一步推进CFF集合/可变字体或PDF输入等P1缺口。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-275-font-subset-collection.json)
274实现TrueType复合字形闭包子集：保留复合字形时递归保留全部组件（深度≤8、组件≤100000，循环/越界拒绝）；重编号时改写组件glyphIndex为新ID并保留flags/变换字节，非重编号保持原ID，未引用复合字形仍可清空；新增自有合成fixture与composite包样例。专项8+7、全套1903、publish 27文件两构建一致、独立acceptance（复合字体680字节/glyph3、组件改写为紧凑base字形、文本/240×160 PNG一致、CLI输出与样例一致）与常规acceptance 23项通过。下一步推进CFF/集合/可变字体或PDF输入等P1缺口。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-274-font-subset-composite.json)
273实现TrueType完整子集第一阶段（glyph重编号，opt-in）：`RenumberGlyphs`把glyph0+used按新ID紧凑排列，重写glyf/loca（long）、hmtx/hhea.numberOfHMetrics、maxp.numGlyphs、cmap format4/12（映射新ID）、post v3、head indexToLocFormat与校验和；保留复合字形/其他cmap格式/损坏/裁空映射拒绝；CLI`--compact-glyphs`默认关闭，包重写仍只替换字体载荷。专项7+6、全套1901、publish 27文件两构建一致、独立acceptance（compact字体1188→1108、glyphCount12→3、A/V映射新ID1/2、CLI输出与样例一致、文本/PNG不变）与常规acceptance 23项通过。下一步推进复合字形闭包/CFF子集/PDF输入等P1缺口。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-273-font-subset-compact.json)
272实现TrueType子集cmap裁剪（显式opt-in，保留glyph ID）：`TtfSubsetter.Subset(...,options:new(PruneCmap:true))`删除映射到已清空字形的编码、保留used映射/glyph ID，重建format4/12子表与cmap编码记录偏移；format14等不支持格式/损坏/裁空子表显式拒绝；经`OfdFontSubsetLimits.TtfOptions`与CLI`subset-fonts --prune-cmap`接入，默认关闭保持旧字节；包重写仍只替换字体载荷。专项6+5、全套1899、publish 27文件两构建一致、独立acceptance（pruned字体1364→1188、cmap 12→3、used A/V映射不变、CLI输出与样例一致、文本/PNG不变、PDF/覆盖拒绝/源不变）与常规acceptance 23项通过。下一步推进hmtx/post裁剪或字形重编号、PDF输入等P1缺口。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-272-font-subset-cmap.json)
271实现字体子集写回OFD包：新增`OfdFontSubsetter.Build`与CLI`subset-fonts`，仅替换被页面/模板/Composite/注解文本引用的TrueType FontFile载荷，其余部件逐字节不变；新包重开核对文档/页数，跳过未变小项，源/目标不覆盖保护；CFF/集合/保留复合字形/坏字体/超限拒绝且无部分输出。4专项、全套1897、publish 27文件两构建一致、独立`acceptance_font_subset_package.py`（仅字体部件变化、FontTools glyph顺序/cmap/hmtx、空轮廓、CLI export-text一致、240×160 PNG像素一致、PDF有效、subset-fonts与样例一致、覆盖拒绝、源不变）与常规acceptance 23项通过；font-subset-package样例入库。下一步推进cmap/hmtx裁剪/重编号或PDF输入等P1缺口。 [范围与位置](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-271-font-subset-package.json)
270实现TrueType保留glyph ID的字体子集写入首版（真实字体字节，不写OFD包）：`TtfSubsetter.Subset`复制除glyf/loca外表表、未用字形空轮廓、保留字形逐字节、glyph顺序/cmap/hmtx不变，重写loca/glyf与sfnt目录校验和/head.checkSumAdjustment；CFF/OTTO、TTC/OTC、截断/越界/保留复合字形显式拒绝；不重编号/不裁剪cmap/hmtx/不做PDF-A。5专项、全套1893、publish 27文件两构建一致、独立`acceptance_ttf_subset.py`（sfnt逐表+整字体校验和、FontTools glyphCount/cmap/hmtx/used轮廓一致、未用空轮廓、1568→1364）与常规acceptance 23项通过；样例ttf-subset入库。下一步把子集写回OFD包并做PDF/渲染输出不变验收。 [范围与位置](../FONT-SUBSET-WRITING.md) · [证据](../verification/increment-270-ttf-subset.json)
269扩展字体子集只读报告范围（仍不写字体）：在页面+首层模板基础上加入CompositeGraphicUnit展开文本与注解外观文本聚合，新增Page/Template/Composite/Annotation TextObject计数与Composite/Annotation实例计数；仍按嵌入字体数据路径/face去重、恒ReadOnly=true、SubsetWritingSupported=false；不写/不改字体、不裁剪、不读系统字体/网络、不输出文本；缺失字体/坏字体/超限拒绝。6专项、全套1888、publish 27文件两构建一致、独立`acceptance_font_subset_report.py`扩展（全XML 4 TextObject/8标量、类别1/1/1/1、FontTools 757/757核对、CLI计数、无文本泄露、broken退出1）与常规acceptance 23项通过；样例extended入库。下一步推进字体子集写入设计与其余P1缺口。 [范围与位置](../FONT-SUBSET-REPORT.md) · [证据](../verification/increment-269-font-subset-extended.json)
268补齐字体子集化只读使用报告（P1保守子集，不写字体）：新增`OfdReader.ReadFontSubsetReport`与CLI`inspect-font-subset`，对页面+首层模板TextObject按解析后嵌入字体数据路径/face聚合glyphCount、去重usedGlyphCount（cmap+显式CGTransform）、去重usedUnicodeScalars、missingGlyphScalars、IsCff/CanEmbedOutlines与是否含显式字形变换；恒ReadOnly=true、SubsetWritingSupported=false；不写/不改字体、不裁剪表、不读系统字体/网络；缺失字体/坏字体/超限显式拒绝；注解/Composite/PDF文本不在范围。5专项、全套1887、publish 27文件两构建一致、独立`acceptance_font_subset_report.py`（Python XML标量计数+FontTools字形数757/757/12核对+CLI计数/无文本泄露+broken字体退出1）与常规acceptance 23项通过；样例入库。下一步推进字体子集写入前设计与其余P1大块缺口。 [范围与位置](../FONT-SUBSET-REPORT.md) · [证据](../verification/increment-268-font-subset-report.json)
267全新克隆冷启动验收（验证轮，不新增API）：从origin/main浅克隆`027105f`到空目录，仅用跟踪`scripts/dev-env.ps1`与克隆内CLI Home/测试资产；冷构建0警告0错误10.01s、全套1882/1882、publish 27文件、平台矩阵58/58（29命令×2、19输入OFD、25输出/次）、常规acceptance 23项通过，文档输出与提交参考逐字节一致。发现并记录：克隆内官方SDK下载超时（回退既有隔离SDK10.0.403）与跨目录发布二进制非位级一致（27文件中23个DLL/PDB/exe不同、Licenses一致）；后者列入待调查，未解决前不宣称跨目录二进制复现。模块/源码状态不变（0/9/5、0/212/358）。 [范围与位置](../FRESH-CLONE.md) · [证据](../verification/increment-267-fresh-clone.json)
266平台与互操作验收矩阵（不新增API）：Windows隔离SDK10.0.403、空PATH发布产物在独立HOME/TMP/DOTNET_CLI_HOME下两次运行29条命令×2，覆盖URI动作/Stamp/Extensions-Versions/表头RowSpan/多源簇区域/非Goto动作/多源簇文本/多行表头/OFD-A引用闭包/签名链诊断/摘要链（含多文档）；25个生成输出/次逐字节与已提交参考一致且两次运行哈希一致；19个输入OFD用Python标准库校验ZIP CRC并解析全部XML；PDF/SVG/HTML/JSON形状与拒绝退出码独立核对；全套1882/1882、常规acceptance 23项通过。矩阵通过不代表任意文档/平台通过，模块/源码完成率不变（0/9/5、0/212/358），Linux渲染器/GUI/PDF-UA/完整验签仍NOT_VERIFIED。证据入库。 [范围与位置](../ACCEPTANCE-MATRIX.md) · [证据](../verification/increment-266-acceptance-matrix.json)
265补齐签名声明引用摘要比较的多文档作用域：`CompareDeclaredSignatureReferences`支持按一基文档号选择多DocBody包中的签名索引，越界/所选无签名显式拒绝；多文档时对其他文档签名元数据做有界跨文档别名检查（共享索引/描述/SignedValue或损坏声明均拒绝），逐文档Relative链与逐签名摘要比较不变；状态恒NOT_VERIFIED/UNAUTHENTICATED、不读SignedValue/证书私钥、不修复。5专项、全套1882、publish 27文件两构建一致、独立`acceptance_signature_digest_chains.py`扩展（两DocBody独立索引、Python SHA256重算、CLI按文档选择、alias/越界退出1、committed multi-report）与常规acceptance 23项通过；样例入库。下一步继续P1密码学/归档其余缺口或平台验收。 [范围与位置](../SIGNATURE-DIGEST-CHAINS.md) · [证据](../verification/increment-265-signature-multi-document.json)
264补齐签名声明引用摘要比较支持已解析Relative链（仍不验签）：`CompareDeclaredSignatureReferences`先验证Relative图（缺失/自引用/环/深度超限在读取摘要字节前拒绝），再逐签名比较其References（显式SHA256/SHA-256/SM3、32字节期望值、规范绝对FileRef；不读SignedValue/证书私钥）；结果增加`ChainDepth`/`Relative`，报告增加`SignatureCount`/`Roots`/`MaxChainDepth`，`CryptographicSignatureStatus`恒`NOT_VERIFIED`、Scope以`UNAUTHENTICATED`开头；不匹配仍AllListedDigestsMatch=false（CLI exit2）且不做修复。6专项、全套1877、publish 27文件两构建一致、独立`acceptance_signature_digest_chains.py`（Python重算SHA256、CLI链深/NOT_VERIFIED、mismatch exit2、broken Relative退出1、无证书部件/无有效性声明）与常规acceptance 23项通过；样例入库。下一步继续P1密码学/归档其余缺口或平台验收。 [范围与位置](../SIGNATURE-DIGEST-CHAINS.md) · [证据](../verification/increment-264-signature-digest-chains.json)
263补齐签名 SignedInfo 未解释子树的只读结构摘要：`OfdSignatureDescription.ExtraSummaries` 对 `Seal`/`StampAnnot`/`Parameters`/`Provider.ExtendData` 记录名称/命名空间/相对深度/属性数/直接文本字符数，单字段≤256节点、深度≤8、属性≤64、文本≤4096、序列化≤16Ki，合计≤512节点；不输出文本值/URL/外部目标、不解释语义、不访问目标；注释/PI/超限显式拒绝。摘要进入`SignatureChainNode.ExtraSummaries`与CLI`inspect-signature-chains`/`inspect-signatures`；状态仍恒`NOT_VERIFIED`，既有签名元数据/摘要比较/Relative链行为不变。5专项、全套1871、publish 27文件两构建一致、独立`acceptance_signature_diagnostics.py`（XML核对Seal/StampAnnot/Parameters/ExtendData与自定义命名空间、CLI四字段摘要且无值/URL文本、committed extra-report、broken链退出1）与常规acceptance 23项通过；样例入库。下一步继续P1签名/密码学其余缺口或平台验收。 [范围与位置](../SIGNATURE-DIAGNOSTICS.md) · [证据](../verification/increment-263-signature-extra-summaries.json)
262补齐OFD签名索引只读结构诊断（P1保守子集）：新增`OfdReader.ReadSignatureDiagnostics`/`SignatureChainReport`，解析声明索引与`Relative`基签名链（深度/根/顺序），对未声明方法/日期/CheckMethod、不可解析日期、声明0字节SignedValue、未解释SignedInfo字段给出有界只读诊断；缺失/自引用/环/超深Relative显式拒绝；`CryptographicSignatureStatus`恒`NOT_VERIFIED`，不打开SignedValue内容、不算摘要、不验签/证书/时间戳/信任、不联网、不修改。新CLI`inspect-signature-chains`；`inspect-signatures`与摘要比较不变。6专项、全套1866、publish 27文件两构建一致、独立`acceptance_signature_diagnostics.py`（Python核对3项链/描述元数据/不透明载荷、CLI NOT_VERIFIED且无marker/无有效性声明、broken链退出1）与常规acceptance 23项通过；样例入库。下一步继续P1签名/密码学其余缺口或平台验收。 [范围与位置](../SIGNATURE-DIAGNOSTICS.md) · [证据](../verification/increment-262-signature-diagnostics.json)
261补齐OFD Document Extensions/Versions有界只读约定：新增`OfdExtensions`/`OfdDocument.Extensions`/`OfdReader.GetDocumentExtensions`，解析`Document/Extensions`的被动扩展根（元素≤256、属性≤1024、深度≤16、文本≤64Ki、单根序列化≤256Ki；注释/PI/非空白直接文本/容器属性/空/重复容器拒绝），只保留XML infoset、不执行不联网不解释；`Version`校验1..16 ASCII数字与点且无空段、`DocType`1..32可打印ASCII。PDF/SVG/HTML静态转换新增`OmitDocumentExtensions`显式同意（CLI`--omit-document-extensions`），缺省拒绝不静默丢弃；文档重写型编辑/合并继续显式拒绝扩展。6专项、全套1860、publish 27文件两构建一致、独立`acceptance_extensions_versions.py`（Python核对Version/两扩展根/infoset恒等、输出无扩展标记、无同意拒绝且无输出、同意后PDF/SVG字节重生成、HTML、Pillow）与常规acceptance 23项通过；样例入库。下一步按队列做 P1 密码学/签名子集 或平台验收。 [范围与位置](../EXTENSIONS-VERSIONS.md) · [证据](../verification/increment-261-extensions-versions.json)
260补齐OFD-A预检第24条有界规则`REFERENCE_CLOSURE`：从`OFD.xml`默认`DocBody/DocRoot`做有界广度优先可达性（Document元数据指针、Pages/TemplatePage、Page/Template/PageRes、Res的FontFile/MediaFile/ICC载荷、注解外观与附件载荷）；悬空部件/重复页/模板ID/未声明模板引用/注解页ID不匹配=ERROR，不可达XML部件=WARN；`ArchiveCheckLimits.MaxReferenceDepth`默认16、1..64，XML/引用/问题/字节预算沿用；不打开载荷、不解析内联内容/资源ID、不修复、不作签名结论。7专项、全套1854、publish 27文件两构建一致、独立`acceptance_reference_closure.py`（Python ZIP/XML核对clean/broken/orphan、published CLI三态与24规则、退出码2/0）与常规acceptance 23项通过；样例入库。旧8处规则计数/跳过数与2处宽选助手并入新规则，原记录保留。下一步按队列做 C8 Extensions/Versions 或 P1 密码学/签名子集。 [范围与位置](../REFERENCE-CLOSURE.md) · [证据](../verification/increment-260-reference-closure.json)
259补齐253多源字符簇的区域命中保守子集：新增`OfdReader.GetPageTextClustersInRegion`/`TextClusterRegionHit`，只对完整不等计数多源簇按源基线原点半开矩形整簇返回一次（`Text/Utf16Length/SourceScalarCount/GlyphCount`），不返回逐字符坐标、不用输出字形间距冒充源坐标；模板/复合需显式include；等计数歧义、非水平、缺显式X/Y、非整簇/超长源继续拒绝。6专项、全套1847、publish 27文件两构建一致、独立`acceptance_cluster_regions.py`与常规acceptance 23项通过；样例入库。下一步按队列做 C5 OFD-A引用闭包 或 C8 Extensions/Versions。 [范围与位置](../CLUSTER-REGIONS.md) · [证据](../verification/increment-259-cluster-regions.json)
258补齐多行重复表头的表头带内纵向合并（Header RowSpan）：允许前导表头单元格 RowSpan 完全落在表头带内，并与 ColumnSpan/富文本/Content/图片/MinimumHeight 组合；合并后的表头组每页只绘制一次、背景覆盖整组高，正文从表头行后继续；跨入正文行、split 模式 RowSpan、表头组超高明确拒绝；正文 RowSpan 与既有非跨行输出不变。7专项、全套1841、publish 27文件两构建一致、独立`acceptance_header_rowspan.py`与常规acceptance 23项通过；样例入库。下一步按队列做 C4 253多源簇 region 或 C5 OFD-A引用闭包。 [范围与位置](../HEADER-ROWSPAN.md) · [证据](../verification/increment-258-header-rowspan.json)
257补齐非Goto/URI动作的只读容错：GotoA/Sound/Movie/页面 PO/DO、非CLICK自动事件与未知动作不再阻断页面加载；`OfdPage.UnsupportedActions`、`OfdReader.GetPageUnsupportedActions`/`UnsupportedActionUsage` 记录页面与首层模板实例；不执行/不联网/不导航，PDF 不输出、静态 SVG 容忍且不含锚点；合并/页面组合与链接编辑明确拒绝（不可保留则失败）；CLI `inspect-links` 报告 `UnsupportedActions`。5专项、全套1834、publish 27文件两构建一致、独立`acceptance_unsupported_actions.py`与常规acceptance 23项通过；样例入库。下一步按队列做 C3 表格表头/分片 RowSpan 或 C4 多源簇 region。 [范围与位置](../UNSUPPORTED-ACTIONS.md) · [证据](../verification/increment-257-unsupported-actions.json)

256补齐直接宿主对象的`CLICK` `URI`外部链接：只读校验（http/https/mailto/相对引用，Base 限 http/https；拒绝 javascript/data/file/控制字符/组合动作）、Reader `GetPageExternalLinks`/`ExternalObjectLinkUsage`、PDF `/A /S /URI` 链接输出（无 Dest）、SVG 仍须显式 `--omit-object-links` 静态省略、模板/旋转/复制/裁剪/合并保留；页面不再因 URI 动作整体抛错。7专项、全套1829、publish 27文件两构建一致、独立`acceptance_uri_actions.py`与常规acceptance 23项通过；样例入库。不执行/不联网；GotoA/Sound/Movie/PO/DO/自动事件/多动作仍拒绝。下一步按队列做 C7 非Goto动作只读容错或 C3 表头/分片 RowSpan。 [范围与位置](../URI-ACTIONS.md) · [证据](../verification/increment-256-uri-actions.json)

执行队列（自管理）：[BACKLOG.md](BACKLOG.md)（P0/P1/P2，每轮一项；253/255 已完成项已标注）。

255补齐上游 `AnnotType` 的 Stamp 静态外观：分组 PageBlock 或单个直叶子（Path/Text/Image）接入既有外观管线，渲染/PDF/SVG/HTML flatten/编辑移动旋转复制合并保留 `Type=Stamp` 与外观身份；`Annot.Subtype`/`Parameters` 按上限保留（不解释）。7专项、全套1822、publish 27文件两构建一致、`scripts/acceptance_stamp_annotations.py`（独立 ZIP/XML/PDF/PNG）与常规acceptance 23项通过；样例 `samples/documents/stamp-annotations`。Link、混合外观、AddStamp 与电子签章/验签仍未支持（真实带签章文档仍受签名输入整体拒绝限制，属独立大增量）。下一步按队列做 C1 CLICK URI 外部动作或 C7 非Goto动作只读容错。 [范围与位置](../STAMP-ANNOTATIONS.md) · [证据](../verification/increment-255-stamp-annotations.json)

254完成 Windows x64 首次完整交接实测，并把序列化改为宿主无关：PDF 内容流与 SVG 固定 LF、ZIP 中央目录固定提交参考中的 Unix 元数据，`.gitattributes` 保证 SVG/许可证字节引用不被检出换行改写。Windows 上 Release 0警告0错误、全套 1815/1815、27发布文件两次非增量一致、空 PATH CLI 与 `scripts/acceptance.py` 23项通过；重新生成的确定输入文档 322/328 与提交 Linux 参考逐字节一致（其余 6 份仅随机 DocID）。Windows 程序集/PDB/apphost/deps 不作跨平台一致声明；macOS/HTML/GUI/PDF-UA/厂商互操作/远端CI 仍未验。**下一步不要再改跨平台字节约定**，从真实文档缺口继续。 [Windows 冷启动](windows-cold-start.json) · [范围与证据](../verification/increment-254-windows-portability.json)

Windows 环境已可复现：隔离 SDK10.0.403、`scripts/dev-env.ps1`、`.gitattributes` 字节引用均已入库；按 [SETUP](SETUP.md) 的 Windows 小节操作即可。Linux 专属渲染/整形参考工具链（Poppler/RSVG/Cairo/HarfBuzz/Java）在 Windows 上没有本轮实测，不能继承它们的历史结论；只在确实运行后改判。

下一轮建议（按真实文档价值排序，均未被历史"勿重复"排除）：**C2** 补齐上游 `AnnotType` 的 Stamp 静态外观（Path/Image/Text 单叶子复用现有严格管线，读/渲染/PDF/SVG/HTML flatten/编辑合并保留）并给 `Annot` 的 `Subtype`/`Parameters` 有界保留，不新增 `AddStamp`、不宣称验签；真阻塞是含 1 个 Stamp 的文档会让 render/PDF/SVG/HTML 全量失败。**C1** CLICK URI 外部动作是有界较小项（页面加载即抛在 `ObjectLinks.cs`）。**C3** 表头 RowSpan / split 模式正文 RowSpan+MinimumHeight、**C4** 253 多源簇的 region 查询、**C5** OFD-A 引用闭包是后续候选。若用户提供去敏真实 OFD，先用 `inspect`/`inspect-annots`/`inspect-signatures`/`inspect-links`/`render`/`convert-pdf` 定位首个拒绝点再选型；带电子签章的真实文档受签名导出全面拒绝限制，需要独立设计与格式/许可证据，不要用批注工作冒充。

253接通不等计数的完整多源字符簇：Writer/Flow原子换行、原文一次及PDF搜索，支持有界多码到多/较少字形；等计数歧义和非名义定位仍拒绝。1811全套、23发布检查通过；独立5HB/19映射、77CLI/22PDF页/33同后端零差及双提取器原文一次核验通过。旧失败和未验边界保持。 [范围](../OVERLAP-CLUSTER-TEXT.md) · [证据](../verification/increment-253-overlap-cluster-text.json)

252补齐单个Unicode标量到2–256名义横向字形的Writer/Flow输出、原文查询和PDF可搜索性，原文只保留一次；252当时多字符重叠簇仍拒绝，253已支持不等计数子集；等计数歧义及非名义定位仍拒绝。6专项、8批量回归、1806全套、23发布检查通过；独立66CLI/20PDF页/30同后端零差与双提取器原文一次核对，旧簇23HB/42零差回归通过。旧严格失败及未验边界保持。 [范围](../EXPANDED-SCALAR-TEXT.md) · [证据](../verification/increment-252-expanded-scalar-text.json)

251推进簇模型：字体GSUB2可返回共享UTF16原文簇，插入不递归，部分重组范围归并，完整重组保留源字符。251当时Writer/Flow尚拒绝最终多字形簇；该限制已由252单标量及253不等计数多源簇子集部分替代，等计数歧义和非名义定位仍拒绝；最终单字形重组贯通中文多页输出编辑。5专项、1800全套、23发布检查及独立23HB/FontTools(含非BMP)、8OFD对象、92CLI/28PDF页/42同后端零差通过。旧type2输入未改，旧严格失败保留。 [范围及核心后续](../DECOMPOSITION-CLUSTERS.md) · [证据](../verification/increment-251-decomposition-clusters.json)

250多行重复表头API支持0–16前导行，统一整行/正文跨行组/超高文字图文分片，保留原逻辑索引和旧字符串0/1入口字节；6专项、1795全套和23发布检查通过。独立FontTools/四页计划核对40文字行及108网格边界，74CLI/32PDF页/48同后端零差通过。表头RowSpan仍缺；250阶段的ccmp分解缺口已由251–253部分补齐，旧失败及未验边界保持。 [范围](../MULTI-ROW-HEADERS.md) · [证据](../verification/increment-250-multi-row-headers.json)

249显式简单整形新增有界ccmp前置阶段（GSUB1/4/extension7），保留原文簇并接入固定文字/段落/表格；4专项、1789全套及23发布检查通过。独立20HarfBuzz/FontTools字形度量、8OFD对象、87CLI/28PDF页/42同后端零差通过。249当时类型2分解尚拒绝，现已由251–253覆盖有界子集；附标/上下文/复杂整形仍拒绝，旧严格失败及未验范围保留。 [范围](../CCMP-SHAPING.md) · [证据](../verification/increment-249-ccmp-shaping.json)

248高层API/CLI创建与更新2–32段显式文字批注，独立位置、同样式，保留ID和透明页块；4专项、1785全套、23发布检查通过，独立60CLI/20PDF页/30同后端零差与FontTools字距核对通过。初始资源后缀分类探针错误已记录纠正；旧严格失败及未验边界不变。 [范围](../TEXT-CODE-EDITING.md) · [证据](../verification/increment-248-text-code-editing.json)

247补齐chunky GrayAlpha8 TIFF，明确非关联alpha，贯通中文OFD导入显示/PDF/SVG/旋转合并；4专项、1781全套和23发布检查通过。39libTIFF原始样本+独立公式一致，65CLI/8PDF页/12同后端零差；Pillow16异常+23直接RGBA严格差异保留，探针exit1。非完整TIFF、非全库视觉通过。 [范围](../TIFF-GRAY-ALPHA.md) · [证据](../verification/increment-247-gray-alpha-tiff.json)

246透明嵌套页块中的2–64笔路径批注，保留分支/空组/绘制顺序/隐藏笔画和全部ID，支持编辑转换合并。6专项、10旧分组、1777全套及23发布检查通过；独立75CLI/26PDF页/39同后端零差、8路径几何和99身份核对通过。仅透明组去除对照；244原6项默认失败、旧77PDF字节及其他旧失败未清除。 [能力与限制](../GROUPED-PATH-ANNOTATIONS.md) · [证据](../verification/increment-246-grouped-path-annotations.json)

245定位原生圆端帽/连接的14边采样相位差，新增显式四象限模式（CLI --round-strokes quadrants），13组原生零差；为保留137冻结画笔，默认6项失败不改。精确扫描逐轮廓缓冲保持原4MiB限制。7专项、1771全套及23发布检查通过；独立最小SVG4失败/2通过仅限定本机RSVG/Cairo，非全库视觉通过。 [原因和限制](../ROUND-STROKE-PHASE.md) · [证据](../verification/increment-245-round-stroke-phase.json)

最新244：[多路径批注](../MULTI-PATH-ANNOTATIONS.md)已接通读取与编辑，6项缩放/旋转严格视觉差异max2仍失败。应先核对变换后的控制点与CTM表示的采样/笔画路径，不能把额外已变换坐标控制通过替代原失败。下一步继续真实批注兼容或其他核心缺口，不扩称完整模块。

243已交付显式阅读轴重测替换，勿重复实现。默认自动替换仍原范围，保留字位是另一显式API；复杂整形、PDF输入与密码学等大块缺口仍需独立设计。 [范围](../READING-DIRECTION-REPLACEMENT.md)。

242已补无符号Gray16 TIFF，勿重复。输出是8位显示，RGB16/alpha/ICC/浮点/瓦片仍缺。Pillow公开转换的夹值模型及Java预测拒绝已在原输入上验证，不重复无新假设实验；下一项优先真实文档核心缺口。 [范围](../TIFF-GRAY16.md)。

241已实现有界同样式多TextCode外观，不要重复；高层多段编辑、混合样式/图文及复杂整形仍缺。保留新修复的冗余软遮罩回归和旧77字节失败；下一项优先真实文档核心缺口。 [范围](../MULTI-CODE-TEXT-ANNOTATIONS.md)。

240已实现有界包草稿直接子目录整树删除，勿重复；不自动修复OFD引用或清空独立XML缓存。下一项优先影响真实显示/转换的未完成能力。旧77 PDF字节失败未解决，不能改写参考；[当前范围](../DRAFT-DIRECTORY-REMOVAL.md)。

239已补RGB8 TIFF单个非预乘alpha，勿重复此子集。下一项优先真实文档核心模块；预乘/灰度透明、16位/ICC、任意TIFF及PDF输入/复杂字体等仍需独立设计。[范围](../TIFF-RGBA.md)。

238已补单host图片显式PreserveBinary蒙版保留，不重复该能力。后续优先其他真实文档核心缺口；软蒙版、Substitution编辑策略、模板/Composite内部目标及完整Java等价尚未实现。[范围](../MASKED-IMAGE-REPLACEMENT.md)。

237已实现表格纯文字/Content文字块显式ShapingScript，勿重复。下一项优先其他真实文档核心缺口；复杂脚本、rich跨span整形和任意表格等价仍需完整设计。[范围](../SHAPED-TABLES.md)。

236已补显式SplitOversizedContent图文块流跨页，不重复232纯文本入口；后续优先核查其他真实文档核心缺口。跨行组分页、复杂rich/table整形仍需完整设计，不能扩称本模式支持。[范围](../SPLIT-CONTENT-TABLES.md)。

235已接入PDF/SVG/native显式Substitution选图及编辑合并引用重映射，勿重复。下一项优先真实文档其他核心模块；图片批注的替代图、自动打印策略、完整复杂整形/签章/跨平台仍缺，不能扩大当前选图范围。[范围](../IMAGE-SUBSTITUTION.md)。

234已补PNG iCCP的相对色度RGB矩阵/TRC子集，勿重复。10例LittleCMS原零差失败已冻结，若继续诊断须有新假设，不改阈值。下一项优先复杂真实文档缺口；灰度/16位ICC和其他意图不支持，勿静默fallback。[范围](../PNG-ICC.md)。

233已实现单host图片ReplaceImage/edit-ofd replace-image，勿重复231共享声明替换或本接口。下一项核查真实文档核心缺口；显式ImageMask替换、模板/Composite内部目标、复杂绘制与完整Java等价仍需设计。[范围](../OBJECT-IMAGE-REPLACEMENT.md)。

232已补齐显式SplitOversizedText长文本行分页，不重复此入口。下一项重新审视影响实际文档的核心转换/容器/布局缺口；图片/Content跨页、任意RowSpan、复杂整形需要完整设计，不能扩大现有支持。[范围](../SPLIT-TEXT-TABLES.md)。

231已补齐共享Image资源显式替换及inspect-image-bindings/replace-images，不重复此入口。下一项继续核对真实文档的核心转换、布局或容器缺口；单对象替换、全部格式/复杂外观和完整Java模块仍未完成。[范围](../IMAGE-RESOURCE-REPLACEMENT.md)。

230已补齐显式AddShapedParagraph和layout-text --shape-simple，勿重复此入口。下一项优先其他重要转换/布局/容器缺口；复杂脚本、marks/BiDi、rich/table整形仍需要完整设计。 [实际范围](../SHAPED-PARAGRAPHS.md)。

229已实现缓存目录级原子刷新，不要重复该入口。下一项应重新审视真实文档的高价值转换/布局/容器缺口；完整Java文件系统容器和复杂整形仍未完成。 [范围](../DIRECTORY-XML-FLUSH.md)、[证据](../verification/increment-229-directory-flush.json)。

228已补齐现有注释外观的等比纸幅适配；不得重复实现。非精确Path/Highlight缩放、复杂外观和NoZoom/NoRotate仍拒绝。本轮冗余裁剪导致的新12项差异已修，旧226等失败不受此结论覆盖。下一轮应核查其他核心转换、布局或完整容器缺口。

227已完成静态SVG显式对象链接省略，OmitNavigation原本已有，不要重复实现这两个选项。下一轮应继续高价值未完成能力；任意动作/交互、PDF输入、复杂排版/整形及密码学仍有实质缺口。当前限定控制通过不推导全视觉或平台通过。

226已交付显式等比居中页面适配，下一轮不要重复实现；一般注释缩放、复杂布局/PDF输入及密码学仍需独立设计。RSVG145/max2证据已用独立纯SVG隔离，未有新假设不要重复同一实验。[范围](../PAGE-FIT.md)。

可以把下面这段直接发给有仓库文件和终端能力的AI。只有普通聊天而没有文件/终端权限时，请提供代码补丁和明确待执行命令；不能假装已经构建、提交或推送。Plus订阅本身不保证存在这些工具。

> 请继续此仓库的完整纯C#/.NET OFDRW移植。先读HANDOFF.md、AGENTS.md和docs/handoff，核实git状态、SDK及磁盘，保护现有修改，不重复建项目。根据实际源码和未完成清单选择一个影响真实文档的核心缺口，先复现，再实现和做独立验证。不要凭测试数/模块映射声称完成，不放宽失败阈值。保留NOT_VERIFIED、HTML/平台等未验边界，不绕过拒绝。完成检查后正常快进推送现有私仓main并fetch核对，不强推、不部署、不发包；推送失败保留本地提交并如实报告。不要累积重复全量恢复/测试副本。每轮更新交接当前状态和实际新失败。

## 首次接手的顺序

1. `git status --short`、`git log -1`、`git remote -v`。如有未知改动，先读差异；不要覆盖或清理。
2. 按SETUP配置禁证书生成，核对SDK10.0.403；先build和独立测试程序。记录缺工具/平台，不无理由改SDK版本或NuGet源。
3. 读取当前 [模块清单](../inventory/modules.json) 和 [源码行为映射](../inventory/migration-status.json)，用实际C#实现核实缺口。历史文档标题/批次编号不是现状。
4. 阅读相关功能文档和测试类，搜出真实拒绝/错误路径，写一个保留原输入和判定的最小复现。上游固定commit；不能凭Java类名想象语义。
5. 一次做一个完整闭环：实现、恶意/预算边界、中文文件的读写/显示/转换、涉及的编辑合并、独立原始像素/格式工具核验。不必每轮重建全部恢复体系。
6. 审查许可、异常语义、资源上限、不可见/源文字边界；区分功能通过、视觉失败、未验证和参考工具异常。独立工具不等于“另一个AI已审核”。
7. 提交、正常推送、fetch确认，更新交接；简报具体功能、测试/剩余失败、提交、净磁盘变化。

224已完成Canvas阅读/字形四向与字距入口，无需重复实现。下一轮应核实剩余复杂排版、转换输入或真实文档缺口，不把此定位能力当完整竖排整形。

225已接入简单整形GPOS单字形定位，原末字形/单字符遗漏有回归。下一轮不要重复增加相同微型控制，应审视整体布局、输入转换或真实文件缺口；复杂整形仍需要完整设计。

## 建议优先级（先确认用户真实文件，非已承诺实现）

1. **真实OFD拒绝/错显的根因**：从用户可合法提供的去敏样例或现有小型样例入手，优先高频字体/资源/作用域/转换缺口。没有样例时用固定上游和规范构造，不猜用户文档。
2. **字体/排版完整性**：复杂文字整形、跨span序列/通用字形选择、变量/彩色字体等是明确缺口，但依赖大；先界定一个完整可验的子问题或选择更高价值的编辑/包API。不要继续只堆极少见格式而忽略整体目标。
3. **默认视觉质量**：默认端帽边界、圆点线、文字裁剪和跨后端采样仍有失败。优先有新假设/独立控制的可修复产品错误；同一参考行为已定位时不要反复空跑。
4. **密码学和归档**：签章、加解密、GM及完整OFD-A是大块未完成工作，需要格式依据、许可审查、已知答案和互操作样例；不能以摘要或规则ID数替代。不得读取真实私钥/账户资料。
5. **平台和互操作验收**：在获准的实际Windows/macOS/厂商工具/HTML显示条件下单独完成。当前Actions权限拒绝不能绕过。现有CI用`10.0.x`而global.json精确锁10.0.403，后续可检查版本选择风险，但尚无实际CI失败证据，不先声称修好CI。

本次已完成RLE4/RLE8，Pillow五个奇数段异常有明确版本源码证据；legacy kern四个覆盖差异也已有限定证据。下一轮不需要重做相同隔离实验，除非出现新输入、产品回归或参考版本变化。

216已完成显式cmap14 UVS（GetGlyphId双参数/ShapeSimpleHorizontal/AddShapedText），SVG整TextCode单字形簇缺Delta的误拒绝已修复；216的8组独立对照保留，不为重复成功结果再开一轮。

217已补齐显式AddVariationParagraph及layout-text --unicode-variations，使用选中字形度量和不可拆簇换行。下一轮先核对真实文档及14模块缺口，避免只重复拓展相近字体探针；富文本/表格UVS随后由220显式接入；复杂整形及其他核心模块仍是候选，不把此有界功能扩称普通全自动整形。

218已补齐扫描件的完整多页TIFF显式导入（--expand-tiff-pages），覆盖现有解码、转换、旋转复制合并的闭环。下一轮优先核对其他高影响模块缺口或真实输入，不重复相同12页codec对照。页链不等于SubIFD/缩略图/BigTIFF/任意TIFF支持；仍无PDF输入转换、完整复杂字体和密码学签章。

219已完成显式附件ID命名空间合并及来源映射（Tool/merge-pages）。默认拒绝行为保持，附件载荷内部引用不重写；下一轮先核实其他高影响模块，避免反复扩展相同附件测试。通用图引用、同名书签、PDF输入转换、复杂整形及密码学仍需独立设计和验收。

220已补齐显式FlowSpan.UnicodeVariations富文本、表格及定位文本。避免重复相同cmap14探针；下一步核查其他真实文档核心缺口。复杂整形仍不能由此推导，完整Java模块未完成。独立控制位置复用与FontTools布局验收范围分别记录。

221已补齐显式书签命名空间合并及与附件命名空间组合，避免重复同样的冲突探针。下一步优先核对其他高影响未完成功能；普通merge-ofd/编辑器默认拒绝不变，任意业务引用和外部动作未实现。

222已补齐显式内存草稿活XML缓存与局部/整批刷新、原字节保留及冲突检测。下一轮核对其他核心缺口，不重复相同缓存探针；文件系统容器/父子目录身份和自动图修复仍未等价，raw XML改字号必须由调用方同步相关坐标。

223已完成显式多文档PDF书签命名空间。避免重复221合并/223导出的相同导航探针；后续优先真正未完成的字体/布局/转换基础能力或有新证据的实际错误。默认碰撞、缺页、签名及未知动作拒绝保持。
