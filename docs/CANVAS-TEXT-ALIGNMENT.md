# Canvas 水平文字对齐

`VectorCanvas.SetTextAlign(CanvasTextAlignment)`支持Start、Left、Center、End、Right。
`TextAlignment`读取当前状态；默认Start。Save/Restore保存对齐，后续修改不影响已录制文字。

```csharp
var c = new VectorCanvas(new Box(10, 15, 80, 60));
c.SetTextAlign(CanvasTextAlignment.Center).FillText("中文表单", font, 4, 40, 20);
c.Save().SetTextAlign(CanvasTextAlignment.Right).FillText("金额", font, 4, 75, 30).Restore();
c.FillText("标题", font, 4, 40, 10); // 恢复Center
c.DrawTo(page);
```

调用方显式提供有相应字形和许可的CanvasFontAsset。水平LTR子集按hmtx/UPEM×size
累计每个scalar的advance，包括最后字形和尾空格；对齐的是前进宽度，不是可见墨迹框。
Start/Left从x开始，Center从x-width/2开始，End/Right从x-width开始。y基线不变。
此偏移在局部坐标中进行，随后CTM一次变换；固定viewport Boundary及已捕获clip不变。
Start/End在这个子集中仅是Left/Right的别名，不增加BiDi、垂直排列、整形、折行、
最大宽度缩放、字体fallback或文字描边。原Unicode、显式字体、Alpha、字体/paint预算保持。

移位后逐glyph检查局部基线与CTM结果，额外遍历预先计入文字工作预算。失败不提交paint
或字体集合，已接受尝试/scalar/输入/工作及操作计费不退还。无效枚举收费后拒绝，不改状态。
Java-trim-empty输入仍是计费no-op；混合控制字符、缺字、无效UTF16、组合标记等沿原拒绝。
默认Start沿原数值路径，新增设置不写入虚构的OFD TextAlign属性，而是保存实际TextCode X。

固定上游cfff87a210109080fbdf2bdf4025da5c3a70d3a3的DrawContext.textFloatFactor、
fillText、get/setTextAlign及FontSetting.clone给出上述水平规则。实际编译执行原类，
验证5种枚举及Save/Restore共7个BMP中文坐标和DX；Java测量可能来自AWT或预设宽度，
这不证明任意字体Java字宽或渲染等价。FontTools独立读取样例hmtx/cmap，按公开binary64
逐项运算核对8行基线及位移；不是把二进制浮点输出称为无限精度数学结果。

CLI `create-aligned-canvas new.ofd caller-licensed-font [--position-control]`生成正文和
模板→Composite两页中文表单。显式位置控制在相同字体测量后手工写起点，两份OFD/PDF
原字节一致；同后端两页Native/Cairo/Splash零差。另实跑2→3→5页旋转、复制、合并及PDF
Unicode读取。样例在[samples/documents/canvas-alignment](../samples/documents/canvas-alignment/README.md)。

CanvasTextAlignmentTests包含别名、单glyph/末glyph/补充Han/尾空格、保存状态、CTM/clip、
移位合法边界与越界原子性、计费和默认wire。既有43/44精度、150裁剪、其它历史视觉失败
继续保留原判定。全视觉未通过；NOT_VERIFIED不等于验签，复杂整形、完整模块等价、
Windows/macOS、GUI/HTML、PDF/UA及广泛互操作未完/未验。14模块与570源码映射不表示
功能完成率。无新增依赖或第三方源码复制；MIT、实际Apache NOTICE及字体OFL分别保留。
本轮仅本地保存和验证，不推送、不部署。
