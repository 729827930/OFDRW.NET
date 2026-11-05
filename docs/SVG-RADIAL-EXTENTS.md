# SVG 径向渐变外圆范围

以下保留第180轮的范围与证据记录。第198轮已另行补齐正起始半径的Extend0/2
内孔，当前能力及边界见[SVG-RADIAL-HOLES.md](SVG-RADIAL-HOLES.md)。

补齐常见起始半径0、缺省Extend0的径向Path，沿用Direct、同心圆、稳定半径、
2..16个不透明直接RGB8色标与既有映射精度界限。未新增渐变类型或修改原生/
PDF采样、描边、裁剪算法。

| Extend | 起始半径0 | 正起始半径 |
| --- | --- | --- |
| 0或省略 | 填充限于外圆 | 拒绝：需要内孔裁剪 |
| 1 | 填充限于外圆 | 内圆第一色保持，填充限于外圆 |
| 2 | 与既有Extend3相同，无额外裁剪 | 拒绝：需要内孔裁剪 |
| 3 | 既有内外延伸 | 既有内外延伸 |

不向外延伸时，用`userSpaceOnUse`的SVG circle裁剪填充path，中心和半径
直接写入声明数值，不用多边形近似或像素蒙版。circle与渐变、填充共用原
对象CTM，因此缩放/反射/剪切只变换一次。原物理Boundary、ApplicationBox
及对象Clip继续作用于整个对象；新增范围只约束填充。若有描边，另画完整
路径，保留原笔宽、虚线、颜色、独立Alpha与顺序。不填充时不新增圆形裁剪。
未延伸内圆且半径>0的组合明确拒绝，包括不可见输入，不静默补色或丢孔。

渐变仍使用既有SVG1.1映射`(r0+(r1-r0)*p)/r1`及pad，由圆形几何范围表示
OFD的未延伸外侧。Extend3及轴向旧路线和字节输出保持；Extend2/r0=0与
Extend3在相同源声明上下文中原字节相同。所有新增clip/circle节点进入既有
元素/输出/工作预算，未放宽64Mi工作、200k节点及16MiB输出等上限。
异常、内孔、非同心/椭圆源几何、Repeat、坏色标、奇异CTM、过窄归一化色标
仍拒绝；语义拒绝前不写调用方流，最终流I/O错误仍可能部分输出。

依据固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/color/color/CT_RadialShd.java`
保留Extend及缺省0，`Extend.java`描述两端延伸；与既有.NET原生/PDF的位语义
一致。不是完整Java/Batik像素等价。SVG表达依据
[SVG1.1径向渐变](https://www.w3.org/TR/SVG11/pservers.html#RadialGradients)和
[userSpaceOnUse裁剪](https://www.w3.org/TR/SVG11/masking.html#EstablishingANewClippingPath)。

`SvgRadialExtentTests`覆盖组合、默认属性、精确旧pad字节、仿射/反射、填充外
完整描边、可复用参数、模板/Composite与编辑合并、异常及预算。原166/173
Extend1拒绝用例保持原输入，改为实际受限支持，内孔等拒绝仍保留。
初次测试把Writer已经拒绝的奇异CTM构造放在断言外，记录保留；修正为Writer
拒绝加原始XML导出拒绝，没有改变产品语义或容差。

独立控制`tests/reference/ofd_svg_radial_extent_control.py`从原始OFD、Fraction
色标及FontTools轮廓生成SVG，不读取产品SVG；旧参考文件保持原样。外部
librsvg/Cairo仍仅为本地测试工具。静态解析守卫仅新增circle元素，原属性、
外链、脚本、CSS、DTD等拒绝保持，并测试恶意circle href/style/onload/URL。
没有浏览器/HTML调用、管理员策略调整或新运行时依赖。

[中文两页样例](../samples/documents/svg-radial-extents/README.md)含外圆填充、
内端延伸、完整描边、剪切、模板与嵌套矢量。严格比较保留原零差门槛，
独立SVG比较不等于原生/PDF/SVG互相零差。旧视觉失败、NOT_VERIFIED及
Windows/macOS、GUI/HTML、PDF/UA、广泛互操作未验继续保留，完整移植未完成。
本轮不推送、不部署。
