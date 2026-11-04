# 径向图层中的图片

修复有效图片因继承径向FillColor而整页拒绝的问题。ImageObject从自身
DrawParam/Relative、图层或Composite父级取得填充字段时，只验证这份不用于
图片着色的声明：保留图片RGB、内在Alpha与对象Alpha，不创建径向shader、
不染色、不乘填充Alpha、不加入渐变的CTM逆变换或延伸裁剪。

范围沿用现有Direct、同心圆、零Eccentricity/Angle、稳定半径和2..16个
不透明直接RGB8色标。外层/色标ColorSpace逐个在当前资源作用域验证，不
缓存成跨PageRes共享颜色。未使用的Extend0..3均可验证；实际SVG径向Path
支持范围另见[外圆范围](SVG-RADIAL-EXTENTS.md)。未使用的返回字段仍是透明Fill占位，AxialFill、
RadialFill、PatternFill均为空；消费者使用Style.Alpha。旧solid-only
ResolveStyle查询仍拒绝复杂填充，未将它伪装成基础颜色。

Repeat、非同心/椭圆源几何、未知或重复结构、坏色标/资源、inline Image
FillColor、Text渐变消费者、渐变stroke及DrawParam Pattern继续拒绝。隐藏
图片仍验证所选声明；填充Alpha0也不能绕过图片资源或PNG解码。对象可见性、
裁剪、坐标、实际径向Path着色与原生/PDF/SVG绘制算法不变。

复用既有StyleCache XML、Fields复制计费、Relative深度/循环/失败缓存及
资源引用预算，没有放宽限制或新增依赖。预算不足在分配/后续输出前拒绝；
语义错误不改调用方流的字节/位置，最终流I/O仍可能部分输出，不是掉电事务。

依据固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的
`ofdrw-converter/src/main/java/org/ofdrw/converter/AWTMaker.java#drawImageUnit`：
789..910行取图片、对象Alpha和图片矩阵调用renderer.drawImage，没有填充染色
参数；`renderer/command/DrawImageCommand.java`也分别保留像素/矩阵/Alpha。
该证据支持本有界语义，不是完整Java渲染等价或格式全量符合性。没有复制
Java缺失图片时跳过的行为，当前.NET仍明确拒绝。

`ImageInheritedRadialTests`先在旧运行时复现5个有效流程的同一分类拒绝，
再验证24组填充/对象Alpha及Extend组合、模板、嵌套Composite、PageRes、
仿射裁剪、错误输入、缓存预算及编辑合并。初始另一个测试误在断言外创建
非法渐变stroke，修正为明确Writer拒绝和原始XML拒绝；原记录保留。原173
图片拒绝断言保留原输入，现在以只改DrawParam填充的基础控制检查实际
Native/PDF/SVG字节一致，其Text等拒绝保持。

[中文两页样例](../samples/documents/image-inherited-radial/README.md)包含RGBA
图片和真实径向Path；独立验证从原始OFD解析继承及资源，以Pillow检查原像素，
以pypdf检查PDF原始RGB和软遮罩。相同后端源/控制一致不等于跨后端零差。
所有旧视觉失败和原门槛继承，签名仍NOT_VERIFIED，Windows/macOS、GUI/HTML、
PDF/UA、广泛互操作未验；完整移植未完成，本轮不推送、不部署。
