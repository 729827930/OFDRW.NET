# 已证明几何冗余的矩形软蒙版

第149版Cairo90°/270°残留1728通道/max3，实际都位于背景矩形的两条竖边：
每边288像素，共576像素；正文[250,251,253]、复合页[253,254,254]。
背景[240,244,250]覆盖白色时，精确1/3覆盖及重复相乘的1/9覆盖分别得到这两值。
不经OFD、.NET或字体的手写PDF也复现同一1728/max3；仅省略几何冗余mask使用后
Cairo/Splash均零差。部分覆盖的负控若错误省略，会产生73440通道/max15。

第150版只对已解析的纯色、Alpha乘积65025、Fill=true/Stroke=false的单轮廓
四角矩形作证明。路径及发射的合成矩阵各分量须为绝对值≤1e6的精确整数，
乘加低于53位整数界限；投影顶点≤1e9，并须构成非退化轴对齐矩形。完整ink
还须被MaskForm页BBox包含；相应矩形端点/差值也仅接受有界整数。分数、曲线、
描边、渐变/Pattern、文字、复杂/退化Area等继续走旧mask路径，不改变它们的支持
范围或借epsilon向外扩展包含关系。

每个Clip都必须独立有一个Area覆盖完整ink，且所有Area均符合简单矩形条件。
不能把所有Area的并集BBox当覆盖证明，也不利用原Boundary裁剪后变小的ink猜测。
Path→Area→TransFlag→对象→Boundary的矩阵顺序与原绘制相同。原Boundary硬裁剪
不改，没有新增硬裁剪替代。几何相交S∩S=S并不等于软mask覆盖C×C=C；本修复
是省略已证明几何冗余的mask使用，避免重复边缘覆盖，并非承诺旧像素逐点不变。

全部Clip/Area/路径/DrawParam/资源仍须完整验证。collapsed Area也在验证后才丢弃
其空绘制，覆盖Area不能掩盖无效兄弟。验证后的mask对象、资源和编号顺序仍保留，
只省略对应gs使用；不以删除源裁剪声明或重排对象换取通过，不是脱敏。
额外证明与缓冲区复制提前计费；累计Clip内容16MiB、每次Area16MiB、128MiB工作、
原对象/输出/Clip/Area数量上限不提高。单Text Area可入、四Area累计超限的公开API
回归实际拒绝，避免逐Area缓存使原累计上限失效。流I/O仍可能部分输出，文件写入
沿既有Build后原子安装边界。

原0/90/180/270输入在400×360下，当前Native/Cairo/Splash表示比较均零差；
90/270另用401×359的同一PDF，两个PDF后端也零差。第149版旧90/270仍按原门槛
复现1728/max3。所有旧OFD/PDF/PNG及旧失败记录保留，新样例另存canvas-150.pdf。
当前结果仅限实际测过的输入、pdftocairo25.03.0/pdftoppm26.05.0和Linux环境；
不证明唯一后端内部根因、任意坐标/渲染器或全部OFD/PDF裁剪等价。

独立pypdf/Fraction比较器只在几何覆盖严格成立时归一冗余gs，实际检查其余PDF
对象（包括全部mask）原字节一致，以及页面绘制数值、BBox、颜色、Alpha、文本
和非冗余裁剪一致。它不重写PDF或参考图。FloatObject词法精度不可得时保守拒绝，
mask内部硬裁剪/未知几何也拒绝证明。共享页级节点/组/操作/Area预算及重复引用
拒绝防DAG放大；9个真实内存PDF控制包含8类精度/裁剪正负例及9-Form共享DAG。
早期比较器的问题和旧源码保留在本轮证据中，最终验证使用加固后的比较器。

固定上游cfff87a210109080fbdf2bdf4025da5c3a70d3a3的Graphics2DRenderer两个clip方法
使用Area.intersect，源码字节已核；本轮没有执行完整Java renderer，不宣称Java
像素等价。原生ClipPlan按Area组内并集、组间交集在采样点求交。规范全文及此前
被拒路径未重试。无新增依赖或复制第三方源码；根LICENSE、实际Apache来源NOTICE
和字体OFL/COPYRIGHT/provenance各自保持，不泛化整仓许可。

其它原跨后端全页、8ppm、字体、GIF/TIFF及Java失败和量化限制仍保留。
NOT_VERIFIED不是验签，复杂整形、Windows/macOS、GUI/HTML、PDF/UA及广泛互操作
仍未验/未完；14模块/570源码映射不是功能完成率。本地工作不推送、不部署。
