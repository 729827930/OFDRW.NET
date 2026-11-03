# 矢量画布的画笔状态

`VectorCanvas` 现在可明确配置三种线端、三种线段连接、斜接限制及有界虚线，
适合表单框线和图表。复用既有 OFD、原生、PDF 的实际笔几何；没有新增后端
绘制算法，也没有把 Java AWT 或完整 DrawContext 算成已移植。

```csharp
var c = new VectorCanvas(new Box(10, 15, 120, 90));
c.SetLineWidth(2).SetLineCap(CanvasLineCap.Round)
 .SetLineJoin(CanvasLineJoin.Bevel).SetMiterLimit(2)
 .SetLineDash(new double[] { 6, 3 }, offset: 1)
 .MoveTo(5, 10).LineTo(95, 10).Save().Stroke();
c.SetLineDash(new double[] { 2, 4 }, offset: -2).Stroke();
c.Restore().Stroke().DrawTo(page);
```

- `CanvasLineCap`：Butt、Round、Square；`CanvasLineJoin`：Miter、Round、Bevel。
- `SetMiterLimit`：有限 1..1000。原生/PDF 的 Miter 不能等价表达小于1的值，
  因此所有连接状态都维持该范围，不允许先写入再静默截断。
- `SetLineDash(pattern, offset=0)`：2..256项，每项有限 .001..1e6 mm；
  offset 有限且绝对值至多1e6 mm。奇数数组原样写入 OFD，后端按已有语义重复
  一遍后计算周期；负 offset 按周期归一化。空数组只允许 offset=0，明确清为
  实线，不继承目标 Layer 的虚线。null、单项、零长度点划、负数及越界拒绝。

笔宽、dash 和相位都是源坐标值，随整个 CTM 变换；非等比/剪切并不把笔宽
变成固定设备线宽。固定画布 Boundary 和捕获的 Clip 仍限制描边，不自动扩框。
现有后端对极密虚线/曲线/像素/工作量仍有独立限制，setter 成功不保证任意
复杂文档都能渲染。不支持 hairline、零长度 dotted dash、任意画笔或渐变笔。

调用者的数组在 setter 内复制；Save/Restore 和已生成 paint 各自保留独立只读
dash 快照。之后改原数组、换画笔或修改目标 Layer 不会改旧 paint。操作失败
保留原状态，但按既有画布策略消耗已发生的操作/工作预算。追加 writer 前先
预留每个 dash、offset、miter 的实际数字拼写及副本成本；重复 DrawTo 也计费。
若预留失败，不附加半个新 PageBlock。

`VectorCanvasLimits.MaxStoredDashValues` 是新增 init 属性，默认/最高65536，
只计累计 paint 中保留的 dash 元素，不因使用同样的数组而去重。
`VectorCanvasUsage.StoredDashValues` 对应实际数目。旧构造、解构参数数目不变。
Save 还受原32层限制，setter/快照/追加仍共用原1 Mi工作上限；并未提高它。
默认 wire 保持 Butt/Miter、空 dash、offset0、miter3.528。

依据固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 DrawContext
setLineCap/setLineJoin/setMiterLimit/setLineDash 及 CT_DrawParam。原 API 接受的
参数范围更宽，本适配器明确选择上述可用子集。原 `CanvasState.clone()` 把
drawParam 复制回 `this`，未赋给返回的 `that`，使原实现 Save/Restore 丢失笔
状态。本轮实际运行原 Java 控制并保留 saved-pen equivalence=false；常规 setter/
wire 控制与该失败分别记录。这里保留完整笔状态，不能宣传该行为与原 bug 等价。

[中文两页样例与运行命令](../samples/documents/canvas-pen/README.md)。独立 PDF
检查端点/完整矩阵、cap/join、miter、odd重复与相位；原生/Cairo/Splash 固定内点
按原零差门槛验收。不会用内点结果替代整页视觉门槛。旧视觉失败、NOT_VERIFIED、
Windows/macOS、GUI、PDF/UA 和广泛互操作未验范围保持；本地链不推送部署。

第136轮原始新增的严格视觉失败单独保留：17个固定3×3控制中的 Round 外白窗口，
Splash 有2个像素、6个通道偏差，最大4（零容差）；窗口中心、原生和Cairo符合
预期。独立手写原始PDF在相同窗口逐项复现两后端各自的值，仅支持这个测试
组合的限定归因，不能泛化所有Round连接。原生全图90°旋转比较另有75像素/
225通道、最大29的差异。路径、笔参数、颜色、Boundary及CTM的旋转几何准确，
复制与合并位图各自保持；它们不能替代原完整旋转gate。

独立手写默认Butt实线、去除目标页文字和clip后仍复现17像素/51通道/max29；
进一步手写旋转wire绕过新VectorCanvas和OfdEditor，输出与编辑器旋转逐字节
相同，原旋转零差仍false。证据指向已有原生边界采样/精度问题，但不宣称
唯一浮点根因已确定或已经修复。没有修改renderer、移动原采样点或放宽门槛。
功能/结构通过、原视觉失败和Java保存不等价分别记录，不宣称全验收通过。

第137轮修复了描边变换/扫描舍入，但原冻结完整门槛仍40像素/max29，新自身旋转仍36像素/max29；不是全视觉通过。原136数字保留为历史记录，当前证据与限制见 [VISUAL-PRECISION.md](VISUAL-PRECISION.md)。
# 138补充

画布输出和PDF笔语义不变。原生预览可明确选择源坐标边界规则，默认仍保留137
失败；可选模式及其表示依赖见 [STROKE-BOUNDARIES.md](STROKE-BOUNDARIES.md)。
