# Increment84：真实图片分页导入与动态统计

首先修复历史回放 JSON 的统计缺陷：`scripts/coverage_snapshot.py` 从当次恢复源码的 java-main-files/modules/summary 三清单逐行计数，核对来源 pin、模块/文件计数与摘要，记录原始文件字节/SHA256。拒绝缺失、重复、非法路径/状态和不一致清单。报告不再硬编码模块数或 Partial 数；4组 Python 回归含动态小清单与坏清单。原83及以前封存报告不改写，旧错误及更正记录仍保全。本轮统计由实际清单生成，而不是由单元测试数量推算。

本轮选择 converter 的 `ofdconverter/ImageConverter.java` 待移植链：已有解码、Writer、PDF、编辑合并依赖可闭合图片→OFD→PDF实际流程，无新外部运行依赖。`ImageConverter.Build` 每个显式 PNG/JPEG 一页，完整解码验证压缩数据/CRC后保留原编码字节；不以头部检查冒称图片有效。同字节资源合并，页序和重复保留。默认 A4/15pixel每毫米，按编码栅格尺寸居中、只缩小并同时适合两轴；显式 Width/Height 必须成对、正有限、可数值表达且在页面内。显式尺寸可以改变比例，不隐式裁剪。

固定原Java真实执行证明：80×60mm、PPM1下40×200图产生[20,-70,40,200]，200×200产生[0,-10,80,80]，原缩放逻辑越页；200×40为[0,22,80,16]。本适配器明确采用min(1,pageW/naturalW,pageH/naturalH)，前两例分别为[34,0,12,60]与[10,0,60,60]；这是有说明的安全适配，不声称原缩放行为等价。原样输入/Java输出均保留，不篡改参考。默认15PPM/居中语义核对，原Java坐标XML有自身三位小数舍入。成品不依赖Java。

限制：1..64图、每图16MiB、合计32MiB编码字节、每图4MP/合计16MP（重复图逐页计）、512MiB工作单位上限，输入解码前和复制前限额，非seek读取有界且调用者流保留。页1..5000mm/PPM.01..1000。未知格式、坏压缩、超限和数值退化明确拒绝，验证完成后才返回包；CLI原子不覆盖写入。只支持PNG/JPEG图片分页，本轮不声称GIF/TIFF/BMP的图片导入入口、不自动访问网络或找字体。忽略元数据DPI/EXIF方向，不是OCR或可搜索文字PDF；原图片中文只是像素，不能称中文文字提取成功。完整mutable Java API、通用图像转换及色彩管理仍待做。

CLI：`convert-images new.ofd image.png-or-jpeg [more...] [--page W H] [--ppm N]`。已有 `convert-pdf`、`render`、`edit-ofd`、`merge-ofd` 串联实际使用。代表样例在 `samples/documents/image-pages`，输入由本工程已许可中文样例生成，无个人数据；原MIT、实际Apache来源NOTICE与OFL保持准确，没有新增字体或外部包。

本轮791项单元测试、独立19API/6CLI/3PDF控制，真实6页源/7页编辑/8页合并。Python Decimal独立算6页放置，pypdf检查页尺寸/图片尺寸/实际矩阵/原JPEG流、PNG RGB与alpha；原生/Cairo与原始lossless中文栅格逐字节一致，旋转合并后原生/Cairo也与原栅格精确一致。旧视觉失败与新零差观察必须区分：原始Splash中文图零差观察失败（最大135，14349通道）；原生JPEG对Pillow零差失败（最大1，504通道）；pypdf便利ImageFile的JPEG解码零差失败（最大5，17865通道），原DCT编码流及直接提取解码完全一致。所有门槛仍为0，保留原输入/失败报告；这些不是整体视觉通过。独立另造的12个原始RGB PDF控制中6个Splash仍失败、6个Cairo精确；这排除了仅由产品导出触发的判断，但没有证明Splash内部根因。原生JPEG最大1的准确算术原因也未确定。初期探针误把raw RGB当PNG、未从CommonData找资源、未遍历Form/全局资源、便利JPEG重编码假设均保留失败日志，不改产品/参考来凑过。

当前14模块0Complete/8Partial/6Pending；570个主Java源文件映射0Complete/166Partial/404Pending，仅ImageConverter一项新增Partial，不能当完成率。全库、复杂整形/完整布局转换/密码学签章/信任和全平台支持仍未完成。NOT_VERIFIED不是密码学验签；裁剪删页不等于脱敏。只验SDK10.0.403/runtime10.0.14/Debian13Linuxx64，同提交同SDK/Linux发布字节复现范围不能外推Windows/macOS，GUI/PDFUA未验。
