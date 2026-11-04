# 显式字体的水平 Canvas 文字

`VectorCanvas.FillText(text, font, size, x, y)`录制文字，并与已有Path/PNG保留调用
顺序。`BuildDrawing()`给只读快照，`DrawTo`、`DrawToBlock`及`DrawToComposite`
注册目标document自己的字体/图像，再写独立PageBlock；旧路径专用`Build()`在
含文字或图像时明确拒绝，避免静默遗漏。

```csharp
var font = new CanvasFontAsset("Owned CJK", File.ReadAllBytes(licensedFont));
var c = new VectorCanvas(new Box(10, 15, 80, 60));
c.SetFillColor(new RgbColor(20, 30, 70)).FillText("中文测试", font, 4, 4, 12);
c.Save().Transform(new AffineMatrix(1, .25, .5, 1, 20, 18));
c.BeginPath().Rect(0, 0, 40, 18).Clip().SetGlobalAlpha(.5).FillText("测试", font, 5, 2, 10);
c.Restore();
c.DrawTo(page);
```

每次传入不可变`CanvasFontAsset`，不扫描系统目录、不fallback、不推断CSS字体。
asset复制独立SFNT字节，检查cmap/hmtx及内嵌标志；TTF/glyf与既有有界OTF/CFF
能力沿字体模块，不增加TTC/OTC集合选择、任意CFF/可变字体支持。不承诺验证全部
轮廓或证明调用方版权。构造asset发生在canvas计数器之外；字体最多16MiB，名称
最多128UTF16。GetFontBytes返回副本。

尺寸.1–100毫米、有限坐标，水平基线（默认Start，现可设置水平对齐）；Unicode按scalar而非UTF16半字计位移。
DX取hmtx/UPEM×size，DY为0，Advance包含最后一字的前进宽度，不是可见ink框。
支持有字形的有界可打印Latin/Han，包括Han扩展区；缺字、坏UTF16、组合标记、
BiDi/复杂文字、emoji明确拒绝。没有kerning、ligature、自动换行、字体合成、垂直
方向、描边文字、最大宽缩放。水平对齐见[对齐API](CANVAS-TEXT-ALIGNMENT.md)。完全由≤U+0020构成的Java-trim-empty输入
计费但不绘制；混合内容中的控制字符拒绝。

调用捕获当前Fill颜色alpha、独立globalAlpha、CTM、clip和固定Boundary，不改当前
路径。Boundary已包含视口原点，局部基线仅变换一次。全局alpha沿既有8位状态，
颜色alpha另存；这不增加组透明度。源基线不是可见字形/OCR/脱敏，删除不是脱敏。

默认文字限额：128次、4096累计scalar、8192累计UTF16、8个不同asset、16MiB已存
字体、32Mi工作；单次最多4096UTF16。第4个构造参数可收紧CanvasTextLimits，保留
旧三参构造的null源码兼容。无效输入保留已消费的操作/尝试/已接受scalar/工作计数，
不新增paint；失败不会退回计数。共享paint/clip/操作预算不提高。每次写入先预收XML
数值拼写、文字和每个distinct asset的两次字体复制；因此近16MiB字体可因剩余工作
不足而拒绝。计费是有界模型，不是堆/CPU总测量。

一次目标追加内同asset按引用复用font ID；不同asset即使同名也独立，跨追加/文档
不作全局去重或ID复用。`FixedBlockBuilder.RegisterEmbeddedFont`沿既有document
内嵌注册语义，不做发现。writer可能在后续错误前已分配ID或注册未引用资源，
不是whole-writer事务；不提供线程安全或live XML句柄。

## 上游与验收边界

固定上游cfff87a210109080fbdf2bdf4025da5c3a70d3a3的
`ofdrw-layout/.../canvas/DrawContext.java` fillText、`FontSetting.java`及
`TextMeasureTool.java`：原点、固定Boundary、状态与水平字宽是参考；完整Java
可变FontSetting/CSS/AWT多方向行为尚未等价。实际编译原DrawContext执行显式字体
BMP中文，核对原始XML基线/Boundary/DX；这不证明一般AWT或Java渲染等价。
独立FontTools取原字体cmap/hmtx，Fraction核对Latin/Han宽度、矩阵和clip顶点；
pypdf核Unicode与真实PDF结构。CLI `create-text-canvas new.ofd licensed-cjk.otf image.png`
生成[真实中英文两页样例](../samples/documents/canvas-text/README.md)，再实际2→3→5
页旋转、复制、合并；已有输出、错误字体/图片/参数拒绝。

第148版原PDF的Cairo正文/模板比较为2234通道/max148，原文件及失败记录保留。
第149版PDF导出对完全不透明的可见填充字形逐字形隔离，当前同一OFD两页的
Native/Cairo/Splash表示均零差，严格表示探针退出0；这不是全视觉验收通过。
非不透明字形、描边与搜索层不改。限制与原始/独立PDF控制见
[不透明字形兼容修复](PDF-GLYPH-ISOLATION.md)。

旧内联控制只能降至244/62且未零，清空搜索CharProc不改变像素；未据此修改
路径、BBox、坐标或裁剪。修复仅针对已测PDF表示，未证明Cairo内部唯一原因。

原透明裁剪Java9/max255、四个跨后端全页失败及全部旧视觉门槛继续保留。
签名NOT_VERIFIED不是验签；复杂整形/密码学签章未完，Windows/macOS、GUI/HTML、
PDF/UA及广泛互操作未验。无新增依赖，无JDK内部源码复制；根MIT与实际Apache
NOTICE及样例字体OFL分别保留。14模块、570源码映射不能换算完成功能率。
本地提交和恢复验证不等于远端交付，本轮不推送部署。

第150版矩形裁剪表示修复及四角度实跑范围见[PDF矩形裁剪](PDF-RECTANGLE-CLIPS.md)。旧PDF和失败保留，当前样例参照由replay.json显式选取。
