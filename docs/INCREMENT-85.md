# Increment85：原图片差异分层定位与有界源文字过滤

先保留第84轮所有原输入、原0阈值和false观察，未修改JpegDecoder、PDF图片坐标或参考输出以凑通过。`scripts/diagnose_image_page_references.py`实际重放原OFD/PDF/native，源PDF原字节不变，原生/Cairo lossless像素仍精确。

- pypdf6.10.0/Pillow12.3.0：原DCT流与输入JPEG逐字节一致，直接解码完全一致；便利ImageFile产生的编码字节与独立Pillow `save(format=JPEG,quality=keep)`重新编码字节完全相同，并与原JPEG不同。因此其最大5／17865通道差是这条有损重编码比较，不是原流保存失败。原零差仍false，不泛化到其他版本。
- Native JPEG原4:4:4例：隔离原MIT源码仅注入重建后观察，输出与发布DLL精确一致；168个Y样本差1，Cb/Cr无差，恰映射504个RGB通道。用Pillow公开YCbCr平面代入现颜色公式，RGB与Pillow全等，故原例并非颜色转换／上采样差异。80位独立余弦IDCT按观测熵系数重算168位置，全部最近整数匹配managed；公开Magick ISlow模式匹配Pillow，float模式与managed只剩1像素3通道。限定原例为IDCT近似/舍入层差异；熵系数来自原解析器观察，并非独立熵解码或对libjpeg内部整数源码的完整证明，未确立产品缺陷。原最大1／504通道仍false。
- Splash26.05.0：保留原最大135／14349通道false。对原400×300图，独立经验模型 `sx=x*400/401` 的角点双线性采样、floor后取400列，逐一重现全部360000通道；Cairo/native仍为原图。独立4×3直接RGB PDF也出现角点重采样差异。这个模型解释观测，不是产品补丁或已证明的内部实现；直接400×300点PDF双轴401×301模型尚余18通道差1。官方源码下载被代理 `Tunnel connection failed:403 Forbidden` 拒绝，停止该动作，未换渠道或读被拒路径，内部边界选择原因待源码证明。参考发布入口：https://poppler.freedesktop.org/releases/ 。

随后选择固定上游 `reader/extractor/ExtractorFilter.java` 真正Pending能力，补齐源文字筛选链，无新外部运行库或Java服务。`OfdReader.ExtractPageContent(pageNumber,filter,documentIndex,limits)` 按host/PageBlock原XML顺序提供现有不可变typed TextObject/TextCode投影；不执行模板、Composite或注释提取。无filter保留原空code；有filter时null或全UTF16单元<=U+0020的返回值丢弃，其他字符串原样保留，不修剪首尾，不把U+2003当空。真实固定Java ContentExtractor/ExtractorFilter对6种返回值、code/object两路径已执行，结果与该语义相符。默认未过滤API不改。

源文字含隐藏/裁剪文本，不是OCR、可见字形、语义阅读顺序或脱敏。只生成过滤后的TXT，不改原OFD。回调为受信任应用代码，不能限制任意回调CPU/外部副作用；框架保证有限回调次数、预算检查与同Reader重入拒绝，回调后检查Dispose，异常时不向目标写部分内容。每页10000对象/100000code、每code32768 UTF16、4MiB输出/4MiB工作单位；每Reader128查询/100000对象/200000code/16MiB工作与输出预留，失败请求已使用预算不回滚。跳过code也计访问预算；字符串长度在扫描/编码前限额，坏UTF16拒绝。输入单页加载仍受既有包/XML/页面预算约束。

`TextExportOptions.Filter` 为新增init属性，保留原4参primary constructor与Deconstruct4二进制签名；独立控制实际在第84轮封存draft的pre85 DLL编译旧调用、换新DLL运行成功。普通export仍最多1000页选择，filtered export受Reader剩余128查询预算，已知超额在回调前整体拒绝；页选择保持顺序/重复。文件以完整兄弟临时文件及不覆盖移动完成；Stream写前完成验证，不承诺任意I/O故障事务。权限声明继续拒绝受限导出，属本移植的保守政策而非DRM。被动签名正文提取不读或认证签章，NOT_VERIFIED仍非验签，原编辑/合并/PDF带签拒绝不变。

CLI：`export-text source.ofd new.txt [pages1,2,...] [--document N] [--objects id,id,...]`。最多1024个显式正对象ID、8192字符计划，重复/坏ID/重复未知选项拒绝；ID作用于所选文档和页，未匹配时为空TXT。该入口不执行任意回调代码或自动找文件。代表样例`samples/documents/filtered-text`复用已许可plain-text源OFD，不重复字体，无个人数据。

实际验证：801项测试零失败；中文7页源→旋转复制8页→合并15页，29次CLI调用/14次预期拒绝，10项独立XML选择、重复页、嵌套隐藏源文字、两DocBody相同ID隔离，原source OFD/PDF/native像素不变；损坏ZIP/CRC、无输出/不覆盖和签名边界真实执行。独立16API/7CLI/1真实旧二进制ABI控制通过。初测试误写权限构造参数大小写、首workflow误把已恢复权限样例当受限文件，失败日志保留，改为自生成明确Export=false控制，未改变产品拒绝逻辑或视觉门槛。新增10次图片诊断命令是诊断控制通过，三原零差失败仍false。

新增1个Partial源码映射：570主Java源文件167Partial/403Pending/0Complete；14模块仍0Complete/8Partial/6Pending，不能推算完成率。MIT、实际Apache来源NOTICE与OFL保留，无新运行依赖。新增高精度参考用mpmath1.3.0的三条件BSD许可已亲读，NumPy核心BSD及其单独bundled notices、Pillow MIT-CMU、pypdf BSD-3-Clause的安装许可文件和哈希见verification/increment-85-reference-tools.json；不将参考包/源码重新分发到成品或泛化整仓许可。所有SDK/独审env42、禁开发证书生成、既有CLI Home；只验SDK10.0.403/runtime10.0.14/Debian13Linuxx64，同提交同SDK/Linux字节复现不扩为跨平台。Windows/macOS/GUI/PDFUA未验；全库及完整视觉验收未完成，所有旧TIFF/GIF/PackBits/Splash等失败与原容差继续保留。
