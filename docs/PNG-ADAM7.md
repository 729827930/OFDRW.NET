# 有界 Adam7 PNG

共享`Ofdrw.Imaging.PngImage.Decode`现支持Adam7隔行输入，沿用原颜色/位深子集：
灰度及索引1/2/4/8位，RGB、灰度alpha和RGBA8位。输出完整、调用者拥有的RGBA8；
这不是渐进显示API。普通非隔行路径原样保留。16位、APNG、ICC/gamma/chromaticity/HDR
及其它原拒绝项继续Unsupported，未实现完整PNG或Java ImageIO等价。

七个reduced image按PNG3的顺序解码，各pass过滤器使用自己的前行，首行up/upper-left
归零。空pass完全省略，含filter字节；过滤BPP按通道/位深的字节值，packed样本按pass
内部x以MSB顺序读取，再散布到最终坐标。未定义padding、短palette alpha表默认不透明、
原tRNS高位mask和透明像素RGB均保留，不借改灰度/透明度去迎合参考工具。

先用checked长整数计算所有pass精确长度并检查像素闭包，再分配和解压。每个像素仅归属
一个pass；非空行至少一个像素，stride不超过passWidth×channels。因此raw含filter最多
P×(channels+1)，累计全部解滤缓冲最多P×channels，RGBA为4P。最大RGBA8在4MP下分别
20/16/16MiB，即使旧pass缓冲尚未GC也未放大原最坏解码数组包络；另有编码输入及BCL
解压器开销，32MiB是输入限制，绝不是总内存或RSS承诺。没有七份全图RGBA、反复全图
扫描或提高原4MP/32MiB上限。既有调用者工作计数模型和共享限额不提高。

格式依据：[W3C PNG3 2025-06-24](https://www.w3.org/TR/2025/REC-png-3-20250624/)
§§7.2、8、9。源码固定上游ResourceManage.getImage、layout Img.parseImg委托ImageIO，
本实现为独立纯.NET有界适配，不引入Java产品依赖或复制新第三方实现。

21个自生成MIT样本由规范8×8 pass编号图导出，与产品的起点/步长表独立。覆盖11种颜色/
位深、1×1/1×2/2×1/2×2及跨字节宽度，pass首行过滤2/3/4，普通PNG同像素控制。
7项API测试覆盖全部样本、缺/多一个解压字节、坏filter/CRC/保留interlace、palette索引、
像素/工作限额、调用者隔离，原图资源/native/PDF/编辑合并以及canvas/flow/table/图片注释。

独立CLI读取21图并与手工RGBA逐字节核对，11页图像OFD保留原PNG字节；pypdf沿实际Do
调用核每页RGB及SMask。中文3页canvas/模板/嵌套Composite与普通PNG控制生成的OFD/PDF
原字节一致，再实跑4页旋转/复制及7页合并。源中文是独立caption文字；图像解码不是OCR。

Pillow12.3.0对灰度2/4位tRNS仍有36/9通道max255零差失败。已测Debian Java21.0.12.1
将灰度tRNS物化为8位gray+alpha Raster，1/2/4位alpha与手工源样本规则有72/36/9通道
max255失败；不是所有Java版本或唯一内部根因结论。两工具的普通PNG控制具有相同差异。
21组Java隔行/普通输入的42份Raster原字节完全一致，全部颜色样本重建通过，但不宣称
任意Java ColorModel/gamma/RGBA或完整渲染等价。早期探针误假设Raster波段数等于编码通道数，
旧失败输出保留；按实际表示分别检查颜色、alpha及同工具控制，没有修改参考图片或门槛。

完整验收不等于全视觉通过；其它历史视觉/Java失败、NOT_VERIFIED非验签、复杂整形、
Windows/macOS、GUI/HTML、PDF/UA和广泛互操作未验继续保持。14模块/570源码映射不是
功能完成率。本地保存，不推送、不部署。小型真实样例见
[samples/documents/png-adam7](../samples/documents/png-adam7/README.md)。
