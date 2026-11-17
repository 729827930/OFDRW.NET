# 当前能力与明确缺口

303实现`OfdDocumentSigning`（`CreateSignedSealV4`/`CreateSignedSealV5`/`Sign`/`Validate`）与CLI`create-ses-seal`/`sign-ofd`/`validate-ofd-signatures`（OFD文档签章与密码学验章容器，镜像上游`ofdrw-sign`的`OFDSigner`/`OFDValidator`/`GBT35275DSContainer`/`SESV4Container`/`SESV5Container`及验证对偶，组合已交付`Sm3ReferenceDigest`/`Sm2Signature`/`SignedDataSigner`/`SignedDataVerifier`/`SesStructure`/`SesStructureBuilder`/`X509Structure`/`OfdSignatureIndex`/`OfdSignatureDescription`与`OfdPackage`/`OfdPackageBuilder`）；8专项、全套2092/0、publish 27文件两构建一致、独立`acceptance_ofd_document_signing.py`（纯Python SM3/SM2/DER/`xml.etree`/`zipfile`双向互操作+OpenSSL 3.5.9 `req -x509 -sm3`自签证书与`pkeyutl -verify -rawin -digest sm3`独立验证.NET签章+篡改/`--skip-seal`/坏链探针，39检查全过）及5项关联回归（`signed_data_sign`/`signed_data_verify`/`ses_write`/`signature_diagnostics`/`signature_digest_chains`）及常规acceptance 23项通过；ofd-document-signing样例入库。[范围](../OFD-DOCUMENT-SIGNING.md) · [证据](../verification/increment-303-ofd-document-signing.json)

302验证提交`e773f80310ce841a17fb43a4000e06c2aef68556`；实现`OfdDocumentCrypto`（`Inspect`/`Encrypt`/`Decrypt`/`DecryptWithPassword`/`DecryptWithPrivateKey`）与CLI`inspect-encrypted-ofd`/`encrypt-ofd`/`decrypt-ofd`（crypto第五增量，`OFDEncryptor`/`OFDDecryptor`容器编排，组合289/298/299/300/301及`OfdPackage`/`OfdPackageBuilder`全部不变）；8专项、全套2084/0、publish 27文件两构建一致、独立`acceptance_ofd_document_crypto.py`（纯Python SM3/SM4-CBC/SM2/DER/`xml.etree`/`zipfile`双向互操作+OpenSSL 3.5.9 `pkeyutl -decrypt`解包`EncryptedWK`与`enc -sm4-cbc`密文核对+链式多层+每条目seed+~20拒绝探针，38检查全过）、5项关联回归（`fek_wrap`/`decrypt_seed`/`encryptions`/`entries_map`/`sm4`）及常规acceptance 23项通过；ofd-document-crypto样例入库。[范围](../OFD-DOCUMENT-CRYPTO.md) · [证据](../verification/increment-302-ofd-document-crypto.json)

301验证提交`a0512e12b60a416f0b02082198babde148069b0b`；10专项、全套2076/0、publish 27文件两构建一致（提交前强制清构建对27/27逐字节相同；**按风险比例规则**本增量纯新增、被组合OfdXml不变且不调用299/300代码，提交后仅git-show blob回读11/11匹配+快进推送，不做blanket清构建/acceptance复跑）、独立acceptance_ofd_entries_map.py（独立纯Python规范XML手工构建器从GM/T 0099-2020附录C.3元素结构与OfdXml序列化约定重算逐字节等于发布build-entries-map输出与提交样例single-entries-map.xml 207字节696c6951…/multi-entries-map.xml 440字节59ba920c…、xml.etree独立重解析提交样例、第二组UTF-8夹具id"op-éñ"逐字padded"  /Doc_0/Res/a&b.png  "路径不Trim非ASCII"/文档_0/资源/图片.png"引号/尖括号转义DecryptSeedLoc混合存在、空根夹具自闭合、乱序/外部前缀/padded非规范输入与pretty空白归一化RoundTripMatches=false且CanonicalSha256==目标、~28拒绝探针{坏XML/坏spec/超预算/错argc}，41项全过=13正向+28拒绝）、被组合OfdXml消费者与全部既有gm/crypto专项在全套同跑零回归（纯新增不调用299/300代码故未blanket复跑其它gm/crypto acceptance）及常规acceptance 23项通过；ofd-entries-map样例入库。 [范围](../OFD-ENTRIES-MAP.md) · [证据](../verification/increment-301-ofd-entries-map.json) · [追加记录](../verification/increment-301-completion.json)

300验证提交`10d5f9ff071d56ffa7bc580ec349d001b3af896c`；10专项、全套2066/0、publish 27文件两构建一致（提交前强制清构建对27/27逐字节相同；**按风险比例规则**本增量纯新增、被组合OfdXml不变且不调用299代码，提交后仅git-show blob回读11/11匹配+快进推送，不做blanket清构建/acceptance复跑）、独立acceptance_ofd_encryptions.py（独立纯Python规范XML手工构建器从GM/T 0099-2020附录C.3元素结构与OfdXml序列化约定重算逐字节等于发布build-encryptions输出与提交样例single-encryptions.xml 430字节e0caf764…/chained-encryptions.xml 1026字节4a04a886…MaxId 2、xml.etree独立重解析提交样例、第二组UTF-8夹具"提供者-éñ"缺Company/Version/ProtocolVer/EncryptDate空Parameters参数名字=值-éñ/空flag/padded"  trim-me  "→"trim-me"数字ID 42/7验MaxId 42不同8字节ExtendData、乱序/外部前缀/padded非规范输入与pretty空白归一化RoundTripMatches=false且CanonicalSha256==目标、空Encryptions根自闭合、~24拒绝探针{坏XML/坏spec/坏hex/超预算/错argc}，42项全过=9正向+33拒绝）、被组合OfdXml消费者与全部既有gm/crypto专项在全套同跑零回归（纯新增不调用299代码故未blanket复跑其它gm/crypto acceptance）及常规acceptance 23项通过；ofd-encryptions样例入库。 [范围](../OFD-ENCRYPTIONS.md) · [证据](../verification/increment-300-ofd-encryptions.json) · [追加记录](../verification/increment-300-completion.json)

299验证提交`f197de0b4922a11d9ceffadede4423e771222705`；10专项、全套2056/0、publish 27文件两构建一致（提交前强制清构建对27/27逐字节相同；**按风险比例规则**本增量纯新增、被组合OfdXml与298 FEK载体不变，提交后仅git-show blob回读11/11匹配+快进推送，不做blanket清构建/acceptance复跑）、独立acceptance_ofd_decrypt_seed.py（独立纯Python规范XML手工构建器从GM/T 0099-2020附录C.2元素结构与OfdXml序列化约定重算逐字节等于发布build-decrypt-seed输出与提交样例password-seed.dat 353字节dc8f7192…/cert-seed.dat 633字节58145181…、xml.etree独立重解析提交样例、第二组多用户UTF-8夹具"用户-éñ"缺IV/UserType参数名字=值-éñ/空flag/padded"  trim-me  "→"trim-me"、第二组证书夹具dave/User、乱序/外部前缀/padded非规范输入归一化RoundTripMatches=false且CanonicalSha256==目标、空ExtendParams自闭合、~27拒绝探针{坏XML/坏spec/坏hex/超预算/错argc}，38项全过=11正向+27拒绝）、**定向**被组合298 FEK原语专项在全套同跑零回归及其acceptance_ofd_fek_wrap.py对299发布复跑39/39（16正+23拒绝含OpenSSL 3.5.9双向SM2/SM3互操作）及常规acceptance 23项通过；ofd-decrypt-seed样例入库。 [范围](../OFD-DECRYPT-SEED.md) · [证据](../verification/increment-299-ofd-decrypt-seed.json) · [追加记录](../verification/increment-299-completion.json)

298验证提交`0e671438e51b45dc21473474151017f5541e7dab`；10专项、全套2046/0、publish 27文件两构建一致（提交前强制清构建对27/27逐字节相同；**按风险比例规则**本增量纯新增、四个被组合原语不变，提交后仅git-show blob回读9/9匹配+快进推送，不做blanket清构建/acceptance复跑）、独立acceptance_ofd_fek_wrap.py（独立Python SM3+SM4-CBC/PKCS#7+SM2+GB/T 32918.3 KDF+GB/T 35276 SM2Cipher DER从规范重算逐字段等于发布CLI JSON、第二组独立口令(UTF-8"second-口令-pw-éñ")/证书夹具、随机nonce证书包装独立解密、UTF-8口令KDF循环、OpenSSL 3.5.9双向SM2/SM3互操作{opensslDecryptsCliFekWrap/cliUnwrapsOpensslFekWrap/opensslSm3Match全真}、空口令/空用户名/坏FEK/IV长度/离曲线公钥/空证书/坏k/错误口令/篡改WK/畸形DER/错模式/坏hex/超尺寸~23拒绝探针，39项全过=16正向+23拒绝）、被组合SM4/SM2Cipher/SM2加密/SM3专项在全套同跑零回归及常规acceptance 23项通过；ofd-fek-wrap样例入库。 [范围](../OFD-FEK-WRAP.md) · [证据](../verification/increment-298-ofd-fek-wrap.json) · [追加记录](../verification/increment-298-completion.json)

297验证提交`62f618fa3d6a56d2e68820c6d49dccd56be96627`；9专项、全套2036/0、publish 27文件两构建一致（提交前强制清构建对27/27逐字节相同；**按风险比例规则**本增量纯新增，提交后仅git-show blob回读13/13匹配+快进推送，不做blanket清构建/acceptance复跑）、独立acceptance_ses_write.py（独立Python SES v4/v5 DER编码/行走从规范重算、四个已提交只读KAT样例Build(Parse(sample))逐字节相等且发布build-ses CLI输出等于独立Python重算+~12报告字段、inspect-ses回读、4可选分支夹具{v4-digest-ext/v5-nostamp-digest-ext/v4-minimal/v5-minimal}独立重算往返、提交构建样例复核绝对路径、OpenSSL 3.5.9 asn1parse对8 built/variation良构核验全真、v1印章/v1签章/截断/尾随字节/空输入/超尺寸/错argc/输出已存在8拒绝探针，164项全过=156正向+8拒绝）、**定向**SES v1/v4/v5只读(4/6/8)+signed_data_builder(DerWriter消费者,64/64确定性sha dbec5b7e)四回归及常规acceptance 23项通过；ses-write样例入库。 [范围](../SES-WRITER.md) · [证据](../verification/increment-297-ses-write.json) · [追加记录](../verification/increment-297-completion.json)

296验证提交`bf0d18bdb7179669dd854a8309fdd049fda97f1a`；8专项、全套2027/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId d54e9b5→bf0d18b不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_signed_data_sign.py（独立Python SM3+SM2+DER从规范重算构建GM SignedData{attached=SM3(original)、encryptedDigest=真实SM2-with-SM3签名}、发布sign-signed-data --k CLI逐字节复现+~21报告字段、verify-signed-data接受Result=true、Python独立验主夹具、Base64摘要兼容变体、随机nonce自验、提交样例复核绝对路径、OpenSSL 3.5.9双向SM2互操作{方向A C#固定k签名经privkey_pem被OpenSSL验、方向B OpenSSL keygen私钥喂C#签名器OpenSSL验C#签名+C#验证容器接受+asn1parse良构，opensslSm3Match/csharpFixedKByteMatch/opensslVerifiesCsharpFixedKSignature/pythonVerifiesCsharpSignature/opensslKeygenPythonDerivationMatch/csharpOpensslKeySelfVerified/opensslVerifiesCsharpOpensslKeySignature/cliVerifiesCsharpOpensslKeyEnvelope/producedDerWellFormed全真}、短私钥/零标量/非法私钥hex/零nonce/nonce=n/短nonce/超尺寸原文/畸形证书/空证书/密钥证书不匹配/错argc/输出已存在12拒绝探针，72项全过=60正向+12拒绝）、SignedData只读与SignedData写入与SignedData验证与X509与SM2Cipher与SM2加密与SM2签名与SM4与SES v1/v4/v5共11项gm回归及常规acceptance 23项通过；signed-data-sign样例入库。 [范围](../SIGNED-DATA-SIGN.md) · [证据](../verification/increment-296-signeddata-sign.json) · [追加记录](../verification/increment-296-completion.json)

295验证提交`db31c4ff6e3a86707a3ccbc265a425aa45493cd0`；11专项、全套2019/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId 563621b→db31c4f不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_signed_data_verify.py（独立Python SM3+SM2+DER从规范重算构建GM SignedData{attached=SM3(original)、encryptedDigest=真实SM2-with-SM3签名}、发布CLI接受Result=true+~18报告字段、Python独立验主夹具、Base64摘要兼容变体、双签名者容器、提交样例复核、OpenSSL 3.5.9 SM2密钥/证书/签名互操作{opensslSm3Match/pythonVerifiesOpensslSignature/opensslVerifiesOwnSignature/cliVerifiesOpensslFixture/interopDerWellFormed全真}、错原文/篡改签名/坏签名/缺证书/认证属性/detached/非GM/非SM2/非SM3/非SM2证书/超尺寸/空signedValue/错argc 13拒绝探针，61项全过=48正向+13拒绝）、SignedData只读与SignedData写入与X509与SM2Cipher与SM2加密与SM2签名与SM4与SES v1/v4/v5共10项gm回归及常规acceptance 23项通过；signed-data-verify样例入库。 [范围](../SIGNED-DATA-VERIFY.md) · [证据](../verification/increment-295-signeddata-verify.json) · [追加记录](../verification/increment-295-completion.json)

294验证提交`d5b27a386ae430c7ec430380d753e7e9443e8961`；7专项、全套2009/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId 4ae4beb→d5b27a3不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_signed_data_builder.py（按规范独立Python DER编码/行走+GB/T 35275构建器逐字段全等、CLI输出须等于独立Python构建且逐字节等于293 KAT 482字节DER、inspect-signed-data重解析9字段组、提交样例复核、多签名者952字节fixture回解析2签名者3证书0CRL无属性、OpenSSL 3.5.9 asn1parse对built/multi/内嵌证书良构核验、空plaintext/空signature/空证书/坏证书/截断证书/超plaintext/错argc/输出已存在8拒绝探针，64项全过=56正向+8拒绝，报告sha提交前后相同因构建器确定性）、SignedData只读与X509与SM2Cipher与SM2加密与SM2签名与SM4与SES v1/v4/v5共9项gm回归及常规acceptance 23项通过；signed-data-builder样例入库。 [范围](../SIGNED-DATA-BUILDER.md) · [证据](../verification/increment-294-signeddata-builder.json) · [追加记录](../verification/increment-294-completion.json)

293验证提交`85ee40caacc227a4101b0c6f5ee1a4a4ba3f73b1`；8专项、全套2002/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId fe577cc→85ee40c不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_signed_data.py（按规范独立Python DER编码/行走逐字段全等、KAT 482字节DER、第二独立780字节双签名者+属性+CRL fixture、OpenSSL 3.5.9真实CMS互操作附着PKCS#7 SignedData逐字段等于Python+asn1parse独立行走、空/截断/尾随/错OID/坏version/缺signerInfos/非SET/超限/不定长11拒绝探针，51项全过）、X509与SM2Cipher与SM2加密与SM2签名与SM4与SES v1/v4/v5回归及常规acceptance 23项通过；signed-data样例入库。 [范围](../SIGNED-DATA-STRUCTURE.md) · [证据](../verification/increment-293-signeddata.json) · [追加记录](../verification/increment-293-completion.json)

301新增OFD entriesmap.dat明密文映射表XML结构层（crypto第四增量；GM/T 0099-2020附录C.3图C.3镜像上游ofdrw-core org.ofdrw.core.crypto.encryt EncryptEntries/EncryptEntry，OfdEntriesMap.Parse/ToXml是300 Encryptions.xml解密入口描述符EncryptInfo.EntriesMapLoc所引用文件的结构读写对偶（300读路径引用、301读写被引用明密文映射表内容）；Parse经Ofdrw.Core.OfdXml有界加载（禁DTD/无resolver/深度≤256/字符≤MaxXmlCharacters）要求根EncryptEntries+必选非空ID（应与解密入口EncryptInfo ID一致）+零或多个EncryptEntry≤MaxEntries（空EncryptEntries根允许镜像上游addEncryptEntry前）+每EncryptEntry必选非空Path（加密前包内文件绝对路径）/EPath（加密后密文绝对路径）/可选DecryptSeedLoc（此项密文独有密钥数据文件路径缺省时用所属加密操作通用密钥数据）仅属性无子元素，ToXml校验后规范化序列化（紧凑UTF-8无BOM/双引号声明/ofd前缀/根属性ID后xmlns:ofd/EncryptEntry[]各带Path/EPath属性后DecryptSeedLoc?/空元素自闭合/无尾换行）使ToXml(Parse(canonical))逐字节相等且非规范归一化；属性值逐字携带永不Trim忠实上游setID/setPathA/setEPath/setDecryptSeedLoc的addAttribute无trim，无MaxId投影（上游EncryptEntries无maxID区别于300 Encryptions.maxID）；记录EntriesMapRecord/EntriesMapEntry，EntriesMapLimits(MaxEntries4096/MaxTextChars4096/MaxXmlCharacters4MiB)每超限显式拒绝非法范围ArgumentOutOfRange；ID/Path/EPath/DecryptSeedLoc为不透明容器引用本层不做密码学/不解析任何路径/不解包FEK（委托298）/不解析证书/不提取公钥/不校验密钥对应；DecryptSeedLoc null=缺省属性vs非null=属性存在；比上游更严ID/Path/EPath必选非空、DecryptSeedLoc存在时非空（上游接受空）、属性白名单+混合文本/重复拒绝、节点计数上限+XmlConvert.VerifyXmlChars、显式预算；CLI inspect-entries-map/build-entries-map发Kind=EntriesMap/EntriesMapBuild（CryptographicStatus=STRUCTURE_ONLY显式Scope）build仅ToXml(Parse(canonical))==canonical时exit0；头号独立交叉核对独立纯Python规范XML手工构建器（从附录C.3元素结构与OfdXml约定重算非从C#）逐字节重建两KAT映射表等于发布CLI与提交样例（single-entries-map.xml 207字节696c6951…/multi-entries-map.xml 440字节59ba920c…）+xml.etree重解析+第二组UTF-8/逐字属性/空根夹具+乱序与pretty空白归一化+~28拒绝探针；仅entriesmap.dat明密文映射表XML结构读写非OFD文档加密容器OFDEncryptor/OFDDecryptor编排/包集成/内容SM4-CBC加解密/完整性保护/密钥管理、非DecryptSeedLoc/Path/EPath路径解析、非FEK解包（委托298）、非证书/密钥解析或信任、非SM2密钥交换、非PEM私钥加载，不做密码学，不读真实私钥/证书/OFD文档；只用合成映射表元数据（虚构路径/ID非真实密钥/证书/OFD文档））。 [边界](../OFD-ENTRIES-MAP.md)
300新增OFD Encryptions.xml解密入口描述符XML结构层（crypto第三增量；GM/T 0099-2020附录C.3图C.2/表C.2镜像上游ofdrw-core org.ofdrw.core.crypto.encryt Encryptions/CT_EncryptInfo/Provider（Provider覆写签名Provider的ProviderName属性为Name）与org.ofdrw.core.signatures.sig Parameters/Parameter，OfdEncryptions.Parse/ToXml/MaxId是Encryptions.xml解密入口描述符的结构读写；Parse经Ofdrw.Core.OfdXml有界加载（禁DTD/无resolver/深度≤256/字符≤MaxXmlCharacters）要求根Encryptions+零或多个EncryptInfo≤MaxEncryptInfos（空Encryptions根允许镜像上游addEncryptInfo前）+每EncryptInfo必选非空ID/可选Relative/恰好一个Provider/必选EncryptScope/可选Parameters/可选EncryptDate/必选DecryptSeedLoc/EntriesMapLoc，ToXml校验后规范化序列化（紧凑UTF-8无BOM/双引号声明/ofd前缀/根xmlns:ofd/EncryptInfo[]；EncryptInfo属性ID,Relative?后子Provider/EncryptScope/Parameters?/EncryptDate?/DecryptSeedLoc/EntriesMapLoc；Provider属性Name/Company?/Version?/ProtocolVer?后可选ExtendData子；Parameters子Parameter[]带Name/Type?属性后Trim文本Value空/缺省自闭合；空元素自闭合/无尾换行）使ToXml(Parse(canonical))逐字节相等且非规范归一化，MaxId镜像上游Encryptions.maxID（最大数字ID否则0忽略非数字/溢出如吞NumberFormatException）；记录EncryptionsRecord/EncryptionsInfo/EncryptionsProvider/EncryptionsParameter，EncryptionsLimits(MaxEncryptInfos256/MaxParameters256/MaxExtendDataBytes1MiB/MaxTextChars4096/MaxXmlCharacters4MiB)每超限显式拒绝非法范围ArgumentOutOfRange；DecryptSeedLoc/EntriesMapLoc/ID为不透明容器引用（指向299 decryptseed.dat/301 entriesmap.dat）本层不解析任何路径/不解包FEK（委托298）/不解析证书/不提取公钥/不校验密钥对应，Provider/Parameters/ExtendData为不透明扩展元数据；Parameters null=缺省元素vs非null(空)=存在自闭合元素；比上游更严ID/EncryptScope/DecryptSeedLoc/EntriesMapLoc/Provider.Name必选非空、恰好一个Provider、EncryptDate存在时严格yyyy-MM-dd'T'HH:mm:ss（往返格式相等拒时区/单位数月日/非法）、ExtendData存在时1..MaxExtendDataBytes（严于上游byte[0]）、可选属性存在时非空、规范Base64（无空白重编码==原字节）、元素/属性白名单+混合文本/重复拒绝、节点计数上限+XmlConvert.VerifyXmlChars、显式预算；CLI inspect-encryptions/build-encryptions发Kind=Encryptions/EncryptionsBuild（CryptographicStatus=STRUCTURE_ONLY显式Scope）build仅ToXml(Parse(canonical))==canonical时exit0；头号独立交叉核对独立纯Python规范XML手工构建器（从附录C.3元素结构与OfdXml约定重算非从C#）逐字节重建两KAT描述符等于发布CLI与提交样例（single-encryptions.xml 430字节e0caf764…/chained-encryptions.xml 1026字节4a04a886…MaxId 2）+xml.etree重解析+第二组UTF-8/缺字段/空Parameters/padded Trim/MaxId 42夹具+乱序与pretty空白归一化+~24拒绝探针；仅Encryptions.xml解密入口描述符XML结构读写非OFD文档加密容器OFDEncryptor/OFDDecryptor编排/entriesmap.dat(EncryptEntries/EncryptEntry)内容与读写/包集成/内容SM4-CBC加解密/完整性保护/密钥管理、非DecryptSeedLoc/EntriesMapLoc路径解析、非FEK解包（委托298）、非Provider/ExtendData证书/密钥解析或信任、非SM2密钥交换、非PEM私钥加载，不做密码学，不读真实私钥/证书/OFD文档；只用合成描述符元数据（Provider/Parameters/ExtendData虚构、ExtendData合成不透明blob非真实密钥/证书））。 [边界](../OFD-ENCRYPTIONS.md)
299新增OFD decryptseed.dat密钥描述XML结构层（crypto第二增量；GM/T 0099-2020附录C.2图C.1镜像上游ofdrw-core org.ofdrw.core.crypto.encryt DecyptSeed/UserInfo/ExtendParams/Parameter（DecyptSeed拼写保留），OfdDecryptSeed.Parse/ToXml/FromFekUsers/ToFekUsers是298 FEK密码原语的结构载体对偶；Parse经Ofdrw.Core.OfdXml有界加载（禁DTD/无resolver/深度≤256/字符≤MaxXmlCharacters）要求根DecyptSeed+必选非空ID+必选EncryptCaseId∈{1.1.1,1.1.2}+一或多个UserInfo≤MaxUserInfos+恰好一个ExtendParams≤MaxParameters个Parameter，ToXml校验后规范化序列化（紧凑UTF-8无BOM/双引号声明/ofd前缀/根属性ID,EncryptCaseId后xmlns:ofd/UserInfo[]后ExtendParams/UserInfo子IVValue?/EncryptedWK/UserCert?/Parameter Name属性后Trim文本Value/空元素自闭合/无尾换行）使ToXml(Parse(canonical))逐字节相等且非规范归一化，FromFekUsers/ToFekUsers在记录与298 OfdFekUserInfo内存载体间桥接（同一EncryptCaseId、ToFekUsers缺IV补new byte[16]镜像上游getIVValue()）交由不变的298 OfdFekProtection.PasswordUnwrap/CertUnwrap解包FEK；记录DecryptSeedRecord/DecryptSeedUserInfo/DecryptSeedParameter，DecryptSeedLimits(MaxUserInfos256/MaxParameters256/MaxEncryptedWkBytes1MiB/MaxCertificateBytes1MiB/MaxTextChars4096/MaxXmlCharacters4MiB)每超限显式拒绝非法范围ArgumentOutOfRange；EncryptedWK/IVValue/UserCert为不透明Base64字节本层不做密码学/不解包FEK（委托298）/不解析证书/不提取公钥/不校验密钥对应；比上游更严读取校验EncryptCaseId（上游仅读）、恰好一个ExtendParams（上游缺省自动创建）、ID非空、EncryptedWK必选、IVValue存在时恰好16字节、1.1.2必选UserCert/1.1.1拒绝、UserType∈{Owner,User}、规范Base64（无空白重编码==原字节）、元素/属性白名单+混合文本/重复拒绝、节点计数上限+XmlConvert.VerifyXmlChars、显式预算，UserType原样携带缺省null（298载体/上游getUserType默认User）；CLI inspect-decrypt-seed/build-decrypt-seed发Kind=DecryptSeed/DecryptSeedBuild（CryptographicStatus=STRUCTURE_ONLY显式Scope）build仅ToXml(Parse(canonical))==canonical时exit0；头号独立交叉核对独立纯Python规范XML手工构建器（从附录C.2元素结构与OfdXml约定重算非从C#）用298 FEK不透明载体常量逐字节重建两KAT种子等于发布CLI与提交样例（password-seed.dat 353字节dc8f7192…/cert-seed.dat 633字节58145181…）+xml.etree重解析+第二组多用户UTF-8/证书夹具+乱序归一化+~27拒绝探针；仅decryptseed.dat密钥描述XML结构读写非OFD文档加密容器OFDEncryptor/OFDDecryptor/EncryptInfo/Encryptions/entriesmap.dat XML结构与读写/包集成/内容SM4-CBC加解密编排/完整性保护/密钥管理、非userCert X.509解析/公钥匹配/信任、非SM2密钥交换、非PEM私钥加载、非带信任真实文档加解密，不做密码学，不读真实私钥/证书/OFD文档；只用合成载体（EncryptedWK/IV/UserCert复用298 FEK已知答案常量、userCert合成不透明占位非真实证书））。 [边界](../OFD-DECRYPT-SEED.md)
298新增OFD文件加密密钥（FEK）包装/解包密码原语（crypto首增量；GM/T 0099-2020附录C/GB/T 32918.3-2016 5.4.3 KDF镜像上游ofdrw-crypto UserPasswordEncryptor/Decryptor与UserCertEncryptor/Decryptor(ProtectionCaseID 1.1.1/1.1.2)，OfdFekProtection.DeriveKek/PasswordWrap/PasswordUnwrap/CertWrap/CertWrapWithFixedK/CertUnwrap原样组合已交付托管Sm3ReferenceDigest(GB/T 32905)+Sm4BlockCipher(GB/T 32907 CBC/PKCS#7)+Sm2Encryption(GB/T 32918.4裸C1C3C2)+Sm2CipherStructure(GB/T 35276-2017 7.2 DER)四原语全部不变；口令(1.1.1)KEK=SM3-KDF(password_UTF8,16)=SM3(password_UTF8‖0x00000001)[0..16]、EncryptedWK=SM4-CBC-PKCS7(KEK,IV,FEK[16])→32字节，证书(1.1.2)EncryptedWK=SM2Cipher DER(SM2-encrypt(publicKey,FEK[16]))只加密16字节FEK，两模式IV明文携带；OfdFekUserInfo是上游UserInfo元素字段内存载体非XML、UserType原样携带缺省null、口令UserCert=null证书不透明DER，FekUnwrapResult校验Fek/IV各16字节并克隆镜像DecryptResult，OfdFekLimits每超限显式拒绝；userCert不透明不解析/不提取公钥/不校验publicKey对应(调用方责任，比上游读certificate.getPublicKey()更严分离)；口令错误/损坏PKCS#7失败→InvalidDataException、证书畸形DER→cannot parse、错误密钥/篡改C3→key mismatch；比上游更严口令非空≤预算/userName两模式非空/FEK/IV各16字节/userCert非空≤预算/公钥65字节0x04在曲线/私钥32字节∈[1,n-2]/固定k∈[1,n-1]/解包校验案例号IV EncryptedWK预算/预算范围否则ArgumentOutOfRange，CertWrapWithFixedK仅KAT；头号三重独立交叉核对独立Python SM3+SM4+SM2+KDF+SM2Cipher DER从规范重算逐字段等于CLI+OpenSSL 3.5.9双向SM2/SM3互操作(证书EncryptedWK被OpenSSL解出FEK、OpenSSL加密FEK被CLI解包、SM3一致)+第二组口令/证书夹具+随机nonce独立解密+UTF-8 KDF循环+~23拒绝探针；仅FEK包装/解包密码原语非OFD文档加密容器OFDEncryptor/OFDDecryptor/EncryptInfo/DecyptSeed/UserInfo XML/decryptseed.dat/包集成/内容SM4-CBC/完整性保护/密钥管理、非userCert X.509解析/公钥匹配/信任、非SM2密钥交换、非PEM私钥加载，不读真实私钥/证书/OFD文档；只用合成fixture(证书密钥对/nonce复用GB/T 32918.4公开示例、userCert合成不透明占位非真实证书)）。 [边界](../OFD-FEK-WRAP.md)
297新增SES v4/v5电子印章/签章结构写入路径（gm第十三增量；GB/T 38540-2020/GM/T 0031-2025 SESeal/SES_SealInfo/TBS_Sign/SES_Signature.toASN1Primitive镜像上游286/287只读解析的结构对偶，SesStructureBuilder.BuildSealV4/BuildSignatureV4/BuildSealV5/BuildSignatureV5(record,limits?)把完整读模型记录重组为DER，组合既有DerWriter（**纯增量**新增BitString/Boolean/Ia5String/Utf8String/PrintableString/GeneralizedTime六发射器，既有Integer/OctetString/Sequence/Set/Oid/ExplicitTag/ImplicitSet/Tlv/LengthBytes不变）；v4 SESeal=SEQUENCE{SealInfo,OCTET STRING(cert),OID(signAlgID),BIT STRING(signedValue)}四元素无印章timeStamp、v5加可选[0]EXPLICIT BIT STRING(timeStamp)、SES_Signature=SEQUENCE{TBS_Sign,OCTET STRING(cert),OID(signatureAlgID),BIT STRING(signatureValue),可选[0]EXPLICIT timeStamp}、TBS_Sign=SEQUENCE{version(4/5),SESeal,GeneralizedTime(timeInfo),BIT STRING(dataHash),IA5String(propertyInfo),可选[0]EXPLICIT extDatas}、SealInfo=SEQUENCE{Header(id IA5"ES"),IA5String(esId),Property,Picture,可选**plain SEQUENCE** extDatas}、Property=SEQUENCE{type,UTF8String(name),certListType,CertList,GeneralizedTime×3}、Picture=SEQUENCE{IA5String(type),OCTET STRING(data),width,height}、ExtData恒3元素{OID,BOOLEAN critical,OCTET STRING value}；两处文档化归一化空Extensions→省略、2元素critical缺省ExtData→3元素（提交样例critical=TRUE且无SealInfo extDatas故Build(Parse)逐字节相等不触及边缘）；纯结构装配不做密码学，picture/certList/dataHash/签名/timeStamp不透明verbatim，不签名/验签/哈希/加密/证书链信任CRL OCSP/解密/读私钥，CryptographicStatus恒NOT_VERIFIED；比上游更严header id必"ES"/version匹配/certListType必1或2/整数非负/GeneralizedTime字段范围/IA5 ASCII-only/UTF8严格/Printable受限集/signAlgID裸OID/每字节预算显式拒绝；v1写入不在范围（只读模型有损SesProperty仅存CertListCount）→NotSupportedException；头号三重独立交叉核对四个已提交只读KAT样例Build(Parse)逐字节相等+独立Python按规范重算同样字节+发布build-ses CLI复现+inspect-ses回读+OpenSSL 3.5.9 asn1parse 8良构、4变体、8拒绝探针；仅SES v4/v5结构写入非v1写入/密码学SM2签名验签SM3SM4/完整OFD文档签名流程SignedValue/SignedInfo XML读写/印章外观/签名包写入/证书链信任评估/OFD文档加解密容器FEK/IV/KDF/SM2-wrap/EncryptInfo/DecyptSeed/SM2密钥交换/带信任真实印章验签，不读真实私钥/证书/SignedValue/OFD文档；只用合成fixture，DER不声称与任何已发布GB/T 38540标准印章逐字节相等）。 [边界](../SES-WRITER.md)
296新增GB/T 35275 SignedData签名生产容器（gm第十二增量；GB/T 35275-2017/GM/T 0099-2020 7.2.2镜像上游GBT35275DSContainer.sign，295验证容器生产侧对偶，SignedDataSigner.Sign/SignWithFixedK(original,privateKey,certificateDer,[k,]enableFileHashBase64=false,limits?)组合托管Sm3ReferenceDigest（GB/T 32905 SM3）+290 Sm2Signature.Sign/SignWithFixedK+DerWriter raw→DER桥接+294 SignedDataBuilder.Build；digest=SM3(未预哈希原文)、attached=enableFileHashBase64?Base64文本(digest):digest、raw=Sign/SignWithFixedK(privateKey,attached,DefaultUserId="1234567812345678")、signatureDer=DerWriter.Sequence(Integer(r),Integer(s))各32字节最小非负、envelope=Build(attached,signatureDer,certificateDer)；签名消息是attached内容本身VERBATIM（上游signatureFnc.update(plaintext)），raw→DER桥接与295 TryParseSignature归一化互逆；证书原样嵌入仅按issuer+serial定位，不做链/信任锚/CRL/OCSP/有效期/证书签名校验、不校验证书公钥与私钥匹配（忠实上游信任调用方，不匹配对结构良构但验证器Result=false/CLI Verified=false exit1诚实报告）；仅合成私钥签名生产CertificateTrustStatus恒NOT_VERIFIED，不读真实私钥/证书/SignedValue/OFD包、不解密/执行/联网；比上游更严固定GM OID/version1/content恒附着/单签名者/无CRL无属性/每字节预算显式拒绝；头号三重独立交叉核对独立Python SM3+SM2+DER构建真实SM2-with-SM3签名夹具发布sign-signed-data --k CLI逐字节复现+verify-signed-data接受Result=true+Python独立验+OpenSSL 3.5.9双向互操作（方向A C#固定k经privkey_pem被OpenSSL pkeyutl验、方向B OpenSSL keygen私钥标量喂C#签名器OpenSSL验C#签名+C#验证容器接受+asn1parse良构）、Base64变体+随机nonce自验+12拒绝探针；非完整OFD文档签名流程SignedValue/SignedInfo XML读写/印章外观/签名包写入、非证书链信任评估、非OFD文档加密容器FEK/IV/KDF/SM2-wrap/EncryptInfo/DecyptSeed、非SM2密钥交换、非PEM/私钥文件加载；只用合成fixture（GB/T 32918.5 A.2公开示例私钥标量非真实密钥）与瞬态OpenSSL密钥不入库）。 [边界](../SIGNED-DATA-SIGN.md)
295新增GB/T 35275 SignedData验证容器（gm第十一增量；GB/T 35275-2017/GM/T 0099-2020 7.2.2镜像上游GBT35275Validate.validate主约定，SignedDataVerifier.Verify(tbsContent,signedValue,limits?)组合293只读SignedDataStructure解析+托管Sm3ReferenceDigest（GB/T 32905 SM3）+290 Sm2Signature.Verify+288 X509Structure.ParseCertificate；digestAct=SM3(未预哈希原文)、attached=eContent、rawMatch或base64Match（Base64解码仅核对摘要不作验证消息）否则Err("待签名原文不符")；证书按规范issuer DN+serial原始字节定位（无链）缺失→Err("没有找到匹配的证书无法验证签名")；SPKI须id-ecPublicKey或sm2且公钥65字节0x04‖X‖Y，encryptedDigest解析DER SEQUENCE{r,s}归一化裸64字节r‖s，valid=Sm2Signature.Verify(pub,attached VERBATIM,rawSig,DefaultUserId="1234567812345678")无效→Err("签名值不一致")；处理所有签名者首个失败Hit胜出；仅签名/摘要一致性验证CertificateTrustStatus恒NOT_VERIFIED，不做证书链/信任/CRL/OCSP/有效期、不读私钥/解密/执行/联网、不读真实SignedValue证书私钥或真实OFD文档；比上游更严要求GM signedData OID/attached/sm3+sm2Sign/非压缩SM2公钥/无认证属性（PKCS#9/detached变体拒绝）；Sm3ReferenceDigest internal→public实现体不变真实KAT原语，SM4/SM2签名/SM2加密零回归；头号三重独立交叉核对独立Python SM3+SM2+DER构建真实签名夹具发布CLI接受+Python独立验+新生成OpenSSL 3.5.9 SM2密钥/证书/签名也被C#接受、Base64变体+双签名者接受、13拒绝探针；非OFD文档签名容器GBT35275DSContainer/SignedValue读写/证书链信任/签名生成/加解密容器/SM2密钥交换/带信任真实文档验签，不读真实私钥/证书；只用合成fixture与瞬态OpenSSL密钥不入库）。 [边界](../SIGNED-DATA-VERIFY.md)
294新增GB/T 35275 SignedData写入路径（gm第十增量；GB/T 35275-2017 8.1 SignedData结构装配，镜像上游SignedDataBuilder.signedData/sm2Signer并包进ContentInfo信封与293只读SignedDataStructure.Parse布局一致；单签名者Build(plaintext,signature,cert,limits?)与多签名者Build(plaintext,IReadOnlyList<CertSig>,extraCertificates?,limits?)返回完整信封DER；固定GM OID sm3/sm2Sign/data/signedData、version1、content恒附着[0]EXPLICIT OCTET STRING、certificates[0]IMPLICIT SET签名者证书在前额外证书追加、每签名者一个SignerInfo绝不为额外证书生成、无CRL无属性；issuer Name与serialNumber TLV经新增内部X509Structure.IssuerAndSerialTlv从证书原样拷贝逐字节；SET按插入序匹配BC DERSet非规范排序器；DerWriter扩展Set/Oid/ExplicitTag/ImplicitSet；纯结构装配层不做密码学，plaintext/signature/证书不透明原样拷贝，不签名/验签/哈希/加密/证书链信任CRL OCSP/解密/读私钥，CryptographicStatus恒NOT_VERIFIED；头条交叉核对发布CLI逐字节复现293 KAT 482字节DER且独立Python按规范重算同样字节；仅结构装配写入非OFD文档签名容器GBT35275DSContainer/SignedValue读写/签名生成验签/证书链/加解密容器/SM2密钥交换，不读真实私钥/证书；只用合成fixture）。 [边界](../SIGNED-DATA-BUILDER.md)
293新增GB/T 35275 SignedData/ContentInfo只读结构解析（gm第九增量；GB/T 35275-2017 8.1 SignedData/6.10 ContentInfo，外层ContentInfo{contentType OID,[0]EXPLICIT SignedData}、SignedData{version(1),digestAlgorithms SET,contentInfo,[0]certificates OPTIONAL,[1]crls OPTIONAL,signerInfos SET}、内层contentInfo{data OID,[0]EXPLICIT OCTET STRING}、SignerInfo{version(1),issuerAndSerialNumber,digestAlgorithm,[0]authAttrs OPTIONAL,digestEncryptionAlgorithm,encryptedDigest OCTET STRING,[1]unauthAttrs OPTIONAL}；OidName映射GM+PKCS#7/CMS+RSA/SHA/属性OID；纯结构层不做密码学，原文/encryptedDigest/证书/CRL不透明仅长度+SHA-256、属性仅存在与计数，不验签/不证书链信任CRL OCSP/不读私钥，CryptographicStatus恒NOT_VERIFIED；同时接受GM与PKCS#7/CMS OID做OpenSSL CMS互操作，IsGmOid标记；DER比上游更严定长最小/version1/固定序/附着content/signerInfos必需最后/预算拒绝，复用DerReader与7个X509解码器private→internal行为不变；仅只读结构非OFD文档签名容器GBT35275DSContainer/SignedValue读写/SignedDataBuilder写入/验签/证书链/加解密容器/SM2密钥交换，不读真实私钥/证书；只用合成fixture与合成OpenSSL RSA密钥）。 [边界](../SIGNED-DATA-STRUCTURE.md)
292验证提交`8ff25a0d8d458193cf3e46ec782263b9440b31e9`；8专项、全套1994/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId 03f2780→8ff25a0不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_sm2_cipher.py（按规范独立Python DER编码/行走+SM2+SM3 KDF逐字段全等、KAT 126字节DER、第二独立70字节多块fixture与坐标编码边界交叉核对、OpenSSL 3.5.9双向互操作6项全真含C#重包装逐字节复现OpenSSL DER、坏DER/坏C1C3C2/超尺寸/非法hex 19拒绝探针）、SM2加密与SM2签名与SM4与X509与SES v1/v4/v5回归及常规acceptance 23项通过；sm2-cipher样例入库。 [范围](../SM2-CIPHER-STRUCTURE.md) · [证据](../verification/increment-292-sm2cipher.json) · [追加记录](../verification/increment-292-completion.json)

292新增ASN.1 SM2Cipher结构封装（gm第八增量；GB/T 35276-2017 7.2 SEQUENCE{XCoordinate INTEGER,YCoordinate INTEGER,HASH OCTET STRING(32),CipherText OCTET STRING}解析/构建并与GM/T 0009-2012裸C1C3C2双向转换，新增最小DER编码器DerWriter；纯结构层不做密码学，不加密/解密/KDF/验在曲线/验C3，CryptographicStatus恒NOT_VERIFIED，坐标/C3校验仍由Sm2Encryption.Decrypt负责；DER比上游更严，仅结构封装非OFD文档加解密容器/原语/密钥交换，不读真实私钥/证书；只用合成/公开标准示例密钥）。 [边界](../SM2-CIPHER-STRUCTURE.md)
291验证提交`96dd272214263e5ef83d41bfd0cd6bbeb045bd67`；9专项、全套1986/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId e400111→96dd272不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_sm2_enc.py（按规范独立Python SM3+仿射SM2+KDF逐字段全等、固定nonce示例向量、第二独立70字节多块fixture交叉核对、OpenSSL 3.5.9双向互操作7项全真含CLI/OpenSSL密文互解、篡改C3/C2/错密钥/坏点/越界/超限/空消息18拒绝探针）、SM2签名与SM4与X509与SES v1/v4/v5回归及常规acceptance 23项通过；sm2-encryption样例入库。 [范围](../SM2-ENCRYPTION.md) · [证据](../verification/increment-291-sm2enc.json) · [追加记录](../verification/increment-291-completion.json)

291新增SM2公钥加密有界托管原语（gm第七增量；GB/T 32918.4 sm2p256v1/256位素域/余因子1，SM2加密Encrypt/EncryptWithFixedK与解密Decrypt，输出GM/T 0009-2012裸C1‖C3‖C2、C1=k·G、C2=M⊕KDF(x2‖y2)、C3=SM3(x2‖M‖y2)，解密验C1在曲线上+C3标签匹配；从Sm2Signature提取共享Sm2Curve、签名8/8零回归；固定nonce示例向量KAT匹配、OpenSSL 3.5.9双向互操作；仅裸原语非OFD文档加解密容器，不做FEK/IV/口令KDF/SM2包裹/EncryptInfo/ASN.1 SM2Cipher封装/密钥交换，不读真实私钥/证书；只用合成/公开标准示例密钥）。 [边界](../SM2-ENCRYPTION.md)
290验证提交`9d8ea73ae1b438102d93530af52621fce36bfb96`；8专项、全套1977/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId 564e5c1→9d8ea73不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_sm2.py（按规范独立Python SM3+仿射SM2逐字段全等、GB/T 32918.5 A.2标准KAT、第二独立fixture交叉核对、OpenSSL 3.5.9双向互操作6项全真、短密钥/零私钥/坏k/坏点/坏hex/篡改拒绝）、SM4与X509与SES v1/v4/v5回归及常规acceptance 23项通过；sm2-signature样例入库。 [范围](../SM2-SIGNATURE.md) · [证据](../verification/increment-290-sm2.json) · [追加记录](../verification/increment-290-completion.json)

290新增SM2数字签名有界托管原语（gm第六增量；GB/T 32918 sm2p256v1/256位素域/余因子1，SM2-with-SM3签名Sign/SignWithFixedK与验签Verify，ZA=SM3(ENTL‖ID‖a‖b‖Gx‖Gy‖Px‖Py)、e=SM3(ZA‖M)、Jacobian坐标；GB/T 32918.5 A.2标准KAT匹配、OpenSSL 3.5.9双向互操作；仅签名原语非OFD文档验签，不做证书链/信任、GB/T 35275 SignedData容器、SM2加密C1C3C2/密钥交换，不读真实私钥/证书；只用合成/公开标准示例密钥）。 [边界](../SM2-SIGNATURE.md)
289验证提交`d7ef587db5bb6cc35c1842a4df42cd05c9bdf1b7`；7专项、全套1969/0、publish 27文件两构建一致（提交后强制清构建复核，pre/post仅23个DLL/PDB/exe因SourceRevisionId ba294ea→d7ef587不同，deps.json/runtimeconfig.json/2许可证文本相同）、独立acceptance_sm4.py（按规范独立Python SM4逐字段全等含100万次迭代、第二fixture与空明文交叉核对、短密钥/IV/非16倍数/空密文/坏hex/坏操作/超限/篡改填充拒绝）、X509与SES v1/v4/v5回归及常规acceptance 23项通过；sm4-cipher样例入库。 [范围](../SM4-CIPHER.md) · [证据](../verification/increment-289-sm4.json) · [追加记录](../verification/increment-289-completion.json)

289新增SM4分组密码有界托管原语（gm第五增量；GB/T 32907-2016 128位分组/密钥32轮，裸块EncryptBlock/DecryptBlock与CBC/PKCS#7 EncryptCbc/DecryptCbc，与上游OFDEncryptor内容模式对齐；附录A单块与100万次迭代KAT均匹配；仅密码原语非OFD文档加解密，不生成FEK/IV、不做KDF/SM2包裹/EncryptInfo容器；CryptographicStatus恒NOT_VERIFIED；只用合成/公开标准示例密钥）。 [边界](../SM4-CIPHER.md)
288验证提交`c702d4060f7f6655007a20bcf7f8b30aa672c3a2`；8专项、全套1962/0、publish 27文件两构建一致（提交后强制清构建复核）、独立acceptance_x509_cert.py（Python TLV逐字段全等、第二独立fixture交叉核对、负序列号/算法不一致/v1带扩展/T61/截断拒绝）、SES v1/v4/v5回归与常规acceptance 23项通过；x509-cert样例入库。 [范围](../X509-CERTIFICATE.md) · [证据](../verification/increment-288-x509-cert.json) · [追加记录](../verification/increment-288-completion.json)

288新增X.509证书只读DER结构解析（gm第四增量；RFC 5280 Certificate/TBSCertificate、DirectoryString Printable/UTF8/IA5/BMP拒绝T61/Universal、outer与TBS签名算法OID一致；从SesStructure提取共享DerReader，SES v1/v4/v5零回归；公钥/签名/参数/扩展/uniqueID不透明；不验签、不做链校验、不读真实证书私钥）。 [边界](../X509-CERTIFICATE.md)
287验证提交`209eb9c8eda562283b67517b3e8322ed49304748`；8专项、全套1954/0、publish 27文件两构建一致（提交后强制清构建复核）、独立acceptance_ses_v5.py（Python DER逐字段全等含两级timeStamp、v1+v4回归、坏certListType/裸第五字段/未知元数/截断拒绝）与常规acceptance 23项通过；ses-v5样例入库。 [范围](../SES-STRUCTURE.md) · [证据](../verification/increment-287-ses-v5.json) · [追加记录](../verification/increment-287-completion.json)

287新增SES v5只读DER结构解析（gm第三增量；印章可选[0] timeStamp第五字段、version 5，其余与v4同形；v1/v4/v5全部支持，未知元数拒绝；证书/签名/时间戳不透明；不验签、不读真实证书私钥）。 [边界](../SES-STRUCTURE.md)
286验证提交`7021d87c11d243acc19f2dd2d140a93252d46b42`；8专项、全套1946/0、publish 27文件两构建一致（提交后强制清构建复核）、独立acceptance_ses_v4.py（Python DER逐字段全等、v1回归、v5/坏certListType/截断拒绝）与常规acceptance 23项通过；ses-v4样例入库。 [范围](../SES-STRUCTURE.md) · [证据](../verification/increment-286-ses-v4.json) · [追加记录](../verification/increment-286-completion.json)

286新增SES v4只读DER结构解析（gm第二增量；certListType CHOICE/GeneralizedTime/[0]可选扩展与时间戳；v5识别后拒绝；证书/签名不透明；不验签、不读真实证书私钥）。 [边界](../SES-STRUCTURE.md)
285验证提交`309f69be849ef1958290e9dd61d58e3e89cc7c46`；8专项、全套1938/0、publish 27文件两构建一致（提交后强制清构建复核）、独立acceptance（Python DER逐字段全等、v4/截断拒绝）与常规acceptance 23项通过；ses-v1样例入库。 [范围](../SES-STRUCTURE.md) · [证据](../verification/increment-285-ses-v1.json) · [追加记录](../verification/increment-285-completion.json)

285新增SES v1只读DER结构解析（gm首增量；v4/v5识别后拒绝；证书/签名不透明；不验签、不读真实证书私钥）。 [边界](../SES-STRUCTURE.md)
284验证提交`22cb196abed8c84db35c9857b08c4e36c3e1628e`；6+6专项、全套1930/0、publish 27文件两构建一致（提交后强制清构建复核）、独立acceptance（源PDF文本/MediaBox、OFD页面几何/文本、CLI字节复现、export-text、Type3拒绝）与常规acceptance 23项通过；转换样例入库。 [范围](../PDF-INPUT.md) · [证据](../verification/increment-284-pdf-ofd.json) · [追加记录](../verification/increment-284-completion.json)

284新增PDF→OFD最小文本转换（仅文本简单页面，caller提供TTF；图形/旋转/Type3/缺字形拒绝；DocID内容哈希、无日期，逐字节可复现）；修复283引号算子词法不可达。 [边界](../PDF-INPUT.md)
283验证提交`aa267f9ca434bafbc2981991423bb6ce9720dc66`；5专项、全套1923/0、publish 27文件两增量一致、独立acceptance（simple AB、type0 Hi、Type3拒绝、CLI一致）与常规acceptance 23项通过；pdf文本样例入库。 [范围](../PDF-INPUT.md) · [证据](../verification/increment-283-pdf-text.json) · [追加记录](../verification/increment-283-completion.json)

283新增PDF简单字体文本提取（不重建版式、不写OFD）；Type3/无ToUnicode拒绝。 [边界](../PDF-INPUT.md)
282验证提交`ef3d807dd8b6b45c732739a43f7112cdf3655aaa`；4专项、全套1918/0、publish 27文件两增量一致、独立acceptance（xref/页面树/zlib、report/CLI一致、加密/截断拒绝）与常规acceptance 23项通过；pdf-input样例入库。 [范围](../PDF-INPUT.md) · [证据](../verification/increment-282-pdf-input.json) · [追加记录](../verification/increment-282-completion.json)

282新增PDF只读结构探测（不提取文本、不写OFD）；加密/xref流/截断/不支持过滤器拒绝。 [边界](../PDF-INPUT.md)
281验证提交`c7b2299711f514d113e8d4e56099d37aea57e32c`；6+12专项、全套1914/0、publish 27文件两增量一致、独立acceptance（CID CFF 118608→40496、CFF集合216232→38592、non-CID 764→752、字体可加载/re-save、文本/PNG/CLI一致）与常规acceptance 23项通过。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-281-cid-cff-shortening.json) · [追加记录](../verification/increment-281-completion.json)

281新增CID CFF真正缩短：FDArray/Private偏移重写、固定点布局、OTTO表重写；non-CID保持。 [边界](../FONT-SUBSET-PACKAGE.md)
280验证提交`d53105ccbc170aa6a7455a38b31535588c7b8d79`；6+12专项、全套1914/0、publish 27文件两增量一致、独立acceptance（non-CID CFF 764→752、A/B不变、C=0E、文本/PNG一致、CLI一致）与常规acceptance 23项通过。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-280-cff-shortening.json) · [追加记录](../verification/increment-280-completion.json)

280新增非CID CFF真正缩短（INDEX重建/偏移重写）；CID CFF仍等长cull，CFF INDEX缩短的CID部分待完成。 [边界](../FONT-SUBSET-PACKAGE.md)
279验证提交`03bac022c0bee750553a100d507c69c411ab1c95`；5+12专项、全套1913/0、publish 27文件两增量一致、独立acceptance（non-CID CFF 764等长、A/B不变、C endchar填充、文本/PNG一致、CLI一致）与常规acceptance 23项通过；non-CID CFF样例入库。**未交付CFF INDEX缩短**。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-279-cff-noncid.json) · [追加记录](../verification/increment-279-completion.json)

279新增Non-CID CFF等长cull覆盖；CFF INDEX缩短仍待完成。 [边界](../FONT-SUBSET-PACKAGE.md)
278验证提交`ae7c9b950a22bd76c73a0ab8c62ce53f1abc1a2d`；4+11专项、全套1911/0、publish 27文件两增量一致、独立acceptance（CFF集合OTC216232→OTTO116704、文本/PNG一致、CLI一致）与常规acceptance 23项通过；CFF collection样例入库。**未交付CFF INDEX缩短**。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-278-cff-collection.json) · [追加记录](../verification/increment-278-completion.json)

278新增CFF集合端到端覆盖（提取+CFF cull），不改变等长特性；CFF INDEX缩短仍待完成。 [边界](../FONT-SUBSET-PACKAGE.md)
277验证提交`22d70cb7115f190f9158fdfb6d93031941e87cfc`；3+10专项、全套1909/0、publish 27文件两增量一致、独立acceptance（CFF 118608等长、752未用填充、A/B不变、文本/PNG一致、CLI一致）与常规acceptance 23项通过；CFF样例入库。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-277-cff-subset.json) · [追加记录](../verification/increment-277-completion.json)

277新增CFF等长CharStrings清空：包重写对CFF改用cull，未用endchar等长填充、used逐字节保留；CFF2/raw CFF/TTC/重编号拒绝。 [边界](../FONT-SUBSET-PACKAGE.md)
276验证提交`f78e70834719aa68a392e8032f1610ddd6ed8760`；8+9专项、全套1905/0、publish 27文件两增量一致、独立acceptance（mixed仅改TTF、CFF不变、1替换1跳过、文本/PNG一致、CLI一致）与常规acceptance 23项通过；mixed样例入库。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-276-font-subset-mixed-skip.json) · [追加记录](../verification/increment-276-completion.json)

276新增混合文档显式跳过不支持字体（opt-in）：默认仍严格拒绝；不是CFF子集支持。 [边界](../FONT-SUBSET-PACKAGE.md)
275验证提交`69815e68b074ecca9d97c1081bfa13438413cec9`；8+8专项、全套1904/0、publish 27文件两增量一致、独立acceptance（TTC880→772/glyph3、CLI一致、文本/PNG一致）与常规acceptance 23项通过；collection样例入库。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-275-font-subset-collection.json) · [追加记录](../verification/increment-275-completion.json)

275新增集合字体face提取与子集：TTC/OTC先ExtractFace独立sfnt再子集，包内替换独立字体；缺失face/CFF集合/越界/损坏拒绝。 [边界](../FONT-SUBSET-PACKAGE.md)
274验证提交`d0b6438d6e8b40326a0b8ce5715c802ad05cd952`；全套1903/0、8+7项字体子集/复合专项、publish 27文件两增量一致、独立acceptance（复合字体680字节/glyph3、组件改写、文本/PNG一致、CLI一致）与常规acceptance 23项通过。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-274-font-subset-composite.json) · [追加记录](../verification/increment-274-completion.json)

274新增复合字形闭包子集：保留组件、重编号改写组件glyphIndex、循环/越界/深度/组件数拒绝；未引用复合字形可清空。 [边界](../FONT-SUBSET-PACKAGE.md)
273验证提交`fd1daaf1b929467b79ed91af25470c8a71dc1d21`；全套1901/0、7+6项字体子集/cmap/重编号专项、publish 27文件两增量一致、独立acceptance（1188→1108、glyphCount12→3、A/V新ID1/2、文本/PNG不变、CLI一致）与常规acceptance 23项通过。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-273-font-subset-compact.json) · [追加记录](../verification/increment-273-completion.json)

273新增opt-in glyph重编号紧凑子集（简单TrueType）：glyph0+used新ID、重写glyf/loca/hmtx/hhea/maxp/cmap/post/head；CFF/复合字形/其他cmap格式拒绝；包重写仍只替换字体载荷。 [边界](../FONT-SUBSET-PACKAGE.md)
272验证提交`7f1186a23d0e5450f7491373ab9e9a83f6eb4259`；全套1899/0、6+5项字体子集/cmap专项、publish 27文件两增量一致、独立acceptance（pruned 1364→1188、cmap12→3、A/V映射不变、CLI一致、文本/PNG不变、PDF/覆盖拒绝/源不变）与常规acceptance 23项通过。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-272-font-subset-cmap.json) · [追加记录](../verification/increment-272-completion.json)

272新增opt-in cmap裁剪（保留glyph ID，format4/12）：删除未用映射、保留used映射；默认关闭，包重写仍只替换字体载荷。 [边界](../FONT-SUBSET-PACKAGE.md)
271验证提交`52ada7304cd2ac140aade2b63f98b92e4283bb77`；全套1897/0、4项字体子集包专项、publish 27文件两增量一致、独立`acceptance_font_subset_package.py`（仅字体部件变化/FontTools/export-text/PNG像素/PDF/覆盖拒绝/源不变）与常规acceptance 23项通过；font-subset-package样例入库。 [范围](../FONT-SUBSET-PACKAGE.md) · [证据](../verification/increment-271-font-subset-package.json) · [追加记录](../verification/increment-271-completion.json)

271新增字体子集写回OFD包：仅替换被引用TrueType FontFile载荷、其余部件字节不变；CFF/集合/复合字形/超限拒绝，源与目标不覆盖保护。 [边界](../FONT-SUBSET-PACKAGE.md)
270验证提交`4d56e4027f09aab8022d32d25e122bfd1142a71e`；全套1893/0、5项字体子集写入专项、publish 27文件两增量一致、独立`acceptance_ttf_subset.py`（sfnt/整字体校验和、FontTools glyphCount/cmap/hmtx/used轮廓、未用空轮廓、1568→1364）与常规acceptance 23项通过；ttf-subset样例入库。 [范围](../FONT-SUBSET-WRITING.md) · [证据](../verification/increment-270-ttf-subset.json) · [追加记录](../verification/increment-270-completion.json)

270新增TrueType保留glyph ID子集写入：真实生成字体字节，未用字形空轮廓、其余表/cmap/hmtx不变；未写OFD包，CFF/TTC/保留复合字形拒绝。 [边界](../FONT-SUBSET-WRITING.md)
269验证提交`74115e633f95970bc108496a133fc6844e44fb0c`；全套1888/0、6项字体子集报告专项、publish 27文件两增量一致、独立`acceptance_font_subset_report.py`扩展（全XML计数/类别1/1/1/1/FontTools/无文本泄露/broken退出1）与常规acceptance 23项通过；extended样例入库。 [范围](../FONT-SUBSET-REPORT.md) · [证据](../verification/increment-269-font-subset-extended.json) · [追加记录](../verification/increment-269-completion.json)

269将字体子集只读报告扩展到Composite与注解文本类别；仍不写字体、不裁剪、不改文档，SubsetWritingSupported=false。 [边界](../FONT-SUBSET-REPORT.md)
268验证提交`1977149c401ab9c4c13622d752dd7a217ff6a389`；全套1887/0、5项字体子集报告专项、publish 27文件两增量一致、独立`acceptance_font_subset_report.py`（FontTools字形数/CLI计数/无文本泄露/broken退出1）与常规acceptance 23项通过；样例`samples/documents/font-subset-report`入库。 [范围](../FONT-SUBSET-REPORT.md) · [证据](../verification/increment-268-font-subset-report.json) · [追加记录](../verification/increment-268-completion.json)

268新增字体子集化只读使用报告：统计页面/模板字体字形使用与前置条件，不写字体、不裁剪、不改文档，SubsetWritingSupported=false。 [边界](../FONT-SUBSET-REPORT.md)
267验证提交`457fa7df2229a07d72814c8d9f962e7642b27e6f`；全新克隆冷启动：构建0/0、全套1882/0、publish 27文件、平台矩阵58/58、常规acceptance 23项通过；文档输出字节一致。已知限制：SDK引导下载超时回退、跨目录二进制23/27不同（BACKLOG N1）。 [范围](../FRESH-CLONE.md) · [证据](../verification/increment-267-fresh-clone.json) · [追加记录](../verification/increment-267-completion.json)

267完成推送树全新克隆冷启动验收（验证轮，无源码行为变化）；未解决跨目录二进制可复现性，不宣称任意平台/文档通过。 [边界](../FRESH-CLONE.md)
266验证提交`ce0feb9db3c78612118c4cc0e158b8387d0911df`；全套1882/0、平台矩阵29命令×2（58检查、25输出/次字节一致、19输入OFD独立校验）、常规acceptance 23项通过；`scripts/acceptance_matrix.py`与`docs/ACCEPTANCE-MATRIX.md`入库。 [范围](../ACCEPTANCE-MATRIX.md) · [证据](../verification/increment-266-acceptance-matrix.json) · [追加记录](../verification/increment-266-completion.json)

266完成Windows空PATH发布产物平台验收矩阵（验证轮，无源码行为变化）；不代表任意文档/平台通过，模块/源码状态不变。 [边界](../ACCEPTANCE-MATRIX.md)
265验证提交`b07587d3816b0717b2ff3aae8ef86111ddcdeb4d`；全套1882/0、5项多文档签名专项、publish 27文件两增量一致、独立`acceptance_signature_digest_chains.py`扩展（两DocBody/SHA256重算/CLI文档选择/alias与越界退出1）与常规acceptance 23项通过；样例`samples/documents/signature-digest-chains`扩展入库。 [范围](../SIGNATURE-DIGEST-CHAINS.md) · [证据](../verification/increment-265-signature-multi-document.json) · [追加记录](../verification/increment-265-completion.json)

265让签名摘要比较支持多文档作用域：按一基文档选择、跨文档别名/损坏声明显式拒绝，状态仍NOT_VERIFIED、不读SignedValue/证书私钥。 [边界](../SIGNATURE-DIGEST-CHAINS.md)
264验证提交`657d0f37270c5e88801d1b0e6cf48de23ae71c67`；全套1877/0、6项摘要链专项、publish 27文件两增量一致、独立`acceptance_signature_digest_chains.py`（Python SHA256重算/CLI链深/NOT_VERIFIED/mismatch exit2/broken退出1）与常规acceptance 23项通过；样例`samples/documents/signature-digest-chains`入库。 [范围](../SIGNATURE-DIGEST-CHAINS.md) · [证据](../verification/increment-264-signature-digest-chains.json) · [追加记录](../verification/increment-264-completion.json)

264让签名声明引用摘要比较支持Resolved Relative链：结构链先验证、逐签名比较、状态仍NOT_VERIFIED、不读SignedValue/证书私钥。 [边界](../SIGNATURE-DIGEST-CHAINS.md)
263验证提交`8dceda73b6e7a31a349a180c39ad9689cdac22e1`；全套1871/0、5项签名额外字段摘要专项、publish 27文件两增量一致、独立`acceptance_signature_diagnostics.py`（4字段摘要/自定义命名空间/无值或URL文本/committed extra-report/broken链退出1）与常规acceptance 23项通过；样例`samples/documents/signature-diagnostics`扩展入库。 [范围](../SIGNATURE-DIAGNOSTICS.md) · [证据](../verification/increment-263-signature-extra-summaries.json) · [追加记录](../verification/increment-263-completion.json)

263新增签名SignedInfo未解释子树只读结构摘要；只出名称/命名空间/计数、不出值/URL，不解释不访问不验签。 [边界](../SIGNATURE-DIAGNOSTICS.md)
262验证提交`3273a22eccabfabe24484bbacf9e4dfe127de82a`；全套1866/0、6项签名结构诊断专项、publish 27文件两增量一致、独立`acceptance_signature_diagnostics.py`（3项链/描述元数据/不透明载荷、CLI NOT_VERIFIED且无marker/无有效性声明、broken链退出1）与常规acceptance 23项通过；样例`samples/documents/signature-diagnostics`入库。 [范围](../SIGNATURE-DIAGNOSTICS.md) · [证据](../verification/increment-262-signature-diagnostics.json) · [追加记录](../verification/increment-262-completion.json)

262新增签名索引只读结构诊断与Relative链解析；不打开SignedValue内容、不算摘要、不验签、不联网。 [边界](../SIGNATURE-DIAGNOSTICS.md)
261验证提交`bf64b24b10b1b0753d32601ea15a86e7db2d6e92`；全套1860/0、6项扩展/版本专项、publish 27文件两增量一致、独立`acceptance_extensions_versions.py`（版本/两扩展根/infoset恒等、无扩展标记、无同意拒绝且无输出、同意后PDF/SVG字节一致、HTML、Pillow）与常规acceptance 23项通过；样例`samples/documents/extensions-versions`入库。 [范围](../EXTENSIONS-VERSIONS.md) · [证据](../verification/increment-261-extensions-versions.json) · [追加记录](../verification/increment-261-completion.json)

261新增Extensions/Versions有界只读约定：受限被动扩展模型、Version/DocType校验、静态转换显式省略同意、编辑合并显式拒绝。 [边界](../EXTENSIONS-VERSIONS.md)
260验证提交`c7db7cfd094f6f70df19e92b819d09b0db0a1a87`；全套1854/0、7项引用闭包专项、publish 27文件两增量一致、独立`acceptance_reference_closure.py`（clean/broken/orphan三态与退出码）与常规acceptance 23项通过；样例`samples/documents/reference-closure`入库。 [范围](../REFERENCE-CLOSURE.md) · [证据](../verification/increment-260-reference-closure.json) · [追加记录](../verification/increment-260-completion.json)

260新增第24条OFD-A预检规则：XML部件引用闭包/自包含深度；悬空=ERROR、不可达=WARN、深度/引用预算有界；不打开载荷、不修复、不签名。 [边界](../REFERENCE-CLOSURE.md)
259验证提交`6b45ce7048775c80b0f9b45a314d51b8a389020c`；全套1847/0、6项簇区域专项、publish 27文件两增量一致、独立`acceptance_cluster_regions.py`与常规acceptance 23项通过；样例`samples/documents/cluster-regions`入库。 [范围](../CLUSTER-REGIONS.md) · [证据](../verification/increment-259-cluster-regions.json) · [追加记录](../verification/increment-259-completion.json)

259新增多源字符簇整簇保守区域查询：只按源基线原点、整簇一次、无逐字符坐标；等计数歧义/非水平/缺显式X/Y/超长源拒绝。 [边界](../CLUSTER-REGIONS.md)
258验证提交`b8c91be87782e8c882f843da6222562b04cf349c`；全套1841/0、7项表头RowSpan专项、publish 27文件两增量一致、独立`acceptance_header_rowspan.py`与常规acceptance 23项通过；样例`samples/documents/header-rowspan`入库。 [范围](../HEADER-ROWSPAN.md) · [证据](../verification/increment-258-header-rowspan.json) · [追加记录](../verification/increment-258-completion.json)

258补齐多行重复表头的表头带内纵向合并；每页重复一次、背景覆盖整组高，表头可结合 ColumnSpan/富文本/Content/图片/MinimumHeight；跨入正文、split 模式、表头组超高明确拒绝；正文 RowSpan 不变。 [边界](../HEADER-ROWSPAN.md)
257验证提交`cd2f7aee9fa7964f70aaad3da970e3375f1b5584`；全套1834/0、5项未支持动作专项、publish 27文件两增量一致、独立`acceptance_unsupported_actions.py`与常规acceptance 23项通过；样例`samples/documents/unsupported-actions`入库。 [范围](../UNSUPPORTED-ACTIONS.md) · [证据](../verification/increment-257-unsupported-actions.json) · [追加记录](../verification/increment-257-completion.json)

257把非Goto/URI对象动作改为只读容错并报告（页面+首层模板实例）；不执行/不联网/不导航，PDF/SVG不输出交互，合并/编辑明确拒绝；5项旧Event=PO拒绝探针改为缺Event仍拒绝，原记录保留。 [边界](../UNSUPPORTED-ACTIONS.md)

256验证提交`1e3f081fa16e582f1190a5dc96fa44f8e6021c55`；全套1829/0、7项URI专项、publish 27文件两次非增量一致、独立`acceptance_uri_actions.py`与常规acceptance 23项通过；样例`samples/documents/uri-actions`入库。 [范围](../URI-ACTIONS.md) · [证据](../verification/increment-256-uri-actions.json) · [追加记录](../verification/increment-256-completion.json)

256补齐直接宿主对象的`CLICK` `URI`外部链接静态读取/检查与PDF URI链接输出；URI限http/https/mailto/相对引用，拒绝javascript/data/file与组合自动动作；GotoA/Sound/Movie/PO/DO与交互SVG/HTML仍拒绝。两项旧探针改为javascript:拒绝并保留原记录。 [边界](../URI-ACTIONS.md)

255验证提交`6d84d5c1c5f88b8ab0d89d98d2e326f54df01b0b`；全套1822/0、7项Stamp专项、publish 27文件两次非增量一致、独立`acceptance_stamp_annotations.py`（Python ZIP/XML/PDF/PNG）与常规acceptance 23项通过；样例`samples/documents/stamp-annotations`入库。 [范围](../STAMP-ANNOTATIONS.md) · [证据](../verification/increment-255-stamp-annotations.json) · [追加记录](../verification/increment-255-completion.json)

255补齐上游`AnnotType`剩余项Stamp的静态外观：`Appearance`可为PageBlock树（1..64层）内单个已支持叶子或多个实色PathObject，或单个直接叶子；`Subtype`/`Parameters`按上限保留。读/原生显示/PDF/SVG/HTML显式flatten/编辑移动删除wrap/unwrap/页面旋转复制裁剪/合并均保留`Type=Stamp`与外观身份。Link、混合外观、AddStamp、交互PDF与电子签章/验签仍未支持；三项旧拒绝探针改为仍不支持的Link/空Subtype，原记录保留。 [边界](../STAMP-ANNOTATIONS.md)

254验证提交`ee0ebaf26bd82612b2d9407a94fed0ecd22b947a`；Windows x64 冷启动：Release 0警告0错误、全套1815/1815、27发布文件两次非增量publish逐字节一致、空PATH发布CLI及`scripts/acceptance.py` 23项通过；首轮1811/6项平台字节失败记录保留。 [Windows冷启动](../handoff/windows-cold-start.json) · [追加记录](../verification/increment-254-completion.json)

254把生成文档序列化改为宿主无关：PDF内容流与SVG序列化固定LF；ZIP中央目录固定提交参考的Unix元数据（`0x0314`、文件`0x81A40000`、目录`0x41ED0000`）；`.gitattributes` 把样例SVG与Font许可证保留为字节引用。重生成的确定输入文档322/328与提交Linux参考逐字节一致（6份svg-diagonal仅随机DocID）；4项新测试、Windows全套、publish、CLI与pinned FontTools/Pillow验收通过。macOS/GUI/HTML显示/PDF-UA/厂商互操作/远端CI仍NOT_VERIFIED；Windows程序集/PDB/apphost/deps不声明跨平台一致；旧失败与阈值未改。 [范围与证据](../verification/increment-254-windows-portability.json)

253验证提交`d074e5b3106c26f7d3a097acea7ae97798ba92ac`；27发布文件同提交/SDK10.0.403/Linux字节复现、35本轮Git文件回读、8份新旧PDF一致，旧77PDF仍失败。8个本轮关闭临时目录守卫回收54,706,176 B，仅/tmp实测释放，持久删除0；纠正8份交接/清单中的过时整形限制，冻结证据不改。 [追加记录](../verification/increment-253-completion.json)。

253接通不等计数的完整多源字符簇：Writer/Flow原子换行、原文一次及PDF搜索，支持有界多码到多/较少字形；等计数歧义和非名义定位仍拒绝。1811全套、23发布检查通过；独立5HB/19映射、77CLI/22PDF页/33同后端零差及双提取器原文一次核验通过。旧失败和未验边界保持。 [范围](../OVERLAP-CLUSTER-TEXT.md) · [证据](../verification/increment-253-overlap-cluster-text.json)

252产品提交`f56c9a5a9d9e4fef1f89b72a3e04a5e39972533b`；27发布文件同提交/SDK10.0.403/Linux字节复现，37Git文件回读及6份新旧PDF一致；旧77PDF仍字节失败。8个本轮关闭目录守卫回收94,949,376 B，仅/tmp实测释放，持久删除0。 [追加记录](../verification/increment-252-completion.json)。

252补齐单个Unicode标量到2–256名义横向字形的Writer/Flow输出、原文查询和PDF可搜索性，原文只保留一次；252当时多字符重叠簇仍拒绝，253已支持不等计数子集；等计数歧义及非名义定位仍拒绝。6专项、8批量回归、1806全套、23发布检查通过；独立66CLI/20PDF页/30同后端零差与双提取器原文一次核对，旧簇23HB/42零差回归通过。旧严格失败及未验边界保持。 [范围](../EXPANDED-SCALAR-TEXT.md) · [证据](../verification/increment-252-expanded-scalar-text.json)

251产品提交`4b25dabf641f5a94da1d9e7d2c78a4765abb9d0f`；27发布文件同提交/SDK/Linux字节复现、32Git文件回读、6份新旧PDF一致，旧77PDF仍失败；6个关闭目录守卫回收52,523,008 B，仅/tmp毛释放。 [追加记录](../verification/increment-251-completion.json)。

251推进簇模型：字体GSUB2可返回共享UTF16原文簇，插入不递归，部分重组范围归并，完整重组保留源字符。251当时Writer/Flow尚拒绝最终多字形簇；该限制已由252单标量及253不等计数多源簇子集部分替代，等计数歧义和非名义定位仍拒绝；最终单字形重组贯通中文多页输出编辑。5专项、1800全套、23发布检查及独立23HB/FontTools(含非BMP)、8OFD对象、92CLI/28PDF页/42同后端零差通过。旧type2输入未改，旧严格失败保留。 [范围及核心后续](../DECOMPOSITION-CLUSTERS.md) · [证据](../verification/increment-251-decomposition-clusters.json)

250产品提交`fab4b8a81099532d9ea1cb7bc5880f1af058360b`；27发布文件同提交/SDK/Linux字节复现、25Git文件回读、6份新旧PDF一致，旧77PDF仍失败；8个关闭目录守卫回收52,682,752 B，仅/tmp毛释放。 [追加记录](../verification/increment-250-completion.json)。

250多行重复表头API支持0–16前导行，统一整行/正文跨行组/超高文字图文分片，保留原逻辑索引和旧字符串0/1入口字节；6专项、1795全套和23发布检查通过。独立FontTools/四页计划核对40文字行及108网格边界，74CLI/32PDF页/48同后端零差通过。表头RowSpan仍缺；250阶段的ccmp分解缺口已由251–253部分补齐，旧失败及未验边界保持。 [范围](../MULTI-ROW-HEADERS.md) · [证据](../verification/increment-250-multi-row-headers.json)

249产品提交`291ea00468440c3196ba763ba7191ddad206dc99`；27发布文件同提交/SDK/Linux字节复现、28Git文件回读、6份新旧PDF一致，旧77PDF仍失败；6个关闭目录守卫回收51,687,424 B，仅/tmp毛释放。 [追加记录](../verification/increment-249-completion.json)。

249显式简单整形新增有界ccmp前置阶段（GSUB1/4/extension7），保留原文簇并接入固定文字/段落/表格；4专项、1789全套及23发布检查通过。独立20HarfBuzz/FontTools字形度量、8OFD对象、87CLI/28PDF页/42同后端零差通过。249当时类型2分解尚拒绝，现已由251–253覆盖有界子集；附标/上下文/复杂整形仍拒绝，旧严格失败及未验范围保留。 [范围](../CCMP-SHAPING.md) · [证据](../verification/increment-249-ccmp-shaping.json)

248产品提交`d99129e78b55ec03e58d23c283e857f22c6acb8d`；27发布文件同提交/SDK/Linux字节复现、21Git文件回读、6份新旧PDF一致，旧77PDF仍失败；7个关闭目录守卫回收51,785,728 B，仅/tmp毛释放。 [追加记录](../verification/increment-248-completion.json)。

248高层API/CLI创建与更新2–32段显式文字批注，独立位置、同样式，保留ID和透明页块；4专项、1785全套、23发布检查通过，独立60CLI/20PDF页/30同后端零差与FontTools字距核对通过。初始资源后缀分类探针错误已记录纠正；旧严格失败及未验边界不变。 [范围](../TEXT-CODE-EDITING.md) · [证据](../verification/increment-248-text-code-editing.json)

247产品提交`25c7a33e827613c6f4699e379c1ff66106a925f1`；27发布文件同提交/SDK/Linux原字节复现、69Git文件回读、6份新旧PDF一致，旧77PDF仍失败；7个本轮关闭目录守卫回收50,790,400 B，仅/tmp毛释放。 [追加记录](../verification/increment-247-completion.json)。

247补齐chunky GrayAlpha8 TIFF，明确非关联alpha，贯通中文OFD导入显示/PDF/SVG/旋转合并；4专项、1781全套和23发布检查通过。39libTIFF原始样本+独立公式一致，65CLI/8PDF页/12同后端零差；Pillow16异常+23直接RGBA严格差异保留，探针exit1。非完整TIFF、非全库视觉通过。 [范围](../TIFF-GRAY-ALPHA.md) · [证据](../verification/increment-247-gray-alpha-tiff.json)

246产品提交 `3d6ec47ccdde6c9168b41c64b68e42e8e9d4fe2b`；27发布文件同提交/SDK/Linux原字节复现、25文件Git回读、6份新旧PDF原字节一致，旧77PDF仍失败。8个关闭临时目录通过守卫回收90,169,344 B，仅/tmp毛释放，持久删除0。 [追加交付记录](../verification/increment-246-completion.json)。

246透明嵌套页块中的2–64笔路径批注，保留分支/空组/绘制顺序/隐藏笔画和全部ID，支持编辑转换合并。6专项、10旧分组、1777全套及23发布检查通过；独立75CLI/26PDF页/39同后端零差、8路径几何和99身份核对通过。仅透明组去除对照；244原6项默认失败、旧77PDF字节及其他旧失败未清除。 [能力与限制](../GROUPED-PATH-ANNOTATIONS.md) · [证据](../verification/increment-246-grouped-path-annotations.json)

245产品提交 `f18ebce04f17d631ac2991f3a2f424ff727807db`；27发布文件同提交/SDK/Linux字节复现、15产品文件Git回读，4份PDF及新显式模式PNG字节一致，旧77 PDF仍失败。13个已关闭临时目录守卫回收95,096,832 B，仅/tmp毛释放，默认6项视觉失败未变。[追加交付记录](../verification/increment-245-completion.json)。

245定位原生圆端帽/连接的14边采样相位差，新增显式四象限模式（CLI --round-strokes quadrants），13组原生零差；为保留137冻结画笔，默认6项失败不改。精确扫描逐轮廓缓冲保持原4MiB限制。7专项、1771全套及23发布检查通过；独立最小SVG4失败/2通过仅限定本机RSVG/Cairo，非全库视觉通过。 [原因和限制](../ROUND-STROKE-PHASE.md) · [证据](../verification/increment-245-round-stroke-phase.json)

244产品提交 `39a2e2b263cfa18bd0346a9efa6e9dcc0081e621`；27发布文件同提交/SDK/Linux字节复现、26产品文件Git回读、4份新旧样例PDF原字节一致。旧77 PDF仍字节失败，本轮6项严格视觉失败保持。10个已关闭本轮临时目录守卫回收55,189,504 B，仅/tmp毛释放，持久删除0 B。[追加交付记录](../verification/increment-244-completion.json)。

244多路径批注：2–64条同框实色路径保留全部笔画、顺序和逐路径透明度/隐藏状态，支持读取/绘制/PDF/SVG及移动、裁剪、精确缩放旋转、复制合并；不含混合/分组多路径或高层自由手写API。1770全套、23发布检查通过；独立70CLI、26PDF页、8路径几何和39严格比较（33通过/6失败max2）；旧批注适配回归62CLI/22PDF页/33零差通过。颜色资源重分配的探针假设已纠正并保留原失败；旧参考解码/视觉/77 PDF字节失败和未验边界不变。 [范围](../MULTI-PATH-ANNOTATIONS.md) · [证据](../verification/increment-244-multi-path-annotations.json)

243产品提交 `10ea2b3ea7cf81c7257ccffeb8684dabecaff33e`；27发布文件同提交/SDK10.0.403/Linux原字节复现、25入库文件Git回读和5份提交后PDF检查完成（4字节一致、旧77仍失败）。11个本轮关闭临时目录守卫回收52,097,024 B，仅/tmp毛释放；源码、样例和原失败输入保留。 [追加交付记录](../verification/increment-243-completion.json)。

243显式沿阅读方向替换文字：保留基线/字形方向，支持变长Latin/Han及16种方向组合，字体宽度或字号生成新DeltaX/Y；不是竖排整形/自动换行/脱敏。6专项、1764全套、23发布检查通过；独立16Java/FontTools字距、47CLI、8PDF页与24同后端零差通过；旧保留字位回归53CLI/9PDF页/27零差通过。原窄框越界输入仍拒绝，初始探针模板计数和CTM假设修正记录保留；旧参考解码和77 PDF字节失败不变。 [范围](../READING-DIRECTION-REPLACEMENT.md) · [证据](../verification/increment-243-reading-replacement.json)

242产品提交 `f1bfe79f63a4c17809c0e06554745c4a0b077b7e`；追加记录含27发布文件同提交/SDK/Linux字节复现、126产品文件Git回读及5份提交后PDF检查（4字节相等、旧77仍失败）。10个本轮关闭临时目录守卫回收49,733,632 B，仅/tmp毛释放；参考探针exit1及所有旧未验边界保持。 [追加交付记录](../verification/increment-242-completion.json)。

242无符号Gray16 TIFF：完整16位线性强度转sRGB8，支持大小端/条带压缩/16位水平预测/方向/显式多页，贯通中文OFD导入显示、PDF/SVG和编辑合并；非16位无损转码，signed/float/RGB16/alpha/ICC仍拒绝。6专项、1758全套、23发布检查通过；44libTIFF样本及65536灰阶公式精确，76CLI/8PDF页/12同后端零差。Pillow8解码错误及36直接RGBA严格失败、Java22预测拒绝保留，参考探针exit1；旧RGBA回归77CLI/8PDF/12零差通过。旧77 PDF字节差异及其他旧失败不变。 [范围](../TIFF-GRAY16.md) · [证据](../verification/increment-242-gray16-tiff.json)

241产品提交 `886cb87b0fb2d9cf5a8534c140971b2586029cd0`；追加记录含27发布文件同提交/SDK/Linux字节复现、38产品文件Git回读及5次提交后PDF检查（4字节相等、旧77仍失败）。14个本轮关闭临时目录已守卫回收，临时文件分配量128,815,104 B；不是持久盘净释放或全库视觉通过。 [追加交付记录](../verification/increment-241-completion.json)。

241多段定位文字批注：单个Watermark TextObject支持2..32个同样式显式TextCode，贯通分组、读取显示、PDF/SVG扁平化、移动裁剪旋转缩放复制合并；总4096 UTF16单位，旧高层AddText/UpdateText仍单段，非自动排版/复杂整形。6专项、1752全套、23发布检查通过；独立33CLI/6段FontTools/12PDF页/24同后端零差，旧批注纸幅回归62CLI/22PDF页/33零差通过。新发现Cairo678/max116、RSVG2/max1源于冗余软遮罩，本输入修复并保留原失败；旧77 PDF字节差异和其他旧失败不改。 [范围](../MULTI-CODE-TEXT-ANNOTATIONS.md) · [证据](../verification/increment-241-multi-code-annotations.json)

240产品提交 `90ef5bae409a35552af76454a94d6459ef0a161b`；[追加交付记录](../verification/increment-240-completion.json)含27发布文件原字节复现、25产品文件Git回读及6项提交后检查（5字节相等，旧77 PDF字节不等仍失败）。7个关闭临时目录守卫回收48,578,560 B，仅属/tmp毛释放；非全部旧PDF或整体视觉通过。

240包目录子树删除：有界内存草稿可删除直接子目录及全部后代，显式空目录与推导目录均支持，保持同名前缀隔离、缓存冲突和原子拒绝；不是引用修复、磁盘删除或脱敏。6专项、1746全套、23发布检查通过；独立29CLI/12PDF页/16同后端零差，相关目录XML刷新23CLI/18PDF页/20零差重跑通过。旧239发现的77 PDF字节差异仍失败，不能称全部旧PDF/整体视觉通过。 [范围](../DRAFT-DIRECTORY-REMOVAL.md) · [证据](../verification/increment-240-directory-removal.json)

239产品提交 `b3a5c05f7854b2522402cc0ff50121405f30c2a3`；[追加记录](../verification/increment-239-completion.json)含27发布文件字节复现、122产品文件Git回读及6项提交后检查（5字节相等、旧77 planar PDF字节不等）。首差异是早于本轮的字形透明组字段，旧新图像流一致；冻结参考及失败保留。7个关闭临时目录已守卫回收。

239透明TIFF：支持RGB8＋一个非预乘alpha，覆盖已有raw/PackBits/LZW/Deflate、大小端/交错与四平面/预测/方向及显式多页导入。6专项、1740全套、23发布检查通过；44份Pillow零差、36份方向1的JDK ImageIO零差，独立77CLI/8PDF页原始RGB与SMask/12同后端零差。预乘、灰度alpha、16位TIFF、ICC等仍拒绝，非完整TIFF或模块等价。 [范围](../TIFF-RGBA.md)、[证据](../verification/increment-239-rgba-tiff.json)。

238产品提交 `64a50d7f6bce1d2dcd5623d65eac4077a3d3e40a`；[追加交付记录](../verification/increment-238-completion.json)含27发布文件原字节复现、26产品文件Git回读及5项提交后新旧CLI字节检查。8个本轮关闭临时目录已守卫回收；非冷启动/跨平台或全库视觉验收。

238单对象图片保留蒙版：显式PreserveBinary更新PNG/JPEG并保留原二值PNG蒙版；默认拒绝保持，尺寸严格相同，失败计费且不改变已接受快照。6专项、1734全套、23发布检查通过；独立31CLI、10PDF页、12同后端零差及Pillow/PDF原始RGBA流一致。旧233独立28CLI/10PDF页/12零差重跑通过。不是软蒙版、替代图编辑、脱敏或完整模块等价。 [范围](../MASKED-IMAGE-REPLACEMENT.md)、[证据](../verification/increment-238-masked-image-replacement.json)。

237产品提交 `7d042d9add7975a5196192ee16327b28c06ef5f5`；[追加交付记录](../verification/increment-237-completion.json)含27发布文件字节复现、29产品文件Git回读及5项提交后新旧CLI字节检查。本轮9个关闭临时目录守卫回收；不是冷启动/跨平台或全模块验收。

237表格简单整形：TableTextStyle.ShapingScript显式latn/hani接入纯文字与Content文字块，按整簇换行并逐行重算字距，覆盖整行/合并行组及两种跨页模式；富文本启用整形明确拒绝。6专项、1728全套、23发布检查通过；独立23行、24CLI、8PDF页原始文字流及12同后端零差。旧整形段落38CLI/15PDF页/18零差、旧图文表格40CLI/17PDF页/21零差重跑通过。非复杂整形/Java完整等价。 [范围](../SHAPED-TABLES.md)、[证据](../verification/increment-237-shaped-table.json)。

236产品提交 `22d3e7d105a3fcd5f5adc36195869871331f897b`；[追加交付记录](../verification/increment-236-completion.json)含27发布文件字节复现、27产品文件Git回读及5项提交后新旧CLI字节检查。本轮7个关闭临时目录已守卫回收，持久源码与样例保留；不是冷启动或跨平台验收。

236图文单元格跨页：显式SplitOversizedContent按完整文字行和整图分页，保留块间距、重复表头、ColumnSpan及来源索引；不拆图片、不支持RowSpan/MinimumHeight拆分。6专项、1722全套、23发布检查通过；独立40CLI、17PDF页、21同后端零差，受影响232旧表格45CLI/23PDF页/27同后端零差重跑通过。非完整Java布局等价。 [范围](../SPLIT-CONTENT-TABLES.md)、[证据](../verification/increment-236-split-content-table.json)。

235显式图片替代资源：PDF/SVG/原生预览可选择Primary或PreferSubstitution，正文/模板/Composite及编辑合并正确保留引用；默认拒绝、损坏不fallback、蒙版不缩放。6专项、1716全套、23发布检查通过；独立60CLI、16PDF页、24同后端零差。非完整印刷/Java等价。 [范围](../IMAGE-SUBSTITUTION.md)、[证据](../verification/increment-235-image-substitution.json)。

234 PNG内嵌ICC：支持相对色度RGB矩阵/TRC、RGB/RGBA8和索引/Adam7，保留alpha，贯通导入/归一化/中文模板批注/编辑合并。6专项、1710全套、23发布检查通过；独立85CLI、20PDF页、30同后端零差。LittleCMS2.19原严格比较13通过、10失败（max1），探针exit1保留；非完整ICC/Java色彩等价。 [范围](../PNG-ICC.md)、[证据](../verification/increment-234-png-icc.json)。

233产品提交 `8adffa5979dbeb4c0471d8e9758f1809eca607ce`；[追加记录](../verification/increment-233-completion.json)含1704全套、6专项、28独立CLI、10PDF页和12同后端零差；同提交/SDK10.0.403/Linux两次非增量构建27发布文件原字节一致、27文件Git回读、5次提交后新旧CLI原字节检查。8个本轮关闭临时目录回收44,601,344B；非冷启动或全模块验收。

233单对象图片替换：ReplaceImage/edit-ofd replace-image为选中host图片创建独立PNG/JPEG资源，其他对象/页/模板保留原图，支持既有复制/旋转/裁剪/叠加流水线。6专项、1704全套、23发布检查通过；独立28CLI、10PDF页、12同后端零差和JPEG原流保留通过。显式ImageMask、模板/Composite内部直接选择仍拒绝，非脱敏或完整tool等价。 [范围](../OBJECT-IMAGE-REPLACEMENT.md)、[证据](../verification/increment-233-object-image.json)。

232产品提交 `b85ce15f28af08de45a3a5f5f2c7bbc304700b16`；[追加记录](../verification/increment-232-completion.json)含最终1698全套、6专项、45独立CLI、23PDF页和27同后端零差；同提交/SDK10.0.403/Linux两次非增量构建27发布文件原字节一致、25文件Git回读、5次提交后CLI字节检查。已回收14个本轮关闭临时目录81,780,736B，持久源码/证据保留；非冷启动或全模块验收。

232超高文本表格行分段：显式模式支持普通/富文本、UVS和列跨度，长行跨页、短行保持整体、重复完整表头；默认Whole原字节保持。6专项、1698全套、23发布检查通过；独立7页48行15片段79网格、45CLI、23PDF页和27同后端零差通过。跨行合并/图片/Content/MinimumHeight拆分仍拒绝，非完整Java表格等价。 [范围](../SPLIT-TEXT-TABLES.md)、[验证](../verification/increment-232-split-table.json)。

231产品提交 `fc449855206312b7c65a6a02fef87730ac35b6d4`；[追加记录](../verification/increment-231-completion.json)含同提交/SDK10.0.403/Linux两次非增量构建27发布文件原字节一致、26文件Git回读、6次提交后CLI检查（4份新旧PDF与新替换OFD逐字节相同）及7个已关闭临时目录回收。非冷启动或全模块验收。

231共享图片资源替换：按资源部件＋ID精确选择，完整解码PNG/JPEG后用独立新载荷替换，隔离共享旧路径和同ID遮蔽，保留坐标/模板/文字/旧载荷。6专项、1692全套、23发布检查通过；独立29CLI、10PDF页、12同后端零差及JPEG原始流保留通过。不是单对象图片编辑、脱敏或完整模块等价。 [范围](../IMAGE-RESOURCE-REPLACEMENT.md)、[验证](../verification/increment-231-image-replacement.json)。

230产品提交 `1991e192d346d8eab7ce730231036d43606fd7ba`；[追加交付记录](../verification/increment-230-completion.json)记录同提交/SDK10.0.403/Linux两次非增量构建27文件字节一致、27文件Git回读、4份新旧PDF原字节回归、新CLI结构/PDF原文检查及11个已关闭临时目录回收。CLI随机DocID使原整包字节比较失败，原失败保留；不改产品ID语义或视觉阈值。非冷启动/跨平台验收。

230显式简单整形段落：按实际liga/GPOS/legacy kern字形换行、逐行重新整形并分页，保留簇、源文字及预算。6专项、1686全套、23发布检查通过；独立16行、38CLI、15PDF页及18同后端零差通过。复杂整形、富文本/表格整形仍未实现。 [范围](../SHAPED-PARAGRAPHS.md)、[证据](../verification/increment-230-shaped-flow.json)。

229产品提交 `96124947547c40abd0c8ec494b261936e5b3c8a7`；[追加交付记录](../verification/increment-229-completion.json)含同提交/SDK/Linux两次非增量构建27文件原字节一致、23文件Git回读、4次新旧CLI字节回归及本轮临时回收；非冷启动或全模块验收。

229目录XML原子刷新：按规范目录选择缓存子树，未选文档/根元数据保持原字节与待提交状态；选中条目异常则整批不提交，全局预算不重置。6专项、1680全套、23普通发布检查通过；独立23CLI、18PDF页、20同后端零差。非完整文件系统容器等价。 [范围](../DIRECTORY-XML-FLUSH.md)、[证据](../verification/increment-229-directory-flush.json)。

228产品提交`4a532a7bc219374e71647b1e3674e14a07842f5b`；[追加交付记录](../verification/increment-228-completion.json)含同提交/SDK/Linux27文件字节复现、37文件Git回读、4次真实CLI字节回归和12个已关闭临时目录守卫清理。

当前产品：228批注随纸幅等比缩放：现有矩形、图片/文字Watermark、实色Path/Highlight及透明分组与正文一起变换。修复冗余裁剪导致的新视觉差异；62CLI、22PDF页、33同后端零差通过，初始12项失败保留。非任意注释或完整Java等价。 [范围](../ANNOTATION-PAGE-FIT.md)、[证据](../verification/increment-228-annotation-fit.json)。

227产品提交`f642850cc3c80f5dd39a39a15765761a11ed2d5f`；[追加交付记录](../verification/increment-227-completion.json)记录27发布文件同提交/SDK/Linux字节复现、27文件Git回读、4次样例字节回归及6个本轮临时目录守卫回收。

此前227产品：227静态SVG对象链接显式省略：已验证的正文/PageBlock/重复模板内部CLICK链接可生成同样外观，并记录省略数量；书签省略仍是单独选项。1668全套、7专项、23发布检查、58CLI、20PDF页及30同后端零差通过。不是交互SVG，未知/外部动作仍拒绝。 [范围](../SVG-OBJECT-LINK-OMISSION.md)、[证据](../verification/increment-227-svg-object-links.json)。

此前226产品提交 `efe42f6e6caec4c250d438f0e81fbd401b2c207c`（[完成记录](../verification/increment-226-completion.json)）：226页面等比适配纸张：FitPage/fit-page使文字、图片、描边、模板及导航一起缩放居中，旧裁剪视口保持。1661最终全套、7专项、23发布检查、36CLI和20PDF页通过；12同后端零差控制中11通过，RSVG裁剪145通道/max2仍失败，独立纯SVG复现同一带符号差值。非单位注释/显式Region变换仍拒绝，不是完整Java等价。 [范围](../PAGE-FIT.md)、[证据](../verification/increment-226-page-fit.json)。

此前225产品：225显式简单整形GPOS单字形定位，产品提交 `b7d372cc2d4d2300b328ced5030b987ba86a1b9d`；[完成记录](../verification/increment-225-completion.json)；[范围](../GPOS-SINGLE-POSITION.md)、[验证](../verification/increment-225-single-position.json)。1654全套、5专项通过；30组FontTools/HarfBuzz一致。
14上游模块：0完整、9部分、5待做。570主Java源码映射：0完整、212部分、358待做。**这些不是功能数量或完成率**，不能据此估计“还差百分之几”。源码清单以固定上游完整清单为分母；未开始模块不能漏计。

## 仓库结构

| 路径 | 职责 |
|---|---|
| `src/Ofdrw.Core` | 安全XML、几何、页面/资源/绘制对象、导航与元数据模型 |
| `src/Ofdrw.Packaging` | ZIP路径/预算、读取、目录、可变包草稿与Flush |
| `src/Ofdrw.Reader` | 多文档、资源/模板/Composite、源文字及元数据读取 |
| `src/Ofdrw.Font` | 有界SFNT/TTC、cmap/度量、glyf/CFF1轮廓、显式简单整形 |
| `src/Ofdrw.Imaging` | 原始托管PNG/JPEG/BMP/GIF/TIFF相关编解码 |
| `src/Ofdrw.Graphics` | 有界原生栅格预览、绘制/裁剪 |
| `src/Ofdrw.Writer` | 固定页面、字体/图片、文字/字形、导航/附件写出 |
| `src/Ofdrw.Layout` | Canvas、段落、富文本、图片、表格、分页与页眉页脚适配 |
| `src/Ofdrw.Converter` | PDF/SVG、图片页导入、PNG/BMP/JPEG页导出及有界HTML等 |
| `src/Ofdrw.Tool` | 无签名文档编辑/合并、替换/导航、归档预检、未认证摘要比较 |
| `samples/Ofdrw.Cli` | 实际命令入口；以 Program.cs 的解析逻辑为准 |
| `tests/Ofdrw.Tests` | 独立测试程序及跟踪的小型 Fixtures |
| `tests/reference` / `scripts` | 自生成参考、独立工具与验收脚本；不是产品依赖 |
| `samples/documents` / `docs/verification` | 入库样例与紧凑工程证据；不会包含全部旧云盘资产 |
| `docs/inventory` | 固定上游模块/文件/许可和行为映射 |

## 按上游14模块核对

| 模块/状态 | 当前可用范围（均有界） | 主要尚未实现或未达到等价的部分 |
|---|---|---|
| core / Partial | 文档页区、文字/路径/图片、资源、模板/Composite、裁剪/样式、部分注释/导航/附件/权限声明 | 完整schema/API、全部动作和注释类型、任意颜色/绘制/扩展语义；声明权限不是DRM |
| pkg / Partial | 安全ZIP、目录查看、原始部件导入导出、可变草稿、显式活XML缓存/局部内存刷新及整体Flush | Java父子目录对象身份/修改、文件系统dirty flush等完整容器行为；仍有内存缓存，流I/O可能部分写出 |
| layout / Partial | 单列段落、显式ccmp/liga/kern及有界多字形簇原子换行、显式UVS普通/富文本/表格、图片、表格内容与有界跨行跨列、显式超高文本行分段、重复表头、分页控制、页眉页脚/总页数、Canvas | 复杂排版/复杂整形、浮动多栏、通用事件/回调及任意表格等价；表格为显式.NET适配，不能虚称上游完整Table |
| font / Partial | SFNT/TTC选面、精确名称、cmap4/6/10/12/13及显式cmap14 UVS、glyf/CFF1、显式ccmp（GSUB1/2/4/extension7）、liga/GPOS single+pair及legacy kern；单标量/不等计数完整源簇的名义横向多字形输出 | 等计数多源簇、非名义多字形定位、locl/marks/双向/复杂脚本、跨span序列、变量字体、真正彩色字形、通用子集化和系统发现等；不能静默换字体 |
| full / Pending | 无完整聚合模块等价 | 依赖齐备后的.NET聚合分发设计；不要发布空壳包冒充完成 |
| reader / Partial | 元数据、多文档、资源作用域、模板/Composite、源文字/区域/关键词、部分注释附件 | 多源多字形簇的逐字符区域坐标、完整阅读器/资源与外观组合、印章文档、所有编码/交互语义；源文字不是OCR、可见字形或脱敏 |
| sign / Partial | 签名声明/引用读取、明确SHA256或SM3的未认证摘要比较 | 密码学签名/验签、CMS/SES/信任链/时间/印章；始终NOT_VERIFIED |
| gv / Pending | .NET已有自身0.1.0程序集配置 | 上游GlobalVar全局版本语义未等价；上游Maven/GlobalVar历史版本不一致，不混称 |
| gm / Pending | Tool中的有限SM3摘要；SES v1/v4/v5印章/签章只读DER结构解析（285/286/287，不透明证书/签名/时间戳，不验签）；X.509证书只读DER结构解析（288，RFC 5280，不透明公钥/签名/参数/扩展，不验签）；SM4分组密码有界托管原语（289，GB/T 32907裸块+CBC/PKCS#7，附录A单块与100万次迭代KAT匹配，仅原语非文档加解密）；SM2数字签名有界托管原语（290，GB/T 32918 sm2p256v1 SM2-with-SM3签名/验签，A.2标准KAT匹配+OpenSSL 3.5.9双向互操作，仅原语非文档验签）；SM2公钥加密有界托管原语（291，GB/T 32918.4 sm2p256v1 C1C3C2加解密，固定nonce示例向量KAT匹配+OpenSSL 3.5.9双向互操作，仅裸原语非文档加解密容器/ASN.1封装）；SM2Cipher ASN.1结构封装（292，GB/T 35276-2017 7.2 SEQUENCE解析/构建并与裸C1C3C2双向转换，新增DerWriter，纯结构层NOT_VERIFIED非加解密原语/文档容器）；GB/T 35275 SignedData/ContentInfo只读DER结构解析（293，8.1 SignedData/6.10 ContentInfo，不透明原文/encryptedDigest/证书/CRL仅长度+SHA-256，同时接受GM与PKCS#7/CMS OID做OpenSSL CMS互操作，纯结构层NOT_VERIFIED非验签/证书链/签名容器）；GB/T 35275 SignedData写入路径（294，SignedDataBuilder镜像上游signedData/sm2Signer装配ContentInfo信封与293只读布局一致，逐字节复现293 KAT 482字节DER+独立Python按规范重算，固定GM OID sm3/sm2Sign/附着content/[0]IMPLICIT证书签名者在前/每签名者一个SignerInfo/issuer与serial原样拷贝/插入序SET，DerWriter扩展Set/Oid/ExplicitTag/ImplicitSet，纯结构装配NOT_VERIFIED非签名生成验签/证书链/签名容器）；GB/T 35275 SignedData验证容器（295，SignedDataVerifier镜像GBT35275Validate主约定，SM3摘要+SM2签名一致性验证，CertificateTrustStatus恒NOT_VERIFIED非证书链信任）；GB/T 35275 SignedData签名生产容器（296，SignedDataSigner镜像GBT35275DSContainer.sign，295生产侧对偶，仅合成私钥签名生产NOT_VERIFIED非证书链信任）；SES v4/v5印章/签章结构写入路径（297，SesStructureBuilder镜像上游toASN1Primitive，逐字节复现286/287只读KAT+独立Python重算+OpenSSL asn1parse，纯结构装配NOT_VERIFIED非密码学/v1写入/签名容器）；均不代表本模块完成 | SM2密钥交换/包裹、SM3/SM4提供器与其他模式breadth、证书链/信任与ASN.1 breadth、GBT35275DSContainer/SignedValue签名容器读写、签名生成/验签、SES v1写入(只读模型有损)、OFD文档加解密容器、PEM/私钥加载及文档级验签/互操作验收 |
| converter / Partial | 可搜索PDF及显式多文档书签命名空间、静态SVG、原生预览、指定页序/导航、图像导入（含显式多页TIFF页链）、图片快照、有限HTML | PDF输入转换、任意ICC/字体/绘制格式、完整HTML显示、PDF/UA与完整外观/交互保真；多项严格视觉差异未关 |
| crypto / Pending | 289已在Tool交付SM4/CBC/PKCS#7原语、290已交付SM2签名原语、291已交付SM2加密C1C3C2裸原语、292已交付SM2Cipher ASN.1结构封装、298已交付OFD FEK包装/解包密码原语、299已交付decryptseed.dat结构读写、300已交付Encryptions.xml结构读写、301已交付entriesmap.dat结构读写、302已交付`OfdDocumentCrypto`（`OFDEncryptor`/`OFDDecryptor`容器编排：SM4-CBC包加密、1.1.1口令与1.1.2证书多接收者、链式`Relative`多层、每条目`DecryptSeedLoc`覆盖、无密钥`Inspect`及CLI `encrypt-ofd`/`decrypt-ofd`/`inspect-encrypted-ofd`） | 加密完整性保护（`GMProtectSigner`/`OFDIntegrity`/`ProtectSigner`）、证书链信任与PEM/PKCS#12加载 |
| tool / Partial | unsigned页选择/复制/移动/删除/旋转/裁剪/叠加、对象编辑、替换、元数据/导航/附件及显式跨来源附件ID/书签命名空间等 | 通用复杂内容编辑、全部上下文/图引用保真与任意变换；带签/受限/歧义情况保持明确拒绝 |
| graphics2d / Pending | .NET已有有界Canvas，不等于Java AWT模块 | 完整Graphics2D录制、字体测量、compositing、任意paint/stroke和平台行为 |
| archive / Partial | 23规则ID的有界只读预检 | 不是完整OFD-A认证；完整展开、位置/可见性、修复转换、字体/ICC/多媒体等规则依赖和正式互操作仍缺 |

“未实现”与“未验证”不同：上述缺口需要代码/设计；Windows/macOS、GUI/受限HTML显示、PDF/UA、广泛厂商互操作和远端CI状态等缺少实际验收证据，不能仅补文档便称支持。已有实现的严格比较失败另见 [KNOWN-ISSUES.md](KNOWN-ISSUES.md)。

此前216补齐显式Unicode异体字序列及SVG整TextCode单字形簇，见 [UNICODE-VARIATIONS.md](../UNICODE-VARIATIONS.md)。固定Java格式14为忽略，因此这是明确的.NET规范扩展。此前legacy kern和完整行BMP RLE保持；不提升任何模块为Complete。详见 [LEGACY-KERN.md](../LEGACY-KERN.md)、[BMP-RLE.md](../BMP-RLE.md)。原生/PDF/SVG共享图片解码，但“同后端控制通过”不证明各后端输出像素互相一致。

此前217：[显式UVS段落流](../VARIATION-FLOW.md)通过1611全套、4专项、23发布检查；独立FontTools8行两页、49CLI、16PDF页及24同后端零差对照。按选中字形度量，基础字与选择符不拆行，原文保留；普通无选择符路径字节不变。复杂整形与完整Java布局仍待做；富文本/表格UVS后来由220显式接入。旧216/215/214独立参考结果继承，本轮未重跑；未改冷启动/平台/视觉失败判定。

此前218：[完整多页TIFF导入](../MULTIPAGE-TIFF.md)连接扫描件解码、OFD写出、PDF/SVG/原生预览和编辑合并。1616全套、5专项、23发布检查通过；Pillow12页、78CLI、40PDF页实际RGB流、42同后端零差。默认单页API不变，支持链中逐页已有条带codec和方向；SubIFDs、共享重叠数据、BigTIFF/tiles/ICC/alpha仍拒绝，非OCR或完整Java等价。旧独立视觉失败继承，本轮未重跑；不改变平台/冷启动/CI未知边界。

此前219：[附件命名空间合并](../ATTACHMENT-MERGE.md)使独立文档相同附件ID能完整合并，保留原载荷与其余元数据并返回首次贡献来源映射；默认严格冲突拒绝保持。1621全套、5专项、23普通发布检查、24真实CLI、9页PDF正文/附件原流及14同后端零差通过。纯元数据附件可合并但PDF仍拒绝虚构载荷；附件内部引用不重写，GotoA/签名/权限等拒绝和同名书签边界保持。独立工具核验及主会话审查，不声称第二位AI审查。未提升模块或文件状态。

此前220：[异体字富文本与表格](../RICH-VARIATIONS.md)把已声明cmap14选择接到共享rich flow；普通/盒式/定位、表格Spans/Content及有界跨度保持字形和原文。1627全套、6专项、23普通发布检查通过；FontTools独立5行/2页及150对象236簇核验，97CLI、42PDF页和63同后端零差通过。默认关闭，序列必须在同一span；复杂整形、跨span自动合并、无字体序列推断与全Java等价仍未支持。旧独立失败继承，不重分类平台/冷启动/CI。

此前221：[书签命名空间合并](../BOOKMARK-MERGE.md)解决成套表单同名书签冲突，原始目录标题与作用域跳转保留，现有链接转为正确直接目标，支持重复页和显式附件命名空间组合。1632全套、5专项、23普通发布检查通过；独立23CLI、16PDF页名字树/目录/页链接及12同后端零差通过。默认拒绝保持，缺失目标和未知动作不丢弃；不是任意图引用、外部动作或完整Java等价。

此前222：[活XML缓存](../LIVE-XML-CACHE.md)提供同部件活对象身份、保留未变XML原字节、显式局部/整批提交与源替换冲突检测。1638全套、6专项、23普通发布检查通过；25CLI、14PDF页和16同后端零差通过。不是自动OFD图修复或重新排版，不自动Flush/Dispose写入；原快照API保持，完整Java容器仍未等价。

此前223：[多文档PDF导航](../PDF-SCOPED-NAVIGATION.md)使同包多文档的同名书签可显式导出，名字前缀使用原文档序号，嵌套目录/页内链接仍按来源解析。1644全套、6专项、23普通发布检查通过；独立18CLI、35PDF页和19同Cairo后端零差。默认冲突与缺失目标拒绝保持；不是任意交互、Java等价或跨后端视觉通过。

225支持所选kern特性SinglePos1/2及type9扩展，处理sole/final glyph，保持零值匹配和pair推进语义。不是上下文/marks或通用字体引擎。实际验收及未验边界见当前交接。
