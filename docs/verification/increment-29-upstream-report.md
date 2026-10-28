# 增量29：显式对象/模板 CLICK Region 的证据边界

产品基线 `e3db96576405f04da8c5e46b29366173a5fbe3ef`；只读固定公开上游 `/workspace/ofdrw-upstream-reference`，提交 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`。没有联网、下载、安装、新依赖、产品/Git修改或产品全套测试。仅本证据目录新增报告、自有参考控制及其输出。

## 结论：可以交付的最保守 floor

按主线程最终选择，限制为一个内部 CLICK/Goto、一个 Region、一个 Area 的正轴对齐矩形：`Start + 3 Line + Close`，或在 Close 前额外出现一条**精确返回 Start**的 Line。拒绝 Move、多 Area、曲线、其他子路径、未知/外来属性或元素。输出采用**Region 在前、Goto 在后**的已证规范顺序；解析可兼容两序，但不能据此声称两序都符合规范。

owner Boundary 的 X/Y 必须精确为 `(0,0)`；graphic CTM 必须省略或数值上严格 identity；不带 drawing Clips；Region/Area 上的 CTM、DrawParam、Rule、Boundary 等属性均拒绝。输入 host TextObject/PathObject 或第一层模板中的相同对象可用；不增加图像或其他对象类别的隐含支持。

这是已考察的 **page-world 与 Boundary-local 候选解释重合**的 floor：Boundary 平移为零、graphic CTM 为 identity，因此这两种候选的坐标值相同。它不是对某一 OFD viewer 的真实命中行为证明，也不是完整规范或所有可能解释的证明。不能从 Java getter 数值不变推断 Region 忽略 CTM。

只有实际矩形 hitRect 需要同时落入 owner Boundary 和解析后的 host PhysicalBox/ApplicationBox；不要求整个 owner Boundary 在 host viewport 内。部分越界明确拒绝，不扩大 envelope、不钳位、不丢掉区域。模板沿用已证无几何放置变换的同 world 实例模型，每个 host 实例独立校验；不根据模板 Area 自动缩放、居中或平移。

保留同坐标 basic merge、复制/重排/删除源页、不会改变源图元几何的页面操作；对带 Region 源发生的任何非identity几何变换先明确拒绝。**连 Boundary 平移或 graphic CTM 纯平移也不能凭此 floor 放行**：前者退出零原点重合条件，后者重新引入 CTM 参与歧义。目标页单独旋转可继续按现有目标作用域映射 XYZ，不得把源 hitRect 一起变换；若被旋转页本身也含 Region 源，则其源约束仍须拒绝。

## 逐条原源码证据

以下路径均相对固定上游；`source-evidence.json` 保存精确行号、小段 MIT 原文及每个原文件 SHA-256，`source-manifest.json` 另含产品基线与已审 Java 类/依赖哈希。所有链接指向固定提交，不是活动 master。

| 原源码 | 已证明的事实；不应额外推断的内容 |
| --- | --- |
| [`core/action/CT_Action.java:60-83`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/action/CT_Action.java#L60) | Region 可选；缺省使用所在图元/页面外接矩形。此段没有定义显式 Region 相对哪一个 CTM 的变换算法。 |
| `CT_Action.java:93-115` | setter 删除旧 action kind 后追加新 action；`getAction()` 却只分派第一个子节点。Region-first 会把 Region 误分派成 OFDAction。 |
| [`core/graph/tight/CT_Region.java:9-13,34-49`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/graph/tight/CT_Region.java#L9) | Region 是一系列闭合 Area；add/get 保留模型顺序。没有 Region CTM API。不是 rectangle Box 字符串。 |
| [`core/graph/tight/CT_Area.java:28-47,82-117`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/graph/tight/CT_Area.java#L28) | `Start` 是 ST_Pos 属性；命令 children 支持 Move/Line/QuadraticBezier/CubicBezier/Arc/Close。没有 Region Area 的 CTM/DrawParam API。 |
| [`core/graph/tight/method/Move.java:33-64`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/graph/tight/method/Move.java#L33) | Move 的 Point1 属性设定新的当前绘制点。它在一般 wire 中存在；本 floor 明确不支持，不能偷偷忽略。 |
| [`core/graph/tight/method/Line.java:34-65`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/graph/tight/method/Line.java#L34) | Line 的 Point1 是线段终点属性。缺失时 getter 返回 null，但 `toString()` 会回退 `L 0 0`；不能用该回退修补非法输入。 |
| [`core/graph/tight/method/Close.java:5-8,18-25`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/graph/tight/method/Close.java#L5) | Close 回到当前子路径起点；wire 为无点属性的 Close 元素，不是 Point1。 |
| [`core/basicType/ST_Pos.java:42-51`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/basicType/ST_Pos.java#L42) | 模型解析两个数；不是页面/对象坐标转换器，也不进行有限性/矩形合法性完整验证。安全适配器应独立严格验证。 |
| [`core/pageDescription/CT_GraphicUnit.java:40-82,145-167`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/CT_GraphicUnit.java#L40) | Boundary 属于当前页面/容器空间，裁剪超出该矩形的绘制；graphic CTM 是对空间内图元的矩阵。没有 action Region 命中实现。 |
| [`core/pageDescription/clips/Area.java:56-79`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/clips/Area.java#L56) | **另一种**裁剪 Area 才有 CTM，其注释指定对对象坐标系中的 Path/Text 进一步变换。不得把此类型的属性移植给 Region Area。 |
| [`core/pageDescription/clips/Clips.java:84-116`](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/clips/Clips.java#L84) | TransFlag 在裁剪序列中控制外部 CTM 参与，默认 false。不是 Action/Region 的属性。该文件另有“交集/并集”注释不一致，不能用某一条注释替代实际已审裁剪实现。 |
| `core/OFDElement.java:216-230` | 通用 DOM set/add 是元素替换/追加；它没有执行 XSD 校验或几何变换。未知属性被模型保留不表示规范允许。 |
| `core/action/actionType/OFDAction.java:25-45` | action 分派支持 Goto/URI/GotoA/Sound/Movie，不支持 Region；解释原 getter 的已知异常。 |

对固定各模块 main Java 的 `getRegion()`/`CT_Region` 使用检索，未找到 Region 激活几何/命中实现；相关命中只在模型声明/构造路径出现。因而原 Java getter 是 **wire oracle**，不是 Region viewer hit oracle。

## 本地规范核对：能与不能证明的部分

仅内存渲染/OCR/目读已存在的扫描 PDF `GBT_33190-2016_电子文件存储与交换格式版式文档.pdf`，没有重发原页图片或整段规范文本：

- PDF32 / 印刷25，§8.1.3–8.1.5：page mm 空间；对象内部数据使用外接矩形左上角局部原点；矩阵空间规则。该一般条文为局部空间解释提供依据，但本次不据此猜定 action Region 参加 graphic CTM 的具体规则。
- PDF61–62 / 印刷54–55，§9.3.1、表37、图51、表39：Region/Area 的 Start、Line.Point1 和 Close 语法、当前点/闭合规则。
- PDF80 / 印刷73，图73/表51：可选 Region 以及缺省外接矩形；未给显式 Region 的 CTM 组合公式。
- **PDF113 / 印刷106，Annex A.6 Definitions.xsd**：`CT_Action` 的 sequence 是可选 Region，然后 Goto/URI 等 choice。输出 Region-first 已有独立于 getter 的明确依据。
- **PDF115–116 / 印刷108–109，Annex A.6**：完整 `CT_Region` 是 Area 序列；Area 内命令 choice，末尾只有必选 Start 属性；未声明 CTM/DrawParam/Boundary/Rule。因此拒绝这些 Region/Area 属性，不只是根据 Java API 缺席猜测。

此前 Java Dest scalar-child wire 与扫描规范属性形式的差异仍单独保留。本轮不为绕过 `getAction()` bug 改坏已证 Region 顺序，也不把既有 Dest 差异说成已修复或完整 schema 合格。

## 已执行隔离 Java 控制

使用现有 Java21 source launcher、已审固定 Java classes/dependencies，`RegionWireProbe.java` exit0；没有产品运行或新依赖。`java-probe.json` 留完整命令/stdout/stderr；`probe-checks.json` 将28条 raw/getter 断言、4条独立 XML 检查与原 API known-false 分开记录。

- `region-first.xml` 实际次序 `[Region,Goto]`，Event=CLICK，单 Area，Start=`2 3`，三条 Line.Point1=`12 3`,`12 8`,`2 8`，最后空 Close；DOM 回读数值/命令保持。
- 显式按名字取 Goto 再构造 Goto 子类型，target 为 CT_Dest、PageID=7。**这是替代查询路径，不是原 `CT_Action.getAction()` 已兼容。**
- 原 `getAction()` 在规范 Region-first 下仍抛 `未知的动作类型：ofd:Region`，在 `probe-checks.json` 中兼容性保持 `false`，仅“预期异常已观察”为 true。
- `goto-first.xml` 证明旧 DOM/getter 接受逆序；这不是规范输出依据。`repeated-start-line.xml` 与 `move-wire-control.xml` 证明对应 Line/Move wire；不把 Move 自动加入 floor。
- 改 owner CTM 为 identity、平移、缩放、quarterturn，或改为非零 Boundary，Region.Start getter 都仍返回 raw=`2 3`。这仅表明 getter 不计算 world 命中；不能证明实际 Region 独立于 CTM/Boundary。
- CT_Region/CT_Area 无声明 CTM API；不同 `clips.Area` 有 CTM getter。通用 addAttribute 可让 Region Area 的未知 CTM 原样经过 DOM，**不能**证明其存在类型/规范语义。
- 缺失 Start/Line.Point1 getter 可返回 null；Line/Move 字符串却回退 `0 0`。适配器不能用这些模型容错造出假的有效矩形。

## PDF 等价表达和实现风险

1. **一个实际矩形，一个 `/Link` `/Rect`。** 不对其他路径取外接 envelope；多个 Area、孔洞、绕向组合均仍 Unsupported。四个不同顶点必须形成正面积、闭合、不自交、每边精确平行一条轴的矩形；可接受任一起始角和两种遍历方向，序列化可规范化。可选重复起点 Line 必须精确相等，不能借 epsilon 吞掉非矩形小边。有限数、端点不塌缩、现有尺寸/工作上界均需先验证。
2. floor 下 raw Region 数值就是候选解释重合的 world hitRect。PDF 源矩形由 host PhysicalBox `P` 转换：`k=72/25.4`，`[(x-P.X)k,(P.Y+P.Height-y-h)k,(x+w-P.X)k,(P.Y+P.Height-y)k]`。不要再次套 graphic CTM、模板 Area 偏移或内容流 CTM。目标 Dest 按既有 document/page scope 映射，独立于源 rectangle。
3. `ObjectLinkCollector.Finish` 现在重建只有 Goto 的 Actions；`PageComposition` 从 stripped staging 恢复的 Actions 同样只有目标。Region 必须在 typed/raw source identity 中携带，目标重绑定后仍 Region-first，不能把它抹掉或替换成整个 owner Boundary。
4. Merger 中的 `Area` allowlist 现在是裁剪 Area（CTM/DrawParam + Path/Text）；新增 Region Area 必须按祖先上下文严格区分。不能全局扩大同名 Area 属性/孩子。先验证输入的全部 Region 结构再执行 Remove/clear，保留已有原子错误与 unknown/refusal 行为。
5. 只校验实际 hitRect 的前提下，owner Boundary 可超出 host viewport。现有 composition 会因**整个 Boundary**越过 piece.Viewports 自动插 drawing Clips，即使 world identity；这会让输出违反 floor。须避免语义冗余的新 Clips，或在输出前明确 Unsupported；不能通过放宽 no-Clips 或偷偷要求整个 Boundary 在 viewport 内掩盖。
6. crop 只在整个实际 rectangle 仍位于解析后的物理/显示范围时接受；不裁掉一部分 activation。非identity源变换必须早拒绝，不能先 envelope 后“仍是矩形”而放行。已输入的非零 Boundary、纯CTM平移、Area/Region CTM 也都在 floor 外。
7. 第一层模板保留 `(reader,document,physical source,TemplateID,reference ordinal,ObjectID)` 身份。相同物理 Region 被多个 host 引用要逐实例校验与收费；编辑一份模板影响全部 host。原有 alias/attachment payload/cross-role/未实例化/嵌套模板限制继续保留。
8. 一个 link 最多一个 Area、4或5条 command、4个唯一顶点、最多5组输入点；此增量无新的矩形倍增因子。继续保留256 expanded links/host、4096 retained/resolved/output instances、已有页 XML/输入字节/缓存 scope 与失败计费限制。未知或过量结构应在创建额外数组前拒绝。
9. Basic merge/reorder 可原坐标复制并延迟重绑定 target；保留重复源实例与 first-surviving-target policy。Navigation Set/Clear、附件/注释叶编辑的 fresh-validation 必须验证实际 Region link，不能只确认文档书签模型。
10. 保留 no-write-on-error、failed editor operation 不变状态、源身份/日期、无关 part/附件字节，以及规范 Region 顺序与原 getter known-false。独立 PDFBox/pypdf 可验证矩形/目标/page refs；不能据其成功声称原 OFD viewer GUI 命中行为、schema 全合格或一般 Region 变换已经得到验证。

## 引用与许可

上述 Java 原文引用来自固定公开 MIT 上游。`upstream-MIT-LICENSE.txt` 保留完整上游许可与 `Copyright (c) 2020 Quan guanyu`；`source-evidence.json` 每条给出固定提交 URL、原行号与原文件哈希。没有复制第三方实现进产品。自有 Java probe 标为 MIT。

上游仓库内扫描标准的存在**不证明**它受根 MIT 许可。本报告只保留页码/章节定位、自己的语义归纳与 PDF 文件哈希，不重新分发该标准全文/页面或宣称其再分发权。Java wire controls、规范页定位、产品实现建议和未知的 viewer 语义在证据中分别标识。
