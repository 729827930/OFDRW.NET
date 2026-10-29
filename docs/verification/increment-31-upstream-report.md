# Increment31：单层 CompositeObject 矢量资源证据与建议边界

只读产品基线 `5c54b4dfdbc38f30240fa5e8a301c7dfd1fb8071` 与固定公开上游 `/workspace/ofdrw-upstream-reference`，`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`。已读 AGENTS。没有联网、安装、新依赖、产品/Git修改或产品全套测试；本目录只保存自有样例/参考适配器、隔离编译产物与证据。未改原 Java 源码。

## 直接规定、适配选择、已测差异

**直接规定**：本地扫描标准 PDF78–79/印刷71–72，§13/表49–50：Composite 是继承普通 graphic 特性的特殊图元，ResourceID 引用 CT_VectorG；Width/Height 是矢量图像自身宽高，超出部分裁剪；Content 是 CT_PageBlock。没有按 wrapper Boundary 尺寸自动 fit 的公式。Thumbnail/Substitution wire 是 ST_RefID 孩子，尽管说明文字称图像文件，也不能直接当成任意文件路径或外部 URL。

**有依据的适配选择**：结合普通图元 §8.1/Boundary-local 规则，child 自身局部数据→child CTM→child Boundary 平移→wrapper CTM→wrapper Boundary 平移。unit nominal 区域取局部 `(0,0,Width,Height)`，单独裁剪；再与 child Boundary、wrapper Boundary、支持的已有 drawing Clips 以及页面 viewport 相交。Width/Height 只约束 nominal 范围，不自动缩放到 wrapper Boundary。章节13没有逐项给出这套完整嵌套公式；须标明一般规则的应用，而非声称所有原后端已等价。

**实际原后端并不一致**：`AWTMaker.writeComposite:637-665` 执行体不使用 nominal Width/Height、不额外加 wrapper Boundary 平移，也未在该方法施加 nominal/wrapper Boundary 矩形裁剪。其旧方法注释曾说按宽高比例映射，后面执行体注释却明确反对该缩放；不能只引用某一段注释。`PdfboxMaker:314-321` 则把 wrapper Boundary/CTM/Alpha 传给下层。以下原代码参考确认了差异，不能把任一后端的全部输出当成规范 oracle。

## 实际隔离参考：12个自有无字体 Path 样例

`CompositeReference.java` 使用已有审核过的 Java/AWT、UJMP、PDFBox 依赖。现有 AWT classes 没带 PdfboxMaker；仅将**固定原始 PdfboxMaker.java** 编译为本目录一个 class，未执行 Maven或下载依赖。`java-reference.json` 保留命令和原 stdout/stderr；12个样例均得到 AWT PNG、PDFBox PDF及其 PNG，共24PNG+12PDF。所有 AWT fontCache=0；没有 Text/Image/字体资源。PDFBox 默认 Type1 类初始化触发系统字体缓存日志，留存于隔离 home，不代表样例绘制了字体或下载字体。

对透明 AWT PNG先合成白背景再分析；原图字节保持。初版 RGB-only 分析把透明背景误当黑色，已单独保留并纠正分析，未改 renderer、参考图或容差。

所有尺寸均为 mm，参考分辨率8px/mm；表中 bbox 已换回 mm：

| 控制 | 原 AWT | 原 PDFBox | 应保留的结论 |
| --- | --- | --- | --- |
| nominal20×12，wrapper40×24，child形状(2,3,4,5) | (2,3,4,5) | (2,3,4,5) | 两者实际均不 auto-fit。 |
| wrapper Boundary=(30,20,20,12) | (2,3,4,5) | (32,23,4,5) | Boundary定位存在已测差异；本轮选普通local规则，不隐藏 AWT差异。 |
| nominal4×5，child形状(2,3,8,7)，wrapper较大 | (2,3,8,7) | (2,3,8,7) | 两者均未裁到 nominal；按表50应保留的矩形为(2,3,2,2)。 |
| wrapper4×5，nominal较大，同child | (2,3,8,7) | (2,3,8,7) | 两者均未按 wrapper Boundary 进行所选普通graphic裁剪；不能复制该缺失。 |
| wrapper CTM纯平移(15,8)，zero Boundary | (17,11,4,5) | (17,11,4,5) | 此分离样例一致，不证明所有层级组合。 |
| wrapper CTM scale(2,3)，zero Boundary | (4,9,8,15) | (4,9,8,15) | 此分离样例一致。 |
| wrapper Alpha=0 /128 | 仍纯红、不透明 | 透明 / 白底半透明红 | AWT忽略wrapper Alpha。 |
| child Alpha=128，wrapper缺省255 | 白底半透明红 | 纯红不透明 | PDFBox wrapper默认255覆盖了child Alpha。 |
| wrapper DrawParam蓝，child无own色 | 蓝 | 黑 | 不能宣称继承链已在两后端相同。 |
| Public DP7蓝、host PageRes DP7绿 | 蓝 | 蓝 | Java只加载公共/文档，忽略页资源；这不是 shadow 优先级的规范裁决。 |
| 两wrapper复用一个unit，CTM平移不同 | 两个实例 | 两个实例 | 同一子ID定义可多次绘制，instance身份不能只用child ID。 |

`reference-checks.json` 的22条断言确认上述**观察**，另将8个所选规则/直接裁剪期望与原输出不兼容的实例保持 `compatible:false`。DrawParam后端差异、PageRes语义未证另列。不能把“观察断言通过”写成原实现/整个新功能全部通过。

## Alpha、DrawParam 与资源作用域

- `StyleResolver:14-17,64-105,192-196` 明确只继承线型/绘制参数颜色，不从父scope继承 Alpha、Fill/Stroke开关。AWT `objectScope:522-539` 把 wrapper DrawParam 与inline线型加入 OBJECT scope，然后COMPOSITE child继承该scope；这解释蓝色继承，但没有wrapper Alpha组语义。
- Alpha group 不能随便降为每child乘Alpha：两个不透明重叠child分别乘1/2，重叠opacity=3/4；先合成不透明group再整体1/2则为1/2。标准所读条文没有完整描述isolated group透明度。本轮 wrapper Alpha仅省略/255是合理边界；child已有Alpha可按普通graphic处理，不能复刻PDFBox的默认255覆盖。
- 初片拒绝 wrapper DrawParam、inline线型/颜色、Composite所在host Layer DrawParam，除非另有已证且测试过的级联策略。child自己的DrawParam/色彩可以复用现有已审解析，但其ResourceID/Relative/ColorSpace/Font/Media闭包必须明确；不能让兄弟实例污染共享原XML。
- 标准 PDF13/印刷6 表2与 `ST_ID.java:6` 直接说ID应在文档内唯一；ST_RefID引用文档内定义。PDF30/印刷23 §7.9只给公共/页资源作用范围与声明位置，没有共享unit遇PageRes同ID替换时的细则。故重复ID shadow样例是**故意歧义控制**，不是规范有效输入。
- `ResourceManage.loadDocRes:487-498` 只载PublicRes后DocumentRes，明确“页面资源，暂时忽略”；每类map按ID覆盖。Composite加载也只是clone+put，没有definition catalog身份。不能凭Java蓝色输出认定 child refs 应固定用definition-document catalog。
- **建议首片拒绝作用域歧义**：解析unit与child引用时保留source reader/document、unit声明part、实例page/template catalog；闭包在声明可用scope与使用scope若同ID解析到不同descriptor/sourcepart/dataPath，拒绝。共享document unit所缺引用仅在某一PageRes补定义也先Unsupported。page-local unit可另设明确同scope规则；不能静默从任意最后一个PageRes凑闭包。
- 已确定的字体/媒体二进制路径仍按其**各自资源声明**的Res/BaseLoc解析，不能统一改成unit资源文件的BaseLoc。依赖shadow、同物理XML跨文档alias、wrong-kind资源必须在cache/dedup键中保留差异。初片不要按unit raw XML哈希跨scope合并；安全复用只限相同已解析闭包。

## 独立几何与建议flatten plan

`geometry_oracle.py` 只用 Fraction，不调用产品或Java矩阵。20条独立断言在 `geometry-checks.json`，不声称IEEE754或所有viewer实现已经验证。

行向量表达：`pWorld = p·Cchild·T_childBoundary·Cwrapper·T_wrapperBoundary`。最终输出child Boundary取wrapper Boundary，childCTM取`Cchild·T_childBoundary·Cwrapper`，普通renderer再加wrapper Boundary一次即可；不重复加，不按Width/Height auto-fit。

例：childB=(2,3,12,10)，childC=translate(1,2)，wrapperC=(2,0,0,3,4,5)，wrapperB=(30,20,40,30)。局部点(1,1)应为world(42,43)；flatten矩阵为(2,0,0,3,10,20)，再加wrapperB同样得到(42,43)；误加两次wrapperB则变成(72,63)。

三个独立clip：

- child Boundary在unit坐标中，经`Cwrapper·T_wrapperBoundary`，**不套childCTM**：world(38,34,24,30)。
- nominal(0,0,10,8)经同一wrapper变换：world(34,25,20,24)。
- wrapper Boundary本身保持当前parent/world空间(30,20,40,30)，不先经wrapperCTM再envelope。

三者交集为(38,34,16,15)。必须增加不同 Clip groups 取交，不能把三个 Area塞进同一个group变成并集。旋转/剪切后的child/nominal边界是四边形，不得替换为envelope扩大可见范围。

若child原有Clips，保留其Path/Text内部矩阵；把Area矩阵重写为 `A·(TransFlag?Cchild:I)·T_childBoundary·Cwrapper`，设置外层TransFlag=false，然后普通clip管线加最终wrapper Boundary一次。这避免逆矩阵，并与原语笔宽单位一道变换。独立例中false/true分别world(41,40)/(43,46)。若实现不能完整保留现有clip/pen语义，应明确拒绝，不能先删Clip再flatten。

wrapper自己带active Clips可继续首片拒绝；若以后支持，它与nominal/child/owner也必须取交，不应覆盖原child约束。模板实例保留既有同world规则，不引入模板Area fit；最终再与该host物理/显示viewport相交。

## 五个精确新source bindings与现有集成点

五个文件在基线inventory都为Pending；本调查不改inventory、不将其标Partial：

| 固定上游主源路径（均在ofdrw-core/src/main/java/org/ofdrw/core/） | 首片应有真实行为 |
| --- | --- |
| `compositeObj/CT_VectorG.java` | immutable Width/Height/Content、严格有限正尺寸、保留child顺序/原XML；typed nominal区域与实例化。Thumbnail/Substitution首片拒绝或仅显式保留且render/export拒绝，不猜fallback。 |
| `compositeObj/CT_Composite.java` | ResourceID与普通graphic Boundary/CTM/Visible/允许的Alpha属性，绑定实际矢量资源；无actions。 |
| `compositeObj/Content.java` | CT_PageBlock内容容器的有界primitive/PageBlock遍历；不是page Content/Layer，也不接受嵌套Composite。 |
| `basicStructure/pageObj/layer/block/CompositeObject.java` | 页/模板中的实例ID；typed wrapper读写、实例transform、明确whole-wrapper编辑。 |
| `basicStructure/res/resources/CompositeGraphicUnits.java` | collection读取/写入；实际resource元素名是`CompositeGraphicUnit`。ID必需；不能输出`VectorG`作为collection孩子。 |

支撑证据：reader `ResourceManage`资源定位/clone、`PageBlockType`/`CT_PageBlock` dispatch顺序；converter `AWTMaker`、`PdfboxMaker`与style链；现有.NET `ResourceModels`只有raw Composite descriptor，`ResourceCatalog`给scope/dataPath，`GetDrawingSequence`保留模板source，`OfdMerger.Rebind/ReferenceKind`与`PageComposition`负责ID/资源/几何。后者不能继续把所有ResourceID当MultiMedia；Composite ResourceID必须按owner类型映射CompositeGraphicUnit。

## 严格单层纵向切片与风险

1. 真实read/write→有界closure→native/PDF可见输出→basic merge→wrapper/page edit一次贯通。允许已有primitive Path/Text/Image与其受支持属性；拒绝nested Composite/循环/Actions/Region/未知字段，wrapper半透明或未审style继承也拒绝。PageBlock只按已有非变换容器规则处理。
2. 共享unit定义中的child ID只定义一次；展开每个实例需要独立source/instance/child ordinal身份与全局fresh输出ID，不能把复用当重复输入ID，也不能把两个实例写成相同输出ID。MaxUnitID含unit与child定义；closure里不相关的冲突/非法ID不能被渲染跳过掩盖。
3. parse cache按物理规范part保留不可变模型；resolved closure必须带document/effective-scope identity；expanded实例另收费。limits继续共享已有XML/bytes/catalog/path-visits/definition/effective entries、每页100000expanded objects、4096layers等上界，不增加独立无限预算。预检乘法/重复引用、child/clip数量与字节后才分配；拒绝失败不扩大cache。
4. merge可以保留共享unit并按完整闭包重绑定，也可在明确支持的composition路径展开；不能只重绑wrapper ResourceID而遗漏unit里的Font/Media/DrawParam/ColorSpace/Relative，不能把不同closure的相同raw unit合并。新增clip/node/deferred output增长必须在保留前预留。
5. wrapper编辑只改变所选实例的外部world矩阵/Boundary，不原地改共享unit；子图元编辑先materialize/inspect，不能按child ID改坏所有实例。crop/nominal/owner/clip交集不能被新的Boundary envelope放大。部分不支持的样式/变换失败必须保持既有editor原子性和no-write-on-error。
6. 已有template/page资源、注释/附件/导航/链接在其他ordinary对象上保持原范围与字节/像素控制；“Composite不支持Actions”不能变成删除其他对象的动作。签名、权限、未知active结构与cross-role attachment alias编辑限制保留。
7. 不使用旧Java的忽略nominal clip、漏wrapper平移/Alpha或忽略PageRes来掩盖新实现错误。参考差异、未证规则、产品独立几何/PDF结构/Unicode和实例closure保真分别报告；不改历史视觉门槛。

## 证据与许可

`source-evidence.json` 给逐条固定Java路径/行号/引用；`source-manifest.json` 给五个核心映射、reader/converter/tool支撑、标准PDF、参考classes/JAR和自有产物哈希。MIT上游完整版权许可单独保留；未复制第三方renderer实现进产品。扫描标准仅保留页码与自己归纳，不重新分发全文/页面，也不宣称根MIT覆盖标准。

初始harness两次失败（取错repo父目录；已有AWT classpath未含PdfboxMaker）及透明PNG分析错误均单独保留。隔离编译随后成功，原源文件与参考输出未为通过检查而修改。PDFBox初始化的系统字体缓存日志保留。本调查没有产品构建/测试或新部署结果。
