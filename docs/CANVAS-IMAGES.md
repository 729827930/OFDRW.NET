# 画布源像素裁剪与混合绘制

`VectorCanvas.DrawImage(asset, sourcePixels, destination)`从已验证、不可变的
`FlowImageAsset` 的受支持 PNG/JPEG/BMP/静态 GIF/TIFF 解码结果中复制完整整数源像素框，重新编码RGBA8 PNG，再映射到
目标毫米框。省略sourcePixels为整图。RGBA8指既有解码器的规范化结果，不保留索引/位深或原PNG字节。保持包括alpha=0的RGBA样本，不做
源框重采样、颜色替换、越界补齐、负尺寸翻转或原文件元数据保留。非PNG格式沿既有解码器的颜色/ICC/灰度传递规则，不新增颜色管理策略。
其它Flow图片模式及旧PNG行为不变；非PNG格式接通范围与工作计费见 [CANVAS-RASTERS.md](CANVAS-RASTERS.md)。
目标伸缩和最终像素采样属于既有原生/PDF渲染器，不宣称图像放置完全无采样。

固定上游`ofdrw-layout/.../canvas/DrawContext.java`九参数drawImage创建裁剪PNG后
调用普通drawImage；后者采用unit→目标框→当前CTM，使用固定canvas Boundary，
应用当前alpha/clip并加入有序容器。本实现同样保留Path/Image/Text顺序、固定视口、
CTM和已捕获的直线NonZero多边形clip；Save/Restore包含路径和绘图状态，图像
不替换当前路径或画笔。新API源坐标**明确是像素**，目的框是毫米。
原Java注释与pixel(PPM)混用；只在显式PPM=1控制中核对裁剪，不宣称全部单位等价。

`BuildDrawing`返回只读有序Path/Image/Text快照，图片字节需GetPngBytes取得副本。
旧路径专用`Build`、构造/Usage仍保留；出现图像时Build明确拒绝，避免静默遗漏。
`DrawTo`通过目标page/block的AddEncodedImage在其自身document注册资源，再提交
一个detached有序块。不接受外部资源ID别名，不跨document缓存ID。每次DrawTo
创建本次资源；异常writer失败可能留下ID间隙/未引用资源，**不是整个writer事务**。
新writer注册helper沿旧document编码格式检查，PNG/JPEG注册不等于完整解码；
canvas准备过程已实际解码受支持的源格式，绘制快照仍是PNG。生成/编辑/删除均不是文档脱敏。

## 有界资源与失败

旧VectorCanvasLimits的总paint/path/clip工作预算继续共享。CanvasImageLimits
单独限定默认最多64个已准入解码尝试、32MiB累计输入、4Mi源像素、4Mi裁剪像素、
16MiB存储PNG及64Mi图像工作。每次draw按整源解码、裁剪及编码计费，无缓存抵扣；
输入asset构造本身的成本属于调用方，不纳入随后canvas计数。有效几何进入解码前
准入并保留已接受的工作/输入/像素费用；之后存储失败不回滚这些费用，但不加paint。
纯参数准入拒绝不冒充解码，所有已调用draw入口仍消耗旧通用操作次数。参数对象
在调用前构造失败则没有发生canvas调用。模型是有界计费，不是精确CPU/内存计量。

DrawTo先对全部路径XML、图像XML/复制工作准入，再修改writer；预算失败没有
部分块。不可变asset可由调用方重用，但每次draw仍计整源工作和像素；新图像
源数据/裁剪结果没有共享缓存或递归依赖放大。不承诺线程安全、恒定内存或沙箱。

## CLI与真实样例

`create-image-canvas new.ofd image.png plan.json licensed-cjk.otf`生成明确的两页
中文示例：第一页混合底色/裁剪图/上覆路径/恢复状态后的整图，第二页复用
另一裁剪图模板。不是完整文档导入或通用脚本语言。plan最多64KiB：

```json
{"source":{"x":1,"y":1,"width":3,"height":2},"destination":{"x":4,"y":4,"width":24,"height":20},"transform":{"a":1,"b":0.25,"c":0.5,"d":1,"e":5,"f":4},"alpha":0.5,"clip":{"x":2,"y":2,"width":40,"height":32}}
```

使用专用必需字段DTO再显式构造几何值，未知/重复/缺字段、非法值拒绝，不能
把只读Box/Matrix错误反序列化成零值。图片文件最多16MiB、字体16MiB，均由调用方
显式提供；不查找系统字体，不执行输入内容。缺字/复杂文本沿已有明确拒绝。
未完成生成不会打开输出，已有目标拒绝；不保证所有坏语义在读取输入/字体前拒绝。
[自生成RGBA与中文OFD/PDF及原生预览](../samples/documents/canvas-images/README.md)。

## 独立证据与失败边界

独立Pillow确认原始RGBA裁剪；独立有理数核对CTM/clip顶点；PDF原始RGB及SMask
（包含隔离Form）取回核对，模板/编辑/合并后资源像素保留。原生整数像素/alpha
测试另有独立整数算术预期。以Pillow编码替代载荷的控制文档在同一原生/Cairo/
Splash后端逐字节像素一致，这不等于跨后端无差。

原DrawContext、CanvasState、ResManager实际编译执行：PPM=1下不透明裁剪、图像
CTM与alpha恢复吻合。透明裁剪原RGBA零差仍失败：9通道/max255，包含隐藏RGB和
非零alpha通道差；原样输入和读取结果保留，未修改产品迎合Graphics2D。没有证明
所有JDK内部量化根因或所有Java版本行为，不称原Java错误/全部兼容。
当前中文样例原生对Cairo/Splash的四项全页零差门槛也失败，具体计数见实测report。
[第146批分层调查](INCREMENT-146.md)将Java原结果定位到SRC_OVER操作，将页2
Cairo差异隔离到标题，并以有理数和手写PDF收窄图片边界的采样/坐标表达差异；
未确认C#缺陷、未改运行时、未证明所有不同像素的唯一原因，原五项判定仍失败。
不能把同后端或局部控制通过冒充全视觉通过。原8ppm/画笔旋转、Cairo170、
尺寸、GIF/TIFF、Java前缀等旧失败和原门槛保留。签名NOT_VERIFIED不是验签；
Windows/macOS、GUI/HTML、PDF/UA、完整整形及广泛互操作未验/未完。不推送部署。

显式字体FillText及新增Cairo未过边界见[Canvas文字](CANVAS-TEXT.md)。
