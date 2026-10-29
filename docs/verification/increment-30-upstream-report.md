# 增量30：Region 坐标解释的证据分层与停止边界

基线 `eecb5c4d6c0d09aa28a6f2c59d4ad781fe244b62`；固定公开上游 `/workspace/ofdrw-upstream-reference`，`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`。已读 AGENTS。只读源码/既有参考资料；无网络、安装、新依赖、产品/Git修改或产品全套运行。仅本目录写证据。

## 决策与证据等级

本轮采用 **非零 Boundary + identity graphic CTM + 纯 world 平移** 的实用扩展，但必须按三层表述：

1. **直接通用条文**：本地扫描 GB/T33190 §8.1.3–8.1.5（PDF32/印刷25）规定普通图元内部数据的 Boundary 左上角局部空间、毫米单位和矩阵规则；表34（PDF58/印刷51）规定 Boundary 属于当前页面/容器空间，CTM 是对象空间内的图元矩阵。
2. **有依据的适配选择**：将对象 Action.Region 的路径视为上述内部图形数据，identity CTM 时采用 `worldHit = Boundary.XY + Region.localRect`；其宽高不变。纯平移只改 Boundary，原 Region 点保持不变。这个选择与既有图元局部路径约定一致，但不是 action 专属条款直接给出的公式。
3. **仍未证实**：所读 Action/Region 专属条文与固定 Java 模型没有明确说 Region 采用对象空间，也没有真实 Region 命中 evaluator。没有第三方 OFD viewer GUI 命中控制，不能宣称排除了 page-space 解释、完整规范合格或普遍 API/行为 parity。独立几何证明只证明选择后的数学一致性。

因此不得把这里的分析写成“已确认所有 Region 都是 Boundary-local”。在这个明确解释下交付有限适配，继续拒绝未证的 graphic CTM 参与、非平移源变换、非空绘制 Clips、部分 hit 裁剪和更广 Region 几何。除非出现新的专属条文/独立 OFD hit oracle，不再用重复 getter/序列化实验追逐通用 Region CTM；转向下面的复合对象链。

## 直接证据与其边界

| 固定证据 | 直接支持的结论 |
| --- | --- |
| `core/pageDescription/CT_GraphicUnit.java:40-85,145-167`；标准 PDF58/印刷51 表34 | Boundary 是当前 page/container 空间矩形；graphic CTM 是内部图元矩阵。标准和源码都没在此写 action Region 的组合式。 |
| 标准 PDF32/印刷25 §8.1.4 | 一般图元内部数据（举例路径、裁剪数据）以 Boundary 左上角为局部原点。这是本轮局部解释的依据，不是已观察的 Region viewer 行为。 |
| 标准 PDF57–58/印刷50–51 图45/表34 | Actions 是 graphic child，Action 事件类型为 CLICK；相邻 Clips 行**明确**说对象空间，但 Actions/Region 没有相同的专属坐标声明。不能因 XML 结构相邻直接搬用 Clips 规则。 |
| `core/action/CT_Action.java:60-83`；标准 PDF80/印刷73 表51 | 可选 Region 指定 activation；省略时使用所属图元/页面的外接矩形。没有定义显式 Region 的原点或 graphic CTM 参与。 |
| `core/graph/tight/CT_Region.java`、`CT_Area.java`、`method/Line.java`、`Close.java`；标准 PDF61–62/印刷54–55 | 闭合 Area path、Start 与 Line.Point1/Close wire；getter 是原始模型，不是 world 变换。 |
| 标准 PDF113/印刷106 AnnexA.6；PDF115–116/印刷108–109 | CT_Action sequence 为 Region 然后 action choice；Region/Area 没有 CTM/DrawParam/Boundary/Rule 属性。缺少 Region 自己的 CTM 不证明它忽略外部 graphic CTM。 |
| `core/pageDescription/clips/Area.java:56-79`、`Clips.java:84-116` | 另一种裁剪 Area 的 CTM 进一步变换对象空间内 Path/Text；TransFlag 控制外部 CTM 参与。这不是 Region Area，也没有证据可以将该标志套在 Region 上。 |
| `core/basicStructure/pageObj/Template.java`、`CT_TemplatePage.java`；标准 PDF25–26/印刷18–19 | Template reference 只有 ID/ZOrder，没有放置矩阵/缩放。第一层模板内容共用 world，不能把其 Area 变成 auto-fit 或居中变换。 |
| `reader/OFDReader.java:315-320,373-395,507-544`、`layer/Type.java` | 实际 Java drawing 缺失 reference ZOrder→Body；Area 则 host→最高 definition ZOrder 的 template（同级首个）→CommonData→A4。沿用已审行为，不把 Area 回退优先级改成新的几何偏移。 |

`source-evidence.json` 保存带固定 URL/原行号的少量 MIT Java 原文；`source-manifest.json` 给出完整源文件与标准 PDF 哈希。标准页仅在内存目读，不重新分发扫描页。仓库内标准 PDF 不因此取得根 MIT 再分发许可。

## 独立方程与分离反例

独立 `geometry_oracle.py` 仅用 Python Fraction，不引用/执行产品 AffineMatrix/Box。`geometry-checks.json` 的18条断言通过；它不是外部 OFD hit oracle，也不证明任意 IEEE754 输入都精确无舍入。

六参数矩阵约定为 `C(x,y)=(a*x+c*y+e, b*x+d*y+f)`。普通局部绘制几何先 C 后 Boundary 平移，即 `p·C·T_B`；`p·T_B·C` 一般不同。例如 `p=(2,3)`、`B=(40,50)`、`C=(2,0,0,3,4,5)`：前者 `(48,64)`，后者 `(88,164)`，重复 C 又变为 `(60,97)`。这证明顺序错误能产生显著差异，**不**据此断言 action Region 应参加 C；本轮只接受 C=I。

所选适配：`R=(45,55,10,5)`，`B=(40,50,100,100)` → world `(85,105,10,5)`。未证的 page-space 候选则仍是 `(45,55,10,5)`。两者都可完整位于 owner Boundary 与页面内，因此“都在边界内”不能判别解释。点 `(86,106)` 只命中局部解释，`(46,56)` 只命中 page-space 候选；这些是真实第三方 OFD viewer 未来应区分的点，不是本次已经做过的 viewer 测试。

纯平移 `W=T(7,-11)` 时 `B'=(47,39)`，原局部 R 不变，world→`(92,94,10,5)`。现有 composition 重置内部矩阵的形式满足：

`C' = I·T_B·W·T_(-B') = I`。

该等式说明纯 world 平移在所选局部解释下可闭合；比例/quarterturn/剪切通常留下非identity C'，会重新引入未证 CTM 参与，所以仍 Unsupported。即使某个一般变换最终产生轴对齐 envelope，也不能因此放行。外部源平移和目标页旋转分开：目标页 `(10,20,100,80)` 的点 `(40,60)` 顺时针90度后为 `(50,50)`，源 hitRect 不动。

PDF 仍只按实际 **world** hit rectangle 减 host PhysicalBox 原点、翻 Y、mm→pt。对 world `(85,105,10,5)`、host `(10,20,210,297)`，`k=72/25.4`，PDF Rect 为 `[75k,207k,85k,212k]`。不能再加一次 Boundary、模板 Area 或内容流 CTM。一个支持的矩形映射一个 Rect，不用 envelope 扩大可点击区域。

## 交付约束与未知裁剪语义

- raw Region.Rectangle 保持**局部**值；OfdObjectLink/ResolvedObjectLink 的 HitBox/HitTest、Reader viewport、PDF、merge、模板实例与 CLI inspect 必须统一使用转换一次后的 world 值。不能原 raw 值与解析 world 值混用，不能在重绑定时反复加 offset。
- 用局部 `(0,0,owner.Width,owner.Height)` 校验 Region 属于 owner；仅 actual world hitRect 校验每个 host viewport。非零 PageArea/PhysicalBox 原点影响设备/PDF viewport 转换，不另外移动 Region 数据或模板定义。
- 只允许源 **world 纯平移**；非identity输入 graphic CTM（包括其纯平移）、比例/旋转/剪切、未知 ancestor transforms 继续拒绝。输入图元 CTM 与编辑的外部 world 平移不是同一层操作。
- Boundary 明确裁剪的是**绘制**。是否所有 Region activation 还受 Boundary、Clips、Visible、Alpha、遮挡顺序以完全相同方式约束，现有专属证据不足。owner containment、hidden/active-Clips 拒绝是适配边界，不是假装已经实现这些一般交互语义。
- 当前可接受的有效空 Clips 不含几何，保持既有规则。非空 Clips 的 TransFlag、Area CTM、stroke/text clipping 只存在于已审绘制链，不能据此推出 Region clipping。对部分 hit 不 clamp；source viewport 需要新增 active Clips 时继续明确拒绝。
- 同一模板的局部矩形→其 graphic Boundary offset→共享 world，再针对每个 host 校验；不加 template PhysicalBox origin，不 auto-fit。保留原 reference ordinal/source part/ObjectID/reader-document scope 和256/4096实例预算、alias/failed-cache/累计工作边界。
- 源 Region 原文与 target 分开保存。目标页重排/旋转只重绑定 Dest；源平移只动源 Boundary。collector/identity staging/模板 flatten 不得丢 Region、把它替换成 owner Boundary 或写错 Region→Goto 顺序。

## 已知 Java getter false 保持

重用增量29已经执行、哈希留存的 `java-probe.json`/`probe-checks.json`，本轮不再重跑同一个 getter。规范 Region-first 时原 `CT_Action.getAction()` 抛“未知的动作类型：ofd:Region”，其兼容性仍 **false**；显式 getRegion 和按名字查询 Goto 是不同路径，不是旧 API 已修好。原 raw getter 改 CTM 后值不变没有验证任何 hit 坐标解释。

## 下一项高价值核心链：可复用 CompositeObject 矢量资源

建议本轮有限 Region 平移闭合之后，立即转向 **ofdrw-core 的复合对象/矢量资源纵向链**，再接 Reader/Graphics/Converter/Tool，而不是继续扩 Region CTM/多 Area。具体五个固定文件：

1. `core/compositeObj/CT_Composite.java`：特殊 graphic，通过 ResourceID 复用矢量内容。
2. `core/compositeObj/CT_VectorG.java`：ID、Width/Height、Content，以及可选 Thumbnail/Substitution；Width/Height 明确声明超出范围裁剪。
3. `core/compositeObj/Content.java`：以 CT_PageBlock 表示内容。
4. `core/basicStructure/pageObj/layer/block/CompositeObject.java`：实际页内对象及 ResourceID。
5. `core/basicStructure/res/resources/CompositeGraphicUnits.java`：资源集合实际 wire 是 `CompositeGraphicUnit`，不是 `VectorG`；add 会改名，get 也按此名取。

现有 .NET ResourceModels 已保留 CompositeGraphicUnit raw descriptor，但并未解释/绘制它。这一链能让重复标识/图文符号从“读到但不能显示”变成真实 renderer/PDF 内容，复用已经工作的 Path/Text/Image、资源作用域和有界场景。第一片应是严格单层、无递归/循环、没有 actions/Region、无未审 opacity-group/thumbnail fallback 的可解析、可展开、可输出纵向切片；不是仅加一个看似可用的模型 API。维持现有总 expanded-object/resource/part/work预算，先计数后展开；明确拒绝 wrong-kind/missing resource/nested composite。

它也有需要**测量**而非猜的现成语义差异：上游 `converter/AWTMaker.java:619-665` 的旧方法注释声称 Width/Height 缩放，而实际执行体注释与代码不做该归一化、不额外加 Boundary 平移，只组合 composite CTM 与 parent；`PdfboxMaker`/`ItextMaker` 则传 composite Boundary/CTM 给下层。不要任选一条注释复制结论。好处是这里有真实 Java renderer 执行路径，可用已审本地工具做独立像素/几何控制（不像 Region 只有 DOM getter）。应先固定 unit-size、offset、CTM、裁剪、资源作用域的分离 fixture，再按已声明的标准/兼容策略实施。没有新依赖、没有复制第三方 renderer 实现的必要。

推荐完成证据：同一资源在两个实例的不同位置/尺寸语境重用；缺资源/错类型/递归拒绝；resource nominal边界和child Boundary裁剪；zero/nonzero origin与矩阵顺序；原生/PDF可观察输出与独立参考；merge/编辑复用时 ID与嵌套font/media引用不损坏。遇到 Java renderer 差异继续保留 known-false，不用它掩盖全部迁移尚未完成。
