# Increment82：有界自定义标引 XML 与显式 PDF 保全

本轮按固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/customTags/CustomTag.java`、`CustomTags.java` 和 Document.CustomTags 指针移植。标引是与版式图元分离的业务数据，可能引用原图元 ID；不是可视注释、签名或 PDF/UA 结构标签。TypeID 是类型标识而非唯一图元ID，目录顺序和重复TypeID均保留。

Core有界模型支持TypeID、可选NameSpace、FileLoc及SchemaLoc；必填字段/已知命名空间/重复指针/未知字段及XML混合文本严格检查。仅XML四空白可作为结构空白；路径只去XML四空白，保留真实文件名中的其他Unicode。TypeID保留原属性字面值，immutable API不冒充Java可变setter的完整语义。实际原Java14项getter/缺省/trim/重复/空值控制见`verification/increment-82-original-java.json`，源阶段编译固定原代码，不是完整读取器/Schema或转换对照，fresh恢复不重复Java控制。

Reader.GetCustomTags只读取有界目录和成员长度，不打开业务载荷；FileLoc/SchemaLoc相对目录文件所在目录解析，也接受规范包内绝对引用。URI/驱动器/反斜线/根外路径不访问；证书/密钥后缀的载荷路径拒绝。ReadCustomTag以一基条目号返回**原始字节**，先做实际ZIP CRC和有界XML解析，支持UTF8/UTF16及原换行、BOM。Schema也是原XML，不编译、不校验、不解析import/include、不获取外部地址。可含任意业务命名空间和未解释内容；不据此承诺其语义或可信度，也不声称绝不会遇到XML中内嵌的任意数据。

默认全reader最多64条、不同XML成员累计16MiB；业务part2MiB／Schema256KiB、目录512KiB／4096节点，载荷20000节点／深度32，读取累计64MiB。DTD/外部实体拒绝，XmlResolver=null；XMLXInclude／stylesheet／XSD属性不执行。元数据读取不等于载荷有效，故CRC损坏可先被inspect列出，但提取或PDF保全必须明确失败。签名输入不支持；内容提取、更新和转换还要求现有声明权限不受限制。

OfdCustomTagsEditor对单个无签、无权限限制、canonical2016文档做手术式更新：复制现有成员，仅重写Document.xml并新增独占安全目录内的索引／SHA256命名XML。不更改任何页、图元、资源ID、DocID或页序；重复载荷共享新成员，旧索引和未引用载荷保留，**清空目录不是脱敏/擦除**。Document.xml载荷或Schema别名拒绝，防止重写文档时改坏同名业务数据。字节/part总量受64MiB/10000及新增XML16MiB限制，路径前缀选择有界并避免平方扫描。输入数组长度在复制前检查，之后own snapshot验证。失败没有部分包或覆盖输出。

通用页面编辑／文字映射／合并仍拒绝带CustomTags的输入；本轮不猜测或重绑定任意业务XML中的页/图元ID。调用者若明确清除活动标引指针，可继续已支持编辑合并，但历史载荷仍可能留在包内。单独的被支持声明编辑器没有默认扩张兼容范围，未支持组合继续拒绝。

PDF通过新`PdfExportOptions`和`BuildWithOptions`／`WriteWithOptions`，或CLI `--embed-custom-tags`显式保全业务XML。旧Build/Write二进制签名保留，避免破坏旧消费者。默认遇CustomTags拒绝；普通附件仍需独立`--embed-attachments`。XML与Schema作为被动EmbeddedFile进入标准Names/EmbeddedFiles，附私有OfdCustomTag元数据记录原TypeID/NameSpace/位置/序号/角色，`OFDIdsReboundToPDF=false`。不创建StructTree、动作、PDF/UA、Schema验证或PDF图元ID链接。普通附件128、custom文件128、合计256；共享原始流，累计不同字节32MiB、合计元数据256Ki字符。外部系统可独立取回原字节，不能据附件存在推断业务语义被转换。

CLI：`inspect-custom-tags source.ofd [一基文档号]`；`extract-custom-tag source.ofd 一基条目号 new.xml [一基文档号] [--schema]`；`edit-custom-tags plan.json new.ofd source.ofd [显式XML文件...]`。目录计划整个替换，条目文件索引一基；未知/重复/坏Unicode/索引/目录结构先于源文件拒绝。最多16个显式文件、计划/inspection输出1MiB；只读显式路径，不隐含读取schema引用。输出CreateNew，提取和PDF均先验证再落地。空entries清空指针，不删除原载荷。

[自生成中文2/2/2/2/3/5页样例](../samples/documents/custom-tags/README.md)包含普通附件、重复TypeID、共享XML、UTF16 Schema及原图元ID。15条实际命令/15输出SHA可重放。当前完整流程51次（24次预期拒绝），pypdf取回3/4项XML及普通附件逐字节准确，2组原生与4组Cairo/Splash同后端像素零差、文字/页面一致；清除后旋转复制/合并实际可用。独立消费者33API/9CLI/4PDF-EF控制通过。771项单测包括跨文档64项、16MiB独立资源及64MiB累计读取耗尽、恶意XML/路径/别名/CRC等。最初审查发现的四项边界均已修正并实测，原失败审查、探针API误用和pypdf布尔oracle错误保留，不改原视觉门槛。

仅两个CustomTags源码映射Pending→Partial，570个主Java源文件163Partial/407Pending/0Complete；14实际模块0Complete/8Partial/6Pending，非完成率。其余core/reader/tool/converter已有Partial扩展行为不另计完成。完整业务Schema/ID语义、跨编辑重绑定、完整API/归档/转换/字体/布局及密码学签章仍未完成。摘要功能始终NOT_VERIFIED。旧TIFF14、GIF20/80控制、PackBits13/9、Splash等失败和原容差保留。仅Linux x64/SDK10.0.403/runtime10.0.14实测；Win/mac/GUI附件点击/PDFUA未验。MIT、实际Apache来源NOTICE、OFL保留，无新运行时库或Java服务，不读真实密钥/证书或HanXing。
