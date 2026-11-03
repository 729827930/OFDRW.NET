# OFD页面导出BMP

`CanvasBmpExporter.Build(reader, options)`及`export-bmp input.ofd new.zip`输出
不透明RGB24 BI_RGB Windows BMP：40字节DIB、54字节像素起点、bottom-up BGR、
4字节行对齐及零padding。没有调色板、RLE、alpha、ICC/色彩管理或JPEG编码。
输出是栅格快照，不保留可搜索文字、链接、附件或认证，不是脱敏。

固定上游CanvasImageExporter支持BMP，先ceil物理页尺寸×PPM，再整图旋转，
非PNG采用不透明RGB。本实现复用已有原生渲染和原样提取的PNG旋转/规划路径，
没有先编码PNG再解码。新BMP与相同选项PNG的RGB应相同；这不宣称原生与PDF/
AWT全像素等价。已有严格视觉失败及原门槛保留，不因BMP无损编码消失。

`CanvasBmpOptions`默认文档0、所有页、2pixels/mm、旋转0、PAGE命名、白色背景。
显式PageIndexes是0-based，保留顺序/重复；空或null为全部，最多32次。
PAGE重复文件名拒绝，SEQUENCE按导出次序命名。支持0/90/180/270度，PPM
0.001..1000，按原物理页ceil，90/270交换尺寸。非零页原点、裁剪、底色和
透明图像合成仍由已有受限原生场景处理。Background必须显式不透明RGB8，
null和alpha<255拒绝；不会暗中用白底替换。调用方负责关闭reader。

最多累计4Mi像素、32MiB ZIP输出；全部页号、命名和像素先准入。
BMP长度可精确计算，清单用64字符SHA占位取得与实际哈希完全相同的序列化长度，
连65536字节ZIP保守预留在任何渲染前计入。实际编码仍复核精确输出边界。
重复页重复计费，不把共享资源当免费；不是恒定内存或任意应用代码的CPU限制。
页面字节GetBmpBytes返回副本，列表只读；构建完整后才写调用方流，语义失败
不写任何字节，但最终流I/O异常可能留下部分字节。不会关闭调用方流。
文件输出先完整暂存，再在已有父目录CreateNew临时文件、无覆盖移动；既有目标
拒绝，未隐式创建父目录。不是可掉电持久事务或跨进程安全沙箱。

本实现明确写入x/y pixels-per-metre，round(PPM×1000)，正数中点向上。
上游buildMetadata仅特判PNG/JPEG，BMP走ImageIO默认metadata，本项是有意识的
物理密度适配，不声称ImageIO BMP原字节相同或导入时自动采用metadata尺寸。
独立验证包括原始header/行字节、Pillow及JDK ImageIO实际读取和重编码，
并核对固定上游源码。**没有执行完整原Java CanvasImageExporter**，不把独立
ImageIO读写冒充完整上游API验收，也不代表所有Java版本/平台一致。

CLI示例：

```sh
Ofdrw.Cli export-bmp input.ofd new.zip --pages 2,1,2 --index-base sequence --ppm 2.5 --rotation 90 --background 111F2F
```

CLI页号/文档号从1起；未知、重复、缺值选项及越界明确拒绝。
签名声明、受限权限、业务标引及未支持的绘制内容拒绝，不执行外链或签章，
NOT_VERIFIED不是密码学验签。BMP回导OFD会成为图片，原源文字不会自动恢复。
[中文样例](../samples/documents/bmp-export/README.md)复用已有OFD和许可字体。
旧PNG构造器/JSON/白底ZIP原字节契约继续验证。Windows/macOS、GUI/HTML、PDF/UA、
完整整形/签章和广泛互操作仍未验/未完；本轮不推送、不部署。
