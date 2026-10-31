# Increment83：Unicode 纯文本导入与源文字导出

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `converter/ofdconverter/TextConverter.java` 和 `converter/export/TextExporter.java` 原来仍是 Pending。本轮以已有纯.NET布局、字体和读取器补实际 TXT→OFD→PDF／OFD→TXT 链；没有引入 Java 服务或新的第三方运行库。Converter增加对既有Layout项目的依赖，不增加程序集种类。

`TextConverter.Build(inputs, licensedFont, options, info)` 对每个显式输入按 CR/LF/CRLF 分行，一逻辑行一个实测段落。保留内部空行，终止换行不制造额外尾行；空文件不增加段落，所有输入均为空则明确拒绝。默认严格UTF8，可带UTF8 BOM；UTF16LE/BE必须有BOM。拒绝坏编码、UTF32、XML非法字符、无支持字体的字符和tab stops，不猜ANSI、不替换坏字节、不自动找系统字体。每行使用现有未整形Latin/Han布局，字号3mm、After0，其余现有Flow默认（含A4/20mm页边距/1.2最小行距）。长行真实换行分页；不是固定坐标demo，也不声称原始TXT字节可逆或复杂脚本支持。

公开结果返回FlowResult、各输入Encoding和逻辑行数。最多16输入、合计1MiB、10000逻辑行、显式字体16MiB（读取及复制前限制），再受现有Flow字符/页/行/字形/工作/输出预算约束。按缓存Count和索引有限快照，不信任可无限的IEnumerable枚举；输入及字体均私有化后使用。无指定DocInfo时，以字体、输入边界／原字节和几何／字号派生稳定DocID；这仅为确定性输出，不是身份真实性或密码学签章。

`TextConverter.ReadInput` 有界读取含nonseek流，不关闭调用者流；0配额只接受空输入。`TextExporter.Build/Write` 导出直接host／嵌套PageBlock的TextCode字面值，按源XML顺序，每code后固定一个LF，UTF8无BOM。零基页选择保留给定顺序和重复，null／空选择代表全部；CLI页号一基，默认文档1，可显式文档号。每次只导出选定文档，不声称保全其他DocBody。最多1000页选择、100000code及4MiB输出，非法页先整体拒绝，不像原Java静默跳过。stream写前完成全部验证，不关闭调用者；I/O故障不承诺任意流事务。文件以完整兄弟临时文件和CreateNew移动完成，不覆盖、不隐式创建目录。

导出是**源文字**，不是OCR、可见字形、视觉阅读顺序、模板／注释／Composite内部内容、原TXT字节恢复或脱敏。隐藏／裁剪字仍是源文字；页编辑／合并后依实际当前页顺序输出。声明限制仍拒绝。若已有Reader允许被动读取带签声明或CustomTags的正文，TextExporter仅导出文字，不读取、执行或认证签章／业务XML载荷；这不是保全型文档转换，不改变原有带签输入及活动CustomTags的编辑／合并／PDF拒绝边界。签名状态始终NOT_VERIFIED。

CLI：

```
convert-text licensed-font new.ofd utf-text.txt [more.txt...] [--page W H] [--size mm]
export-text source.ofd new.txt [pages1,2,...] [--document N]
```

未支持的编码/排版语义不静默改变输入。原Java有可变append/setPageSize/setFontSize/close及平台FileReader/PrintStream行为；本API是阶段式有界适配，大小非法不回退3、坏路径不静默忽略、编码/换行/资源/字体/输出所有权政策更明确。不能标成完整Java API等价。

实际源阶段编译固定原TextExporter、ContentExtractor及接口／异常类，使用项目内已有许可可核的Java参考classpath；12控制包含9个readLine边界及真实两页OFD导出：正常及2/1/2选择、非法页跳过。原Java正常导出与.NET相同源文件原字节一致，原close关闭输出而.NET Write保留调用者流；没有重跑原Java完整TextConverter默认字体排版。见`verification/increment-83-original-java.json`，fresh恢复不重复Java源控制，成品纯.NET。

验收：781项功能测试；52次真实CLI／工具调用（31次预期拒绝），中文3编码31逻辑行，标准7页、缩窄9页、旋转复制8页、合并15页。Python XML独立检查原字面值／页序／重复／文档作用域；FontTools核409进宽，pypdf核Unicode、页数与34个实际基线位置；原生/Cairo/Splash第一页面均非空，墨迹落在独立FontTools字形边界的一像素AA包围内（0越界）。这是有界几何验收，不是三后端逐像素全等。独立消费者25API/8CLI/3PDF控制通过，坏编码/Unicode/越界/配额/损坏ZIP实际CRC/覆盖失败明确，原日志保留。

两源码映射新增Partial：570主Java源文件165Partial/405Pending/0Complete，14模块仍0Complete/8Partial/6Pending；非完成百分比。所有旧TIFF/GIF/PackBits/Splash等失败及原阈值保留；旧83pass+4被新能力替代的Unsupported断言false保留。复杂整形、完整布局／转换／编辑／归档、密码学签章及完整迁移仍待做。只验Linux x64/SDK10.0.403/runtime10.0.14；Windows/macOS/GUI/PDFUA未验。MIT、实际Apache来源NOTICE与OFL保持；无新外部依赖、网络查字体、私钥／证书或其他工程操作。
