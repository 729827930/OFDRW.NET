# 有界 PNG 页面批量导出

固定上游仍为 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`。本轮依据 `ofdrw-converter/.../export/CanvasImageExporter.java`、`ImageInfo.java`、`IndexBase.java`，补齐可实际使用的纯 .NET PNG 子集，无新增运行时依赖。不是完整 Java 导出器或14模块完成。

`CanvasPngExporter.Build` 返回只读页列表，每页带不可变尺寸/旋转/源页/密度/文件名/SHA256快照，`GetPngBytes()` 返回独立副本。`WriteArchive` 写出固定安全名称的PNG和 `manifest.json`；ZIP为本适配的交付形式。API页、文档号及文件名从0开始，CLI页、文档号从1开始。null/空页选择表示全部，显式选择保留顺序和重复。Page命名遇重复页整体拒绝；Sequence命名保留重复页。失效页拒绝，区别上游跳过及同名覆盖。

`PageRasterizer.RenderAtPixelsPerMillimeter` 使用请求的物理密度，宽高为 `ceil(ppm*PhysicalBox.Width/Height)`，不会从取整尺寸反推缩放；非零原点、ApplicationBox及既有对象裁剪保留。最后零碎行/列在相同8×采样网格裁到真实物理页面，页外为白色。精确图案采用声明十进制PPM的有理数坐标；不是用近似虚拟Box改变图案相位。旧 `Render` 仍走原计算路径。顺时针0/90/180/270°在完整RGB像素上置换，不插值、不重复作用于源页变换。PNG RGB8不透明，新增pHYs记录像素/米，旧3参编码无pHYs且保留原字节。

默认密度为2像素/mm，区别上游15；有效范围0.001..1000，仍受单页1,048,576像素限制。每次最多32页次、合计4,194,304像素、32MiB编码/ZIP输出；可下调合计像素/输出预算，不能解除上限。选择、尺寸和合计像素在绘制前核查，重复页同样计费。既有每页绘制/路径/字体/图片/图案工作与存储预算不变，不自动降密度或仅导出前几页。默认15的A4页面在本子集明确超预算，不宣称上游默认兼容。

文件目标必须不存在、父目录已存在；全部页面/PNG/清单先构建，再以独占临时文件无覆盖移动，晚期不支持不会留下半个目标。任意外部Stream的最终I/O异常仍可能部分写入，不保证通用流事务；流和Reader始终归调用者。签名输入、限制声明、业务标引及未支持绘制沿既有门槛拒绝，不执行外部动作，不访问外链。输出为栅格快照，不能保留可搜索文字、附件、交互链接或签名验证，也不是脱敏。透明背景、自定义背景、JPEG/BMP编码、任意文件名模式、无限制预算与完整可变Java生命周期未移植。

源阶段测试：809项功能测试；`acceptance_png_export.py` 从干净目录运行发布CLI，32次调用中18次为预期拒绝。中文7页→编辑8页→合并15页经独立PDF读取器核对文字和页数；9对旋转图像用Pillow实际逐像素核对。独立Fraction检查PhysicalBox/ApplicationBox的572个像素及图案相位/裁剪的286个像素，PNG CRC/pHYs/RGB类型和ZIP清单/载荷哈希均独立检查。`replay_png_export_sample.py` 两条命令复现两个ZIP原始SHA256，独立打开4张PNG。独立消费者另验证19项API、8次CLI、5项PNG/ZIP检查及2项真实旧85 DLL字节控制。完整历史回放、全新恢复和同提交/SDK10.0.403/Linux全部27发布文件原字节一致结果由封存收据绑定，不能以功能计数代替它们。

实际固定Java源编译并执行了8个尺寸/旋转/命名元数据控制和外部Reader关闭归属，PNG pHYs独立核对；该额外控制使用规范 `Doc_0/` 目录。原最小文档使用合法非标准 `Doc/` 目录，上游Reader发生 `VirtualContainer`→`DocDir` ClassCastException；原输入和失败保留为false，没有修改原结果再算通过。这里只主张已执行的导出元数据，不宣称Java AWT像素等价或真实GUI兼容。[原Java记录](verification/increment-86-original-java.json)。

原Splash135/native JPEG1/pypdf便利重编码5三个零差观察继续false。经验采样模型不是内部源码证明，168点IDCT吻合不是独立熵解码或全面排除产品缺陷；原DCT流与pypdf便利重编码分别记录。Poppler源码403后不重试或换途径。旧TIFF14、GIF20及80隔离控制、PackBits参考失败、50轮Splash3条漏绘/exit1和其余Cairo/TTF/Java失败、原门槛和证据保留。旧62探针为83通过＋4个已被新能力替代的Unsupported断言false，不能声称87全过。`NOT_VERIFIED`不是密码学验签。Windows/macOS/GUI/PDFUA、完整视觉和完整移植未验/未完成。

保留上游MIT与实际Apache来源NOTICE、OFL字体许可；本轮PNG代码仅使用.NET BCL。Pillow/pypdf为独立验证工具，产品运行不依赖它们或Java。样例是无个人数据的自生成文档，复用已审OFL中文源，不重复大字体或历史归档。[样例与运行说明](../samples/documents/png-export/README.md)。14模块仍0完整/8部分/6待做；570个主Java源码文件映射新增上述3项Partial，现0完整/170部分/400待做，不是完成率。
