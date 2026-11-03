# 有界图片蒙版与去白背景

`Ofdrw.Imaging.ImageMaskOperations` 适配固定上游
`ofdrw-reader/.../tools/ImageUtils.java` 的三个像素方法，方便将调用者自己的图像
预处理为透明 PNG，再交给既有 OFD writer。它不修改源文件，不是 OFD 图元
Mask 资源的完整实现，也不是签章、文档脱敏或原始资料删除功能。

```csharp
var image = Ofdrw.Imaging.PngImage.Decode(encodedPng);
var result = ImageMaskOperations.ClearWhiteBackground(image, threshold: 245);
var png = Ofdrw.Writer.PngEncoder.EncodeRgba(result.Width, result.Height, result.Rgba);
var id = document.AddEncodedImage(png, "PNG");
page.AddImage(id, new Box(10, 20, 40, 20));
```

`Gray(byte r, byte g, byte b)` 原样使用整数公式
`(r*19595 + g*38469 + b*7472) >> 16`，不采用浮点舍入或颜色管理。
`ClearWhiteBackground(image, threshold)` 保留低于阈值的像素，等于阈值也清除。
**兼容细节：上游 renderMask 把 getRGB 的低蓝字节当作 r，高红字节当作 b，
因此去白方法实际计算 Gray(B,G,R)。本适配器明确保留此行为。** 例如阈值 50
时，纯红灰度 29 被保留，纯蓝灰度 76 被清除；这不是通常 RGB 权重的灰度结果。
阈值只接受 0..255，0 清除全部，255 仍清除纯白；上游任意 int 的行为未扩展。

`ApplyMask(image, mask)` 按蒙版 RGB 整数均值 `(r+g+b)/3 > 244` 保留原图
像素，否则清零。蒙版 alpha 被忽略，与原方法一致。尺寸不同时不缩放、不裁切，
返回源像素的独立副本；上游直接返回源对象，本 API 避免输出与输入共享数组。
保留像素四通道逐字节不变，包括原有 alpha 和透明像素的隐藏 RGB；删除像素
四通道全部为 0。结果拥有新数组，不修改输入图像或蒙版。

API 接收现有 `PngImage` 解码 RGBA 缓冲，验证正尺寸、精确 width*height*4
长度。每输入至多 4 Mi 像素，`maxPixels` 只能降低，两个输入总计至多 8 Mi
像素；一次输出至多 4 Mi 像素。尺寸不符分支也验证两个输入。调用者已经持有
的缓冲不计为额外分配保证；此接口不是线程安全的共享可变数组操作。

CLI `image-clear-white in.png new.png [threshold=245]` 和
`image-mask in.png mask.png new.png` 使用既有有界 PNG 解码器，每文件至多
32 MiB。只接受该解码器已支持的非交错 PNG 子集；ICC/gamma/动画、坏 CRC、
超大尺寸明确拒绝，不悄悄忽略颜色配置。输出为新 RGBA8 PNG，原 PNG 元数据
不保留。处理成功后同目录临时文件刷新并正常无覆盖重命名；失败不附加新输出，
已有目标拒绝，输入作为目标也拒绝。没有下载、系统图片扫描或外部执行。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的原 `ImageUtils` 整类
在私有测试目录用已审计的既有 jbig2-imageio 等 JAR 编译，实际执行上述方法，
不执行 JBIG2 解码，不下载依赖，产品仍纯 .NET。原灰度、阈值、B/R 次序、
alpha、蒙版均值和尺寸不符与独立 Pillow 像素检查交叉验证。未实现原类的
readJB2、完整 BufferedImage/Graphics2D/createImage/toBytes API 或颜色管理。
MIT、实际 Apache 来源 NOTICE、样例字体 OFL 各自保持，不新增运行时依赖。

真实 OFD 样例保留原图和处理图两份资源以便比较；原资料显然仍存在，不是脱敏。
原生/PDF、模板复用、页面编辑合并，以及中文文字、实际 PDF RGB/alpha 流均做
针对性检查。内部零差点不代表整页或所有后端等价；旧视觉失败、NOT_VERIFIED、
Windows/macOS、GUI、PDF/UA、广泛互操作未验范围不变。

[中文样例与复现命令](../samples/documents/image-mask/README.md)。
