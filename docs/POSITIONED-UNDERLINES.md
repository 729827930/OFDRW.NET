# 绝对定位富文本下划线

`AddPositionedRichParagraph`和现有`layout-rich` JSON现在允许已有的`FlowSpan.Underline`，
包括顶部/底部物理页边距中的固定栏位。仍要求整段在显式Content矩形内，KeepTogether、
零Before/After及默认孤行控制；没有自动缩小、截断、跨页续排或旋转扩展。
正文流的y、页边距、分组顺序和旧普通流下划线路径不变。

固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的
`ofdrw-layout/.../engine/render/ParagraphRender.java`173–188、209–217：每个span文字之后
发出同色下划线，baseline+UnderlineOffset，宽度0选字体大小×0.05，长度为span advance；
`element/Span.java`保留偏移/线宽。该语义此前已用于普通Flow，本轮将其有界地用于Position。
不声称Java行高、溢出处理、全部布局API或像素后端等价。

新路径使用文字的同一行Boundary和独立平移CTM：E等于TextCode X，F等于underline Offset，
局部Path从(0,baseline)到(span advance,baseline)。这保留实际wire字段，不把
Boundary.X+TextCode.X、baseline+offset合并为另一个可能无法精确表示的double。
没有移动文字、放大用户Content矩形或靠裁掉描边掩盖越界。

预检和绘制共用几何规则。分别读取最终序列化的Boundary、路径、CTM及线宽，用固定
scale28整数精确检查整个Boundary在Content内、实际span横向长度及完整描边在Boundary内。
Butt端帽不虚增左右半线宽，纵向用双倍坐标避免奇数最小十进制线宽除2丢精度。
必要时仅向外包住同一描边底边，最多8个double步，之后仍须完整通过Content边界；
越界或无法表示就拒绝。工作在预检前计费，沿用原线、字形、对象、装饰及工作上限。
普通flow的null分支保留原计算、Boundary、无CTM及计费顺序。

仍有明确拒绝：原4mm中文多行控制的下一行Top无法在现有精确wire规划域表示，继续
Unsupported。原输入、stderr和失败记录保留；另一个5mm字号控制具有可精确表示的6mm
行高，通过属于**不同输入**，不是把原失败改成通过。该限制未用舍入、容差或移动坐标消除。
非法线宽、placeholder+underline、超框、极小无法表示坐标及不支持字体/整形继续拒绝。

7项针对测试覆盖物理页边距、混合span/placeholder/换行、负offset、自动/显式线宽、
小数框、预算±1、失败配置原子性、重建隔离及native/PDF/编辑合并。旧的“所有Position
下划线均Unsupported”断言由实际支持正例取代，真正非法线宽仍拒绝；旧冻结记录不改。

独立CLI实际生成中文2页文档，FontTools核span advance，Decimal核6条路径的wire描边边界，
pypdf沿实际绘制操作核6条PDF线段的位置、颜色和线宽。原Java2例确认文字后路径、
baseline offset、默认/显式线宽与颜色，不比较Java/.NET行高。5个完整像素覆盖的实心
内部点在native/Cairo/Splash零差；0.001mm控制只核几何，不能算像素通过。另跑3页
旋转/复制和5页合并。普通富文本下划线用上一提交真实CLI控制，OFD/PDF/native/JSON
原字节一致。旧8ppm/旋转/下划线Splash3及其它所有视觉失败仍保持原输入和门槛。

完整验收仍不等于全视觉通过。NOT_VERIFIED不是密码学验签；Windows/macOS、GUI/HTML、
PDF/UA和广泛互操作未验。14模块和570源码映射不是功能完成率。本地保存，不推送、不部署。
小型样例及重放见[positioned-underline](../samples/documents/positioned-underline/README.md)。
