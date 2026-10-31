# Increment80：只读签名范围与未认证原始字节摘要比对

本轮从固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 core/signatures 中 Signatures、索引Signature、SigType、range/Reference、range/References、sig/Provider、sig/Signature、sig/SignedInfo，以及 ofdrw-sign/.../verify/OFDValidator.java 的 **private checkFileIntegrity** 选择有限实际迁移。没有移植完整验证器，也没有新的密码库或真正签名能力。目标是能独立定位受声明引用的包内字节变化，推进尚未覆盖的sign模块基础。

`OfdSignatureIndex`、`OfdSignatureDescription`、`OfdSignatureReferences` 只读解析准确的声明结构并保存隔离 XML 快照；`OfdReader.ReadSignatureMetadata` 以包作用域解析索引、BaseLoc、SignedValue，读取 XML-named 声明文件及非内容的长度元数据。Provider/日期/方法只当未认证文本，Seal/StampAnnot/Parameters/ExtendData 留作未解释元数据，不解码或信任。不会主动打开声明 SignedValue 载荷、访问证书／密钥存储；不受信 XML 本身可能内嵌任意内容，因此不宣传“绝不接触任何证书字节”。元数据自身和交叉别名会拒绝，未知字段／命名空间／混合文本／重复项／路径逃逸亦拒绝。

原 Java33项独立控制确认：References.CheckMethod 未写时 getter 是 null，而 CheckMethod enum 的 MD5注释不代表 getter 自动补值。Basic Base64 接受合法无padding，拒内部空白和坏padding。SigType缺省Seal，ASCII trim与Unicode大小写兼容。ST_Loc getter自身宽松，产品额外要求 FileRef 为规范绝对包路径，ID为有界NCName。原validator逐文件流式计算**原始文件字节**并digest/reset，没有 XML规范化；本实现经既有CRC检查后读取有界原始成员字节。对照仅源阶段原Java实测，不宣称整个Java验证流程已复现。

实际功能 `ReferenceDigestComparer` 实现在 Ofdrw.Tool：外部清单仅无签源，或单文档已声明签名中的References；拒 Relative／基签名链和对声明SignedValue的引用。只接受明确 SHA256／SHA-256且32字节期望值；其他别名、大小写、缺省、SM3、SHA1、MD5拒绝，不偷偷换算法。所有清单／方法／路径／重复／长度预算预先完成后，才读取资源计算摘要；同一路径跨声明可重用实际hash，按声明次数累计工作量，不能靠重复资源放大预算。已知证书／密钥扩展路径不读。PackagePath仅在包内作用，URI、反斜线、逃逸、非规范绝对引用或重复同清单路径拒绝。

边界：默认64签名（可至128）、每项4096refs／总8192（可至16384）；声明part默认2MiB、累计16MiB、100000累计XML节点；References自有20000节点／1Mi字符，完整description25000节点／2Mi字符／深度16。摘要默认单part16MiB、唯一输入64MiB、声明工作128MiB；CLI最终JSON最多4MiB。空文件可正常hash，不匹配仍是完整报告；缺资源或CRC错误是失败，不伪造不匹配成功。

CLI `inspect-signatures`（明确一基文档号）、`compare-reference-digests` 和 `compare-signature-reference-digests` 均不返回签名有效。比较的scope以 UNAUTHENTICATED 开始，`CryptographicSignatureStatus` 永远 `NOT_VERIFIED`。匹配exit0、不匹配exit2输出差异；不支持／损坏exit1且没有成功stdout。摘要相同不证明清单被保护、引用覆盖完整、签名值正确、签章／时间戳／证书链／签名者身份可信。

[真实无签中文4/5/9页样例](../samples/documents/reference-digests/README.md)及外部清单完全不含真实签名值、证书或密钥。十一条命令／十一项输出hash可重放。43次完整workflow含22次预期拒绝和2次预期不匹配，Python逐项验证SHA256，XML同infoset但不同原字节必不匹配；同时改内容和重写未认证清单后仍明确NOT_VERIFIED。测试内声明使用明确非密码学纯文本载荷，不是假装签名实现：故意破坏该载荷CRC，inspect和声明摘要比较仍通过，证明没有读取；真正被引用资源CRC坏则失败。原生三预览和三个PDF保持之前视图样例的原始像素／PDF字节一致。

独立消费者另运行28 API、9 CLI及Python SHA256，验证相同边界。带签编辑、原生显示、PDF及权限／视图编辑仍拒绝；不会用摘要比对“放行”。所有流是真实文件与发布CLI，无Java服务。源码编译期间的集合接口、测试括号／builder方法名和预期IOException测试夹具错误已修正并保留失败日志，没有降低安全或视觉门槛。

模块口径：14个上游模块仍0Complete，新增ofdrw-sign仅此私有方法子集为Partial，因此8Partial／6Pending。570个主Java源码文件映射160Partial／410Pending／0Complete；CheckMethod enum与真正签名容器／验证流程仍Pending，不能用九个映射或测试数算完成率。MIT版权、OFL字体及实际Apache来源NOTICE均保留。原TIFF14、GIF20/80控制、PackBits Java13/Magick9、Splash3和更早视觉差异维持原始门槛及已测版本归因。

剩余：密码学签名值／SES／CMS、SM2/SM3、证书链／撤销／信任／时间戳／Relative链、印章外观真实性、签名写入及完整验证器均未实现；未验Windows/macOS/GUI/PDFUA/完整整形，删除裁剪不是脱敏。所有SDK／独审沿env42、禁生成证书、既有CLIHome；不读真实SignedValue、证书／私钥，不操作账号／权限或HanXing。第79轮Adobe PDF下载403和此前私有Maven／进程访问拒绝均未重试或绕过。
