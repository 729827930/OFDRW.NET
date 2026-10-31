# Increment81：有界整码文字映射与批量原子替换

从固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-layout/.../DocContentReplace.java` 选择实际替换链：`ContentExtractor` 遍历指定主页面及递归 PageBlock，逐个 TextCode 用完整旧文字查 Map。不是子串、正则或跨码关键词替换；不重复扫描新文字，大小写和 Unicode 不规范化。原 Java `oldText.trim().length()>0` 跳过 ASCII<=U+0020 的全空白码，U+3000不属于该trim。未命中的码保持原内容和间距。

现在 `OfdEditor.ReplaceTextMap` 接受 ordinal 字符串映射、可选当前一基页号集合、`requireEveryKey` 和 `TextMapLimits`。原生顺序内的每个码精确查一次表；重复页面拒绝，缺省扫描当前全部页面，空映射／空选择有明确定义。返回实际匹配码数／对象数／页数及未命中键。`requireEveryKey` 无法满足时整批拒绝。相同映射键只能一次，无隐含级联。空替换保留 TextCode 锚点，不伪造空格占位。

沿既有嵌入字体 cmap/hmtx／轮廓度量，只有命中的码重新计算 DeltaX并做保守 ink/advance Boundary 与变换后 viewport fit检查；未命中的 XML 节点及 DeltaX、注释节点、可选X/Y继承不重建。对象/页/资源/绘制顺序、模板和已支持注释通过现有编辑链保存。扫描范围只限**当前输入原主页面**，包括嵌套 PageBlock，不替换模板、Composite内部资源或独立注释文字。以前编辑已物化的模板在重开后属于普通主页面，不能承诺其旧模板身份仍然存在。

有明确拒绝：单对象首码必须有X/Y，无DeltaY／CGTransform／未移植text属性，填充非描边、ReadDirection0；新文字仅已支持的无整形 Latin/Han，必须使用正确的嵌入字体，缺字、许可限制、溢出都拒绝。没有自动系统字体替代、换字形映射、缩放、缩字、换行或重新排版。当前编辑器中已做文字替换的页面或混合pieces，须先Build/reopen，避免对旧source隐含级联；旋转/复制等已支持组合可按原有边界使用。

整批通过私有暂存 editor 验证后才提交页、操作／字体记账。晚缺字、required miss、后页失败或资源预算失败不会部分改动原editor。**这一原子性不声称共享reader解析缓存或累计资源工作计数回滚**。底层reader、字体和合并仍保留原预算；默认map256项／键值合计65536 UTF16字符、扫描100000对象／4Mi字符、最多4096命中码／1Mi新字符；单对象替换文字4096及editor10000操作／1M工作等原限制也适用。CLI计划1MiB、结果JSON1MiB，未知／重复字段、坏Unicode、无效页号／文档号／日期先拒绝，再打开源文件。所有输出仍CreateNew，失败不覆盖。

`map-text plan.json new.ofd source.ofd` 输出所选输入文档的一份新文档，不隐含保留其他DocBody；JSON明确回报SourceDocumentNumber和单选文档scope。多文档中的同ID/字体ID按文档解析。带签、限制性Permissions仍拒绝，不因文字替换而伪保签名或放宽权限；删字／改字不属于脱敏。

实际原 Java9项源阶段观察见 `verification/increment-81-original-java.json`：精确／非级联、空白、大小写、未命中间距、模板不属于主页面提取及空值／重复调用。编译使用固定原源码和既有项目内已核public测试classpath；不访问被拒私有Maven目录，不下载依赖。原Java的null value跳过、原editor内重复调用、默认字体／CGTransform回调不被冒称等价；本实现null拒绝、需物化重开且无fallback。成品不依赖Java。

真实中文2／2／3／5页样例包含模板、矢量、图像、多个TextCode和非均匀原间距：[样例](../samples/documents/text-maps/README.md)。独立FontTools hmtx构造对照、原生精确像素、Cairo/Splash同后端零差、pypdf Unicode/版面与注释、多文档、递归PageBlock、重开后替换和CreateNew/坏计划拒绝均实测。原始60次流程保留，最终加递归控制为63次（20次预期拒绝）；4组原生、6组独立PDF后端零差，独立消费者38API／8CLI／1PDF。11条样例命令／12项原字节hash可重放。起初3项单测失败是拒绝辅助器漏捕InvalidDataException，原日志保留，修正后761项通过；独立harness原模板物化oracle错误和Java探针方法名错误同样保留，不改产品/阈值来凑通过。

覆盖只把DocContentReplace一个源码映射Pending→Partial：570个主Java源码文件161Partial／409Pending／0Complete；14模块0Complete／8Partial／6Pending，不是完整率。迁移概览此前顶部107旧计数和sign Pending已按实际inventory更正，历史增量段保留。上游完整mutable API、回调／任意filter、完整布局/编辑/字体/转换/密码学签章仍未完成。第80轮摘要始终NOT_VERIFIED；TIFF14、GIF20/80控制、PackBits Java13/Magick9、Splash等旧失败和容差不变。只验Debian13/Linux x64、SDK10.0.403/runtime10.0.14；Windows/macOS/GUI/PDFUA/完整整形未验。MIT、实际Apache来源NOTICE及OFL均保留，无新运行时依赖/第三方字体。

清单绑定审计另修正29项已为Partial的元数据：第78–80轮缺失canonical target/evidence、旧符号名误填文件路径、证据说明误列test_functions。目标均核对实际代码/测试，审计脚本未改，最终161项Partial绑定均通过；这不额外增加实现数或完成模块。原失败审计报告保留。
