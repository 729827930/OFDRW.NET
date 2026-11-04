# 画布录制写入分组和可复用矢量资源

`VectorCanvas.DrawToBlock(FixedBlockBuilder)` 和
`DrawToComposite(FixedCompositeBuilder)` 将现有Path/PNG/显式字体文字录制结果作为一个独立、
有序的PageBlock追加到目标。适用于一次绘制后在页组、模板或多个Composite实例
复用图形，不必由调用方拆开图像、重新分配资源ID和重建顺序。

```csharp
var canvas = new VectorCanvas(new Box(3, 14, 30, 24));
canvas.SetFillColor(new RgbColor(30, 70, 220)).FillRect(0, 0, 30, 24);
canvas.DrawImage(asset, new Box(1, 1, 16, 12));
page.AddBlock(block => canvas.DrawToBlock(block));
var vector = document.AddComposite(40, 45, target => canvas.DrawToComposite(target));
page.AddComposite(vector, new Box(10, 12, 40, 45));
```

新方法名独立于旧`DrawTo(page)`，旧`DrawTo(null)`仍能编译并明确拒绝。
旧路径专用Build和页面写入行为不变。空录制不新增组或资源，但调用仍计操作/
工作预算。使用目标builder的回调：这些不是修改已封存页面/资源的live handle。
回调完成后继续绘制canvas，不会回写已经安装的XML快照。

## 坐标、顺序和资源

正文PageBlock是透明结构容器，不增加变换、样式或透明度作用域。Canvas Boundary、
每个Path/Image/Text的CTM、Alpha和捕获的clip按原值保留；画布开始前后原目标对象的
顺序保持。Composite内的同一数值属于资源局部坐标；实例沿现有Composite语义
定位和变换，Width/Height做名义范围裁剪，**不按Boundary宽高自动缩放或拟合**。

PNG通过目标block所属document注册，避免把另一个document的数值ID当成资源。
同一资源定义的多个实例共享该定义的图像；再次调用DrawTo或写到另一document
会按其自身资源分配规则注册，不建立跨document缓存或全局按哈希去重承诺。
图像原RGBA复制、当前PNG限定、路径、剪切及矩阵范围沿已有canvas能力，不增加
新渲染算法、通用Pattern/渐变或未知注释支持。文字范围另见[Canvas文字](CANVAS-TEXT.md)。

Canvas总paint/路径/clip/操作预算和独立image工作预算不提高。每次写入先预收
全部已知XML拼写及图像复制工作，再调用目标AddBlock。既有writer仍限制结构
深度8、每个Composite64叶/64块及XML上限；已有目标内容一起计数。更严格的
Composite属性/矩阵拒绝可能发生在AddComposite完成定义时，不会静默删图元。

失败不会附加部分PageBlock。目标writer可能已分配ID或注册未引用的二进制，
**不是整个writer事务**；不承诺失败前后包字节相同。计费是有界模型，不是总堆/
CPU精确测量，也不提供线程安全。删除图元/资源声明不是脱敏。

## 上游依据与实际验证

固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：

- `ofdrw-layout/.../canvas/DrawContext.java`构造接受`CT_PageBlock`并保留固定Boundary。
- `ofdrw-core/.../pageObj/layer/block/CT_PageBlock.java`支持嵌套有序子项。
- `ofdrw-core/.../compositeObj/CT_VectorG.java`通过Content存储有序PageBlock，并以
  Width/Height裁剪越界内容。

这是对既有canvas和矢量资源的有界组合适配，不冒称有相同的Java编辑器API。
无新增依赖、字体或复制JDK内部源码；MIT及实际Apache来源NOTICE、OFL许可保持。

CLI `create-reusable-canvas new.ofd image.png licensed-cjk.otf`接受显式受支持PNG和
调用方有权使用的独立字体，生成三页中文样例：正文嵌套组、模板中的嵌套矢量、
同一矢量重复放置。读取上限沿现有16MiB图像/16MiB字体；没有系统字体查找或
内容执行。已有输出拒绝，不承诺全部语义在读取输入前预检。

`CanvasReuseTests`覆盖快照、跨document错开ID、非零Boundary/Alpha/clip原生像素、
空/坏输入、预算失败、63+2叶、64块、深度、模板和旋转编辑合并。
`tests/reference/canvas_reuse_probe.py`用真实发布CLI和独立XML/Fraction/Pillow/
pypdf核对原始RGB/SMask、3→4→7页编辑合并及三页平铺控制；实际编译固定上游
CT_VectorG/CT_PageBlock/PageBlockType读取有序内容。Java测试是typed XML结构，
不是Java渲染或透明裁剪等价。每个运行report区分实际执行与smoke继承的证据。

全新源码恢复、同提交/SDK10.0.403/Linux的27发布文件原字节复现及实际结果由
本轮恢复清单记录；脚本存在本身不证明运行完成。
[可复现三页中文样例](../samples/documents/canvas-reuse/README.md)。

原Java透明裁剪9/max255与四个全页零差失败，以及其它旧失败和原门槛不变。
同后端表示控制即使通过，也不等于全后端视觉通过。签名仍NOT_VERIFIED，复杂
整形/密码学签章未完，Windows/macOS、GUI/HTML、PDF/UA及广泛互操作未验。
本轮不推送、不部署；14模块和570源码映射仍是部分能力清单，非功能完成率。
