# 有界矢量画布上下文

`Ofdrw.Layout.VectorCanvas` 可在固定毫米视口内逐步构造路径、保存/恢复绘图状态，
再向 `FixedPageBuilder` 的页面或模板追加一个有序 PageBlock。它补齐了现有固定
坐标图元 API 缺少的上下文用法，适合表单框线、图示及可重复使用的绘制代码。

```csharp
var canvas = new VectorCanvas(new Box(10, 15, 80, 60));
canvas.SetFillColor(new RgbColor(30, 70, 220)).FillRect(0, 0, 80, 60);
canvas.BeginPath().MoveTo(4, 4).LineTo(20, 4).LineTo(4, 20).ClosePath();
canvas.SetFillColor(new RgbColor(220, 30, 40)).Save().Fill();
canvas.Translate(30, 0).SetFillColor(new RgbColor(20, 160, 70)).Fill();
canvas.Restore().SetLineWidth(1).Stroke();
canvas.DrawTo(page);
```

坐标相对于视口左上角；`Boundary` 已包含视口位置，变换只处理内部路径，不再
叠加一次视口平移。固定 Boundary 会裁切越界路径和描边，画布不自动扩大。
`Transform(m)` 先应用新的局部矩阵，再应用当前矩阵，与固定上游的行矩阵乘法
对应。`Translate/Scale` 和有界非奇异仿射矩阵支持；`Rotate` 只接收 0/90/180/270°。
描边宽度保持在源坐标空间，由后端随完整仿射矩阵映射，不是设备空间固定线宽。

路径支持 M/L/Q/B/C：`MoveTo/LineTo/QuadraticTo/CubicTo/ClosePath`，以及 `Rect`。
MoveTo 自动创建路径；无路径时 LineTo 不绘制；已 BeginPath 但尚未 MoveTo，或
已 ClosePath 后直接追加线/曲线会拒绝，需要显式 MoveTo。ClosePath 对空或已经
关闭的路径不操作。Rect 追加一个闭合子路径，尺寸必须正；FillRect/StrokeRect
独立绘制矩形，不改变当前路径。Fill/Stroke 不清空路径；空路径不产生图元。
`Fill(true)` 显式使用 OFD Even-Odd，默认 NonZero；这不是完整上游重载 API。

Save 快照包含**当前路径、变换、填充/描边颜色、线宽、透明度和裁剪区域**，Restore 空栈不操作。
这是上游 Java DrawContext/CanvasState 的语义，与 HTML Canvas 的路径状态不同。
已生成的 paint 不受后续路径或状态修改影响；Build 返回不可变图元计划快照。
DrawTo 每次追加整个已有计划，不隐式清空。所有 paint 验证后才附加完整块；沿用
writer 在失败时可能消耗 ID 间隙的约定，不承诺全局 ID 分配器事务。

颜色仅 RGB8/8 位颜色 Alpha。GlobalAlpha 接收有限 0..1，按原 Java 的
`floor(255*alpha)` 写入对象 Alpha，例如 .5 为 127；非法值拒绝，不仿照 Java
钳制。描边必须正且不大于 1000 mm；默认显式写入 Butt/Miter、空虚线、offset0、
miter limit3.528，避免继承目标 Layer 的其他笔样式。以后修改该 Layer 也不改变
这些叶子默认。当前固定 writer 没有设置非 RGB DefaultCS 的公开入口。

Fill/FillRect 显式禁用 Stroke；这与 Java 路径未写 Stroke 时继承 true、Fill
写 LineWidth0 的原始 XML 不完全相同。本适配器不生成隐含细线，Java 对照只证明
已测路径、Boundary、CTM、Alpha 和状态顺序，不宣称全绘制参数或像素等价。
现可设置有界线端/连接/虚线与斜接限制，详见 [画笔状态](CANVAS-PENS.md)。不支持画布文字/图片、曲线裁剪、渐变/底纹或完整 CSS/Div 布局。

## 多边形裁剪

`BeginPath().Rect(5, 5, 30, 20).Clip()` 用当前 M/L/C 路径设置 NonZero
裁剪。Clip 捕获调用时的变换后坐标；此后改变 CTM 只影响绘制路径，不再次移动
裁剪区。Clip 不清空路径，BeginPath 也不清空裁剪；再次 Clip **替换**旧区域，
不取交集，这是固定 Java API 的状态语义。可用 Save/Restore 恢复此前裁剪或
无裁剪状态。一个 Path 内可包含多轮廓，方向相反的内轮廓形成孔洞，不能拆成
多个 Area。每轮廓至少三个不同且不完全共线的顶点；未 Close 的有效轮廓按填充
语义隐式闭合。无路径 Clip 不操作，空/退化路径、曲线或越界坐标明确拒绝，
旧裁剪保持。现有 paint 计划不受后续 Clip 或返回 XML 副本的修改影响。

输出使用 OFD 1.2 明确的 `Clips TransFlag="false"`，坐标相对于固定视口，
Boundary 原点仅加一次。叶图元的固定 Boundary 仍限制整个输出。不生成 clip
Path 的额外 Boundary。上游 Clips.java 说明 1.2 默认不随对象 CTM 变换，但
DrawContext 仍写入当前 CTM 的逆矩阵和 Path Boundary；本适配器不照抄这一旧
wire 组合，不宣称 Java 原始裁剪 XML/渲染全等价或旧版本阅读器兼容。原 Java
对照仅证明已测路径捕获、替换及保存恢复，实际有效坐标另用独立 OFD 几何、
PDF 遮罩结构和原生/Cairo/Splash 内部点核实。GUI、广泛 OFD 阅读器未验。

上下限只能降低：65536 操作、当前路径 4096 命令、1024 paint、32 层保存栈、
65536 个累计 paint 及其携带 clip 命令、1 Mi 累计工作单位。工作包含操作、路径/clip 快照、坐标访问
及追加 writer 前的保守 XML/副本预留；不是全部 CPU/内存/后续 writer I/O 的测量。
失败尝试也计费。坐标绝对值最多 1e6 mm，视口宽高最多 5000 mm；矩阵线性系数
绝对值最多 10000、平移最多 1e6、行列式绝对值至少 1e-12。Paint 前检查变换后
控制点的有限范围。所有限制取交集，不保证同时达到；既有 renderer 的像素、
图元、曲线和工作预算仍可能拒绝复杂文档。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-layout/.../canvas/DrawContext.java`、`CanvasState.java` 和 `CanvasRender.java`
是语义依据。这里只适配明确的矢量状态子集；Canvas/Drawer/Div 生命周期、字体、
图片、曲线/完整裁剪和全部上游 API 均未完成。MIT、实际 Apache 来源 NOTICE 和测试字体
OFL 各自保持，无新增运行时依赖。

`VectorCanvasTests` 包含状态交错、深快照、矩阵、非零视口、父层笔样式改变、
工作拒绝不附加新块、Native/PDF 和旋转/重排/合并。`vector_canvas_probe.py` 用
真实中文两页文件检查独立 ZIP/XML、原 Java 实际上下文操作、PDF Unicode、真实
PDF 笔宽/矩阵/端点/法向量，以及 Native/Cairo/Splash 的不透明内部零差点。
Java 测试在私有目录用固定上游 layout/font 源码和既有已审工具编译，产品不依赖
Java，不下载库、不扫描系统字体。完整跨后端 Alpha、整页视觉、GUI 和未验平台
不据此通过。旧视觉失败、原门槛及签名 NOT_VERIFIED 保持，HTML 限制未绕过，
本地链不推送。

`CanvasClipTests` 与 `canvas_clip_probe.py` 增加真实三页中文样例、非零视口、
后续剪切矩阵独立性、非重叠区域替换、孔洞、模板复用、旋转复制合并及失败/预算
检查。[样例和生成命令](../samples/documents/canvas-clip/README.md)。

显式字体水平文字与Path/PNG混合顺序现见[Canvas文字](CANVAS-TEXT.md)。完整Java字体状态和复杂整形仍未等价。
