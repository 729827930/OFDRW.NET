# Increment79：文档初始视图与真实 PDF Catalog

本轮依据固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/.../doc/vpreferences/CT_VPreferences.java`、PageMode/PageLayout/TabDisplay 和 zoom/ZoomScale/ZoomMode/Zoom 七个主源码，补齐原先未覆盖的常见文档节点。选择理由是 reader 和工具对带此节点的文档原先缺少模型或明确拒绝，而它可贯通真实多页表单的保存、编辑和 PDF 初始阅读设置。

`OfdViewPreferences` 为有界不可变快照，`OfdDocument.ViewPreferences`、`FixedDocumentBuilder.ViewPreferences` 与 `OfdReader.GetViewPreferences` 提供实际读写。`OfdViewPreferencesEditor` 在单个规范命名空间、无签且有效无限制 Permissions 的源上新增、替换或显式清除 UI 提示；其他包成员原字节不变。未知文档语义、别名 Document.xml 的附件、多文档、带签、CRC 和资源超限继续拒绝。`inspect-view` 用一基文档号，`edit-view` 完整严格 JSON 校验在读取源前完成。清除 UI 提示不放宽权限声明。

原七类实际编译执行32项 getter 控制，加18项 Unicode 大小写控制。CT 缺省布局是 OneColumn，但独立枚举 factory(null) 是 OnePage，不混淆；布局/模式 ASCII trim 且大小写兼容，非空 TabDisplay 不 trim，布尔按原串，ZoomMode 严格原串。ASCII 枚举目标还按原 Java 支持 dotted/dotless I、long S、Kelvin K 的等长大小写映射；不是通用 Unicode 归一化。保留原枚举拼写 `UseAttatchs`。GUI 未验，getter 对照不是整个上游应用兼容证明。

严格适配边界：XML最多64节点/8192字符/深度4，唯一已知字段、准确 QName、无额外属性或混合文本、有效 Unicode；Zoom/ZoomMode 互斥。只支持有限十进制缩放比0.01..64（不是百分数），拒绝 NaN、Infinity、负值、Java浮点后缀/十六进制形式；原 Java 更宽松，双节点时优先 Mode，产品明确拒绝歧义而不静默择一。PDF 单个 XML 字符串还受既有16383字符上限，重复视图 XML 总量最多1MiB；分别验证单项及聚合先于输出的拒绝。

PDF 映射依据原 OFD getter/注释、上游3.5倍率样例及可访问的第一方 [PDF 工具说明](https://www.coherentpdf.com/cpdfmanual/cpdfmanualch11.html)、[Adobe PDF API](https://opensource.adobe.com/dc-acrobat-sdk-docs/pdflsdk/apireference/PD_Layer/PDDoc.html)和 [PDF Association 规范勘误](https://pdf-issues.pdfa.org/32000-2-2020/clause12.html)。Adobe完整PDF下载请求被代理403拒绝，已停止该下载，未改代理/证书或重试同文件，也不把此文件称为亲读证据。

六个 OFD 布局写成 PDF SinglePage、OneColumn、TwoPageLeft/Right、TwoColumnLeft/Right；五种有等价名称的 PageMode 写成 UseNone、FullScreen、UseOutlines、UseThumbs、UseAttachments。三个 Hide 标志和 TabDisplay 写入 ViewerPreferences；DocTitle 没有源 Title 时回退文件名。Zoom 写成首实际导出页的内部 XYZ 数组，FitWidth/FitHeight 写成 FitH/FitV，坐标在归一化物理 MediaBox，Default 不强行指定目标。没有 JavaScript、Launch、URI 或其他外部动作，不启动 GUI 或网络。UseCustomTags、UseLayers、UseBookmarks 和 FitRect 没有此切片已验证的等价表达，PDF 明确拒绝。原声明以 `/OfdVPreferencesN` XML 元数据保留。

页面像素、内容、裁剪和用户显式渲染尺寸不由视图提示改变；这是被动 GUI 提示，不是约束执行。多个文档或导入上下文只有在声明都缺省，或都存在且有效值相等时可合并，保留首声明原词法。缺省与显式空声明也不盲目等同；冲突先失败，用户可以通过 edit-view 显式清除或对齐后再处理。这是更严格的无损子集，不宣称上游合并器整体等价。

[中文4/5/9页样例和九条实际命令](../samples/documents/view-preferences/README.md)包含可搜索矢量文字 PDF。`scripts/acceptance_view_preferences.py` 实际101调用含15次预期拒绝；独立 pypdf 检查20份 Catalog/源XML、首实际页、缩放和标题回退，九组原生及六组同后端 PDF 零像素差，三组完整页面/资源/编码与解码流图和 Unicode 顺序保持。不能由同后端对照推出全视觉等价。独立消费者另做42 API、8 PDF、6 CLI 控制，包含非零原点；它未独立逐跑所有六布局，主 workflow 已分别覆盖六布局，分别记录。

初版构建有局部变量重名，已修；第一份插入负例误用 CLI source=1（代表基底，合法得到8页），保留产物后改为实际额外源 source=2 验证真实冲突拒绝。新聚合预算测试先触发既有单字符串上限；保留失败并拆成单项拒绝与80个较小别名的聚合拒绝，未降低任何产品预算或视觉门槛。

整体仍是14模块0Complete/7Partial/7Pending；570个主Java源码文件映射151Partial/419Pending/0Complete。七个新映射有具体 API/行为证据而只标 Partial。原 TIFF14、GIF20/80隔离控制、PackBits Java13/Magick9、Splash3及更早视觉失败保持原输入/预期/门槛。Windows、macOS、GUI采用、PDF/UA、完整整形、真实签章和完整全库兼容未验。所有 SDK 与独审沿 env42、禁生成开发证书和已有 CLI Home；不操作认证、证书、系统权限或 HanXing。
