# 不可变渐变元数据复用

修复重复使用同一渐变声明时反复解析XML、分配几何/色标对象的问题。
`OfdColor.ReadAxial/ReadRadial`现为每个私有XML快照分别保存一次解析结果，
或保存该解析的失败。采用带factory的线程安全Lazy，两个读取器互不污染；
basic颜色不创建Lazy。没有全局或文件名缓存，没有新增渐变/格式支持。

缓存只包含不可变几何、色标和原始ColorSpace引用，绝不包含某个页面解析
后的RGB。每次实际使用仍由ResourceCatalog在当前文档/PageRes作用域检查
外层及色标资源。Relative循环、坏引用/类型、Alpha、颜色空间、StyleCache
及输出预算保持。首次Read才验证，原始未知XML仍可保存；错误不会变成基础
颜色。解析后的对象可共享，ToXml始终返回独立副本，原空白/属性仍保留。
并发保证限于同一OfdColor的不可变元数据读取，不扩称Reader线程安全。

这是用留存的小型不可变对象图换取重复临时分配。每个成功模型仍只有2..16
色标，保留原2色标32节点/8192字符、多色标72节点/16384字符及样式模型数量
上限；没有提高预算，也不是整个进程RSS/CPU保证。所有complex颜色构造都
新增两个Lazy包装，包含Pattern；Pattern解析路线本身未改、未加解析缓存，
不能声称其构造开销完全不变。一次性读取未必节省总分配，目标是共享声明。

实测固定环境.NET SDK10.0.403/Linux：相同声明、2/3/16色标、轴向/径向六组，
各512次暖读取。修复前分配4,173,824..22,093,824 B，修复后六组均0 B。
计数在OfdColor构造后开始，首次Read单独记录；不含XML快照与Lazy构造开销，
不代表整份OFD转换零分配、精确内存峰值、CPU加速比或跨平台性能保证。
固定64KiB暖读取回归门槛未为结果调整。失败缓存及单次并发发布有独立检查。

固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/color/color/CT_Color.java`、
`CT_AxialShd.java`、`CT_RadialShd.java`提供可变XML声明；本项针对现有.NET
不可变快照实现，不声称Java缓存/可变API等价。
[.NET Lazy线程与失败缓存语义](https://learn.microsoft.com/en-us/dotnet/api/system.threading.lazythreadsafetymode?view=net-10.0)
由实际带factory的ExecutionAndPublication实现；没有复制第三方实现源码。

`PaintMetadataCacheTests`先在旧运行时测量并保留3/6失败：重复分配、重复错误
及重复并发发布。快照不可变、作用域/预算、端到端输出三项旧实现已通过。
修复后6/6，修复前后实际生成的7份OFD/PDF/两页SVG/两页原生输出原字节一致。
同一原始调用者XML及返回XML的修改、只读色标/通道、另一种错误读取不污染
有效读取、独立实例、PageRes错类型、Relative循环和低预算均有针对性覆盖。

[中文共享参数样例](../samples/documents/paint-metadata-cache/README.md)同时使用
轴向/径向DrawParam、Relative、模板和Composite。独立CLI验证原始OFD仅六处
色标Value空白不同、源/规范控制的原生/PDF/SVG一致，并核对五页合并文字及
Alpha0时Repeat和缺失色空间仍拒绝。这不是Java全渲染或全视觉验收。
旧视觉失败、签名NOT_VERIFIED、平台/GUI/HTML/PDFUA及广泛互操作未验保留；
完整移植未完成，本轮不推送、不部署。
