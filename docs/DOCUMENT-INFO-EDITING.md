# 保留原包的文档信息编辑

`OfdDocumentInfoEditor` 直接修改原 `OFD.xml/DocBody/DocInfo`，不重建页面。
现有 `OfdEditor.SetMetadata` 走页面编辑/重建流程并更新 DocID/ModDate；这个新适配器
适用于只改标题、作者等信息，同时保留原身份、日期和不透明伴随资料的场景。

支持六个文本字段 `Title/Author/Subject/Abstract/Creator/CreatorVersion` 及有序
`Keywords`。`SetText(field, null)` 删除可选元素，`""` 保留空元素；
`SetKeywords(null)` 删除容器，`[]` 保留空容器。关键词的顺序、重复项、空字符串、
空白、合法 Unicode 和语义 CR 不丢弃。没有指定的字段保持。

API `Patch(fields, replaceKeywords, keywords)` 将一组修改作为一个提案，检查最终
聚合限制后一次提交，与字典/JSON 属性顺序无关。`replaceKeywords=false` 不修改
关键词；设为 true 时，null 表示删除。失败操作计费但不破坏先前成功状态。
输入字符串和集合已做受限快照；`Info` 提供当前不可变元数据视图，`Build()` 返回新包。

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/info-published
/tmp/info-published/Ofdrw.Cli edit-document-info samples/documents/document-info/edit.json /tmp/info-edited.ofd samples/documents/document-info/before.ofd
/tmp/info-published/Ofdrw.Cli convert-pdf /tmp/info-edited.ofd /tmp/info-edited.pdf --flatten-annotations --embed-attachments --embed-custom-tags
```

计划使用严格的大小写字段，例如：

```json
{"expectedDocId":"original-id","changes":{"title":"中文标题","author":null,"keywords":["表单","","表单"]}}
```

`expectedDocId` 必须与输入逻辑 DocID 精确相等，它不是包 SHA 或文件版本锁。
`changes` 至少一项，缺省字段不改。未知/重复字段、错误类型、非字符串关键词、
错误 ID、已有输出均明确拒绝。完成包和有界响应生成后才原子写入新文件。
没有原地覆盖，也不会自动更新日期或生成新 DocID；日期编辑不在本切片中。

所有其他原始 ZIP 部件内容逐字节保留。OFD.xml 会重新序列化，未选元素、属性和
语义文本保留，日期非补零文本不规范化；XML 引号、前缀表示等不承诺原始字节相等。
保留原身份是与上游单字段 setter 一致的显式选择，不证明文件来源或签名有效。
删除标题或关键词不是文档脱敏。

输入限规范 2016 命名空间、单无签章且不受限的 DocBody，以及现有有界页面/
导航/资源结构。重复字段、未知元素/属性、嵌套标量、Cover 等未实现路径字段拒绝。
若 OFD.xml 同时被用作页面/模板/资源、隐藏字体图片 ICC 载荷、附件、业务 XML/
schema 或注释索引/外观，拒绝修改；不会隐式改写另一角色的数据。
注释只检查指向路径，不解码外观或字体；原来缺失的字体仍缺失，后续渲染可继续拒绝。

上限：256 次操作、32768 个元数据 UTF16 码元、每标量 4096（Abstract 为 16384）、
128 个关键词、每词 4096、根 XML 1 MiB、包 64 MiB/10000 部件、1000 页/1024 模板。
累计输入工作默认 128 Mi 单位，含输入字节/复制/序列化字节及尝试的 UTF16 码元；
这不是全部 Reader I/O、CPU 或峰值内存计量。API 限制只能降低，序列化和完成包
读取在相关工作前计费。CLI JSON 最多 256 KiB，响应最多 2 MiB。

固定上游依据是 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-core/.../ofd/docInfo/CT_DocInfo.java`：`setTile`（原上游拼写）、`setAuthor`、
`setSubject`、`setAbstract`、`setCreator`、`setCreatorVersion` 和 `setKeywords`。
这是有界原包保留适配器，不是完整 Java 可变 API 或模块等价。无新增运行时依赖；
根 MIT、实际 Apache 来源 NOTICE 和样例字体 OFL/COPYRIGHT 各自保持。

`DocumentInfoEditorTests` 检查原部件/日期/身份、空值、预算、别名、组合编辑和
顺序无关的最终聚合验证。`tests/reference/document_info_probe.py` 使用真实发布
CLI 和两页中文文件，以 ZIP/CRC/XML、原 Java getters、pypdf 完整 DocInfo 语义树、
Unicode/导航/附件以及原生/Cairo/Splash 比较。像素门槛是同一后端修改前后整页零差；
不把它解释为不同后端相互等价。未嵌入字体也可编辑元数据，随后渲染仍明确拒绝。

旧视觉失败与原门槛、签名 NOT_VERIFIED、复杂整形及 Windows/macOS、GUI、PDF/UA、
广泛互操作未验范围不变。HTML 管理员限制未绕过，本地链不推送。14 模块与 570
主源码映射仍为 0 Complete/9 Partial/5 Pending 和 0 Complete/204 Partial/366 Pending，
不代表功能完成率。
