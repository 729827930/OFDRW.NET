# 可选的源坐标描边边界规则

原137画笔样例仍有36像素自身旋转差异：272个改变归属的子样本恰在线段端帽上。
默认规则在每次渲染时依设备坐标决定半开边界，旋转对象后，边界归属并不跟着
旋转。这不是剩余浮点交点误差。

138提供明确可选的 `StrokeBoundaryRule.SourceSpace`，用于需要保留对象局部边界
归属的原生预览。**所有旧入口仍使用 `DeviceSpace`**，像素和默认预算行为保持。
没有为了改善旋转而静默替换默认规则。

```csharp
var rgb = PageRasterizer.Render(reader, 1, 720, 900, 0, StrokeBoundaryRule.SourceSpace);
var physical = PageRasterizer.RenderAtPixelsPerMillimeter(reader, 1, 6, 0,
    StrokeBoundaryRule.SourceSpace);
```

CLI输出须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/boundaries-published
/tmp/boundaries-published/Ofdrw.Cli render samples/documents/canvas-pen/canvas.ofd 1 900 720 /tmp/source-boundaries.png --stroke-boundaries source
```

`--stroke-boundaries device` 与省略选项一致。未知模式拒绝且不生成输出。
PNG批量导出、PDF、文字、填充和clip规则没有新增此选项；它只影响原生
PathObject笔轮廓恰落在采样点的边界所有权。不会增加OFD文件中的私有属性。

## 真实兼容边界

这是managed约定，**不是OFD规范或上游Java指定的逐像素规则**。固定上游
`DrawContext.applyDrawParam`保存源路径和CTM，Graphics2DRenderer把笔交给AWT；
CanvasImageExporter的旋转则在完整页绘制后旋转像素，并不证明OFD对象编辑后
会有同一采样结果。这些来源没有规定本实现8×8格点上边界点的唯一归属。

新模式也有表示依赖：把CTM烘进路径坐标，会改变局部轴。因此连续几何相同的
两个OFD表示可能得到不同的边界像素。实际8×8矩形控制中，source模式差8像素/
24通道/max15；默认device模式该控制差0。这是**不替换默认规则的原因**，
不能把可选模式说成通用几何等价或所有OFD显示都更正确。

原136冻结输入、位图、零差判定均保留，结果分别记录：

| 比较 | 默认device | 显式source |
|---|---:|---:|
| 原完整画笔当前R0与当前R90 | 36/108/max29，失败 | 0 |
| 原完整画笔冻结R0与当前R90 | 40/120/max29，失败 | 4/12/max22，仍失败 |
| 同一画笔当前R0与当前R180/R270 | 原规则不作新保证 | 各0 |
| 最小单线冻结R0与当前R90 | 3/9/max29，失败 | 3/9/max29，仍失败 |

source模式未改变137的未旋转全文像素。冻结完整画笔余下4处对应137已经独立
证明的旧R0算术偏差；这也不允许替换冻结图把门槛变绿。原8ppm的Cairo3×3
候选缺失仍失败，详见 [137调查](VISUAL-PRECISION.md)。原Round/Splash2像素/max4、
Java Save不等价和其他历史视觉失败继续保留，不宣称全视觉通过。

## 算法、预算和证据

源半开规则按局部+x优先、+y次优先决定边界所属。它是形式符号比较，等价于
用正无穷小的两个阶次判定边界，**没有给实际坐标加数值epsilon**，采样点与
8×8网格不动。完整线性CTM把两个方向推到设备；每个方向整体正比例约分，
不分别缩放分量。

在交点恰等于格点时，用精确叉积符号决定该格点属于哪一侧；equal-X事件先
处理不延后的组。扫描行的恰等情形同样处理，且全部调整在全局clamp、tile
裁剪之前。负坐标外部边不会因clamp后+1而漏进首列/行。所有笔primitive仍用
非零绕数联合，再一次混合alpha。

奇异CTM仍先完整验证路径、位长、资源和工作预算，然后其零面积轮廓不涂色；
这不是hairline支持，也没有浮点fallback。新方向向量只在构造时存在，记入
temporary；叉积、约分和排序标签均计原预算。4MiB共享精确几何、32KiB一次
scratch、64Miwork、2M交点、1M输出像素上限均不增加。默认模式不计算新方向，
不收新增方向工作。source模式复杂输入可能更早拒绝。

独立证据包括：

- 原75处像素，在源坐标用Fraction点分类后核对四个方向，另保留137设备规则
  oracle和新模式与它的36处不等价；882个端帽像素控制也仍验证。
- 独立Fraction符号规则的8仿射、5组共享/重叠轮廓、17731点检查。
- 产品实际输出对逆矩形oracle：四转、反射、剪切、边界两侧邻值及页面四边
  外样点；负页原点、固定尺寸/物理密度、共享边、反向路径、重复轮廓和alpha。
- 真实OFD/CLI四转、复制、合并、PDF，以及默认137完整探针的独立重跑。

不承诺曲线细分、圆分段、已被Reader预先合并的变换、文字或clip的通用旋转
等价；同提交SDK/Linux恢复字节复现也不等于Windows/macOS、GUI、PDF/UA或广泛
互操作验收。签名仍为NOT_VERIFIED，不推送部署。
