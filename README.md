253验证提交`d074e5b3106c26f7d3a097acea7ae97798ba92ac`；27发布文件同提交/SDK10.0.403/Linux字节复现、35本轮Git文件回读、8份新旧PDF一致，旧77PDF仍失败。8个本轮关闭临时目录守卫回收54,706,176 B，仅/tmp实测释放，持久删除0；纠正8份交接/清单中的过时整形限制，冻结证据不改。 [追加记录](docs/verification/increment-253-completion.json)。

253接通不等计数的完整多源字符簇：Writer/Flow原子换行、原文一次及PDF搜索，支持有界多码到多/较少字形；等计数歧义和非名义定位仍拒绝。1811全套、23发布检查通过；独立5HB/19映射、77CLI/22PDF页/33同后端零差及双提取器原文一次核验通过。旧失败和未验边界保持。 [范围](docs/OVERLAP-CLUSTER-TEXT.md) · [证据](docs/verification/increment-253-overlap-cluster-text.json)

252产品提交`f56c9a5a9d9e4fef1f89b72a3e04a5e39972533b`；27发布文件同提交/SDK10.0.403/Linux字节复现，37Git文件回读及6份新旧PDF一致；旧77PDF仍字节失败。8个本轮关闭目录守卫回收94,949,376 B，仅/tmp实测释放，持久删除0。 [追加记录](docs/verification/increment-252-completion.json)。

252补齐单个Unicode标量到2–256名义横向字形的Writer/Flow输出、原文查询和PDF可搜索性，原文只保留一次；252当时多字符重叠簇仍拒绝，253已支持不等计数子集；等计数歧义及非名义定位仍拒绝。6专项、8批量回归、1806全套、23发布检查通过；独立66CLI/20PDF页/30同后端零差与双提取器原文一次核对，旧簇23HB/42零差回归通过。旧严格失败及未验边界保持。 [范围](docs/EXPANDED-SCALAR-TEXT.md) · [证据](docs/verification/increment-252-expanded-scalar-text.json)

最新243：[按阅读方向替换文字](docs/READING-DIRECTION-REPLACEMENT.md)补齐变长竖排/反向字段编辑；[交接](HANDOFF.md)优先于历史摘要，旧失败保持，完整迁移未完成。

251产品提交`4b25dabf641f5a94da1d9e7d2c78a4765abb9d0f`；27发布文件同提交/SDK/Linux字节复现、32Git文件回读、6份新旧PDF一致，旧77PDF仍失败；6个关闭目录守卫回收52,523,008 B，仅/tmp毛释放。 [追加记录](docs/verification/increment-251-completion.json)。

251推进簇模型：字体GSUB2可返回共享UTF16原文簇，插入不递归，部分重组范围归并，完整重组保留源字符。251当时Writer/Flow尚拒绝最终多字形簇；该限制已由252单标量及253不等计数多源簇子集部分替代，等计数歧义和非名义定位仍拒绝；最终单字形重组贯通中文多页输出编辑。5专项、1800全套、23发布检查及独立23HB/FontTools(含非BMP)、8OFD对象、92CLI/28PDF页/42同后端零差通过。旧type2输入未改，旧严格失败保留。 [范围及核心后续](docs/DECOMPOSITION-CLUSTERS.md) · [证据](docs/verification/increment-251-decomposition-clusters.json)

250产品提交`fab4b8a81099532d9ea1cb7bc5880f1af058360b`；27发布文件同提交/SDK/Linux字节复现、25Git文件回读、6份新旧PDF一致，旧77PDF仍失败；8个关闭目录守卫回收52,682,752 B，仅/tmp毛释放。 [追加记录](docs/verification/increment-250-completion.json)。

250多行重复表头API支持0–16前导行，统一整行/正文跨行组/超高文字图文分片，保留原逻辑索引和旧字符串0/1入口字节；6专项、1795全套和23发布检查通过。独立FontTools/四页计划核对40文字行及108网格边界，74CLI/32PDF页/48同后端零差通过。表头RowSpan仍缺；250阶段的ccmp分解缺口已由251–253部分补齐，旧失败及未验边界保持。 [范围](docs/MULTI-ROW-HEADERS.md) · [证据](docs/verification/increment-250-multi-row-headers.json)

249产品提交`291ea00468440c3196ba763ba7191ddad206dc99`；27发布文件同提交/SDK/Linux字节复现、28Git文件回读、6份新旧PDF一致，旧77PDF仍失败；6个关闭目录守卫回收51,687,424 B，仅/tmp毛释放。 [追加记录](docs/verification/increment-249-completion.json)。

249显式简单整形新增有界ccmp前置阶段（GSUB1/4/extension7），保留原文簇并接入固定文字/段落/表格；4专项、1789全套及23发布检查通过。独立20HarfBuzz/FontTools字形度量、8OFD对象、87CLI/28PDF页/42同后端零差通过。249当时类型2分解尚拒绝，现已由251–253覆盖有界子集；附标/上下文/复杂整形仍拒绝，旧严格失败及未验范围保留。 [范围](docs/CCMP-SHAPING.md) · [证据](docs/verification/increment-249-ccmp-shaping.json)

248产品提交`d99129e78b55ec03e58d23c283e857f22c6acb8d`；27发布文件同提交/SDK/Linux字节复现、21Git文件回读、6份新旧PDF一致，旧77PDF仍失败；7个关闭目录守卫回收51,785,728 B，仅/tmp毛释放。 [追加记录](docs/verification/increment-248-completion.json)。

248高层API/CLI创建与更新2–32段显式文字批注，独立位置、同样式，保留ID和透明页块；4专项、1785全套、23发布检查通过，独立60CLI/20PDF页/30同后端零差与FontTools字距核对通过。初始资源后缀分类探针错误已记录纠正；旧严格失败及未验边界不变。 [范围](docs/TEXT-CODE-EDITING.md) · [证据](docs/verification/increment-248-text-code-editing.json)

247产品提交`25c7a33e827613c6f4699e379c1ff66106a925f1`；27发布文件同提交/SDK/Linux原字节复现、69Git文件回读、6份新旧PDF一致，旧77PDF仍失败；7个本轮关闭目录守卫回收50,790,400 B，仅/tmp毛释放。 [追加记录](docs/verification/increment-247-completion.json)。

247补齐chunky GrayAlpha8 TIFF，明确非关联alpha，贯通中文OFD导入显示/PDF/SVG/旋转合并；4专项、1781全套和23发布检查通过。39libTIFF原始样本+独立公式一致，65CLI/8PDF页/12同后端零差；Pillow16异常+23直接RGBA严格差异保留，探针exit1。非完整TIFF、非全库视觉通过。 [范围](docs/TIFF-GRAY-ALPHA.md) · [证据](docs/verification/increment-247-gray-alpha-tiff.json)

246产品提交 `3d6ec47ccdde6c9168b41c64b68e42e8e9d4fe2b`；27发布文件同提交/SDK/Linux原字节复现、25文件Git回读、6份新旧PDF原字节一致，旧77PDF仍失败。8个关闭临时目录通过守卫回收90,169,344 B，仅/tmp毛释放，持久删除0。 [追加交付记录](docs/verification/increment-246-completion.json)。

246透明嵌套页块中的2–64笔路径批注，保留分支/空组/绘制顺序/隐藏笔画和全部ID，支持编辑转换合并。6专项、10旧分组、1777全套及23发布检查通过；独立75CLI/26PDF页/39同后端零差、8路径几何和99身份核对通过。仅透明组去除对照；244原6项默认失败、旧77PDF字节及其他旧失败未清除。 [能力与限制](docs/GROUPED-PATH-ANNOTATIONS.md) · [证据](docs/verification/increment-246-grouped-path-annotations.json)

245定位原生圆端帽/连接的14边采样相位差，新增显式四象限模式（CLI --round-strokes quadrants），13组原生零差；为保留137冻结画笔，默认6项失败不改。精确扫描逐轮廓缓冲保持原4MiB限制。7专项、1771全套及23发布检查通过；独立最小SVG4失败/2通过仅限定本机RSVG/Cairo，非全库视觉通过。 [原因和限制](docs/ROUND-STROKE-PHASE.md) · [证据](docs/verification/increment-245-round-stroke-phase.json)

244多路径批注：2–64条同框实色路径保留全部笔画、顺序和逐路径透明度/隐藏状态，支持读取/绘制/PDF/SVG及移动、裁剪、精确缩放旋转、复制合并；不含混合/分组多路径或高层自由手写API。1770全套、23发布检查通过；独立70CLI、26PDF页、8路径几何和39严格比较（33通过/6失败max2）；旧批注适配回归62CLI/22PDF页/33零差通过。颜色资源重分配的探针假设已纠正并保留原失败；旧参考解码/视觉/77 PDF字节失败和未验边界不变。 [范围](docs/MULTI-PATH-ANNOTATIONS.md) · [证据](docs/verification/increment-244-multi-path-annotations.json)

此前242：[无符号Gray16 TIFF](docs/TIFF-GRAY16.md)支持扫描件导入/显示/转换，参考工具失败如实保留；[交接](HANDOFF.md)优先于以下历史摘要，非完整迁移。

此前241：[多段定位文字批注](docs/MULTI-CODE-TEXT-ANNOTATIONS.md)已贯通读取、显示、编辑合并；[交接](HANDOFF.md)优先于以下历史摘要。旧失败保持，非完整迁移。

此前237：[表格简单整形](docs/SHAPED-TABLES.md)接入实际连字/字距换行并完成独立控制；旧失败保持，以交接为准，非完整迁移。

240包目录子树删除：有界内存草稿可删除直接子目录及全部后代，显式空目录与推导目录均支持，保持同名前缀隔离、缓存冲突和原子拒绝；不是引用修复、磁盘删除或脱敏。6专项、1746全套、23发布检查通过；独立29CLI/12PDF页/16同后端零差，相关目录XML刷新23CLI/18PDF页/20零差重跑通过。旧239发现的77 PDF字节差异仍失败，不能称全部旧PDF/整体视觉通过。 [最新交接](HANDOFF.md) · [范围](docs/DRAFT-DIRECTORY-REMOVAL.md)

最新239透明RGB TIFF导入/显示/转换见[范围](docs/TIFF-RGBA.md)和[交接](HANDOFF.md)；非任意TIFF或完整移植。

最新238图片保留二值蒙版编辑见[范围](docs/MASKED-IMAGE-REPLACEMENT.md)和[交接](HANDOFF.md)；默认安全拒绝保持，不是脱敏或完整移植。

此前236：[图文单元格跨页](docs/SPLIT-CONTENT-TABLES.md)完成有界实现及独立规划核对；旧失败保持，以最新交接为准，非完整迁移。

此前235：[显式图片替代资源](docs/IMAGE-SUBSTITUTION.md)已接入PDF/SVG/native及编辑合并；以交接为准，非完整移植。

此前234：[PNG内嵌ICC](docs/PNG-ICC.md)支持有界RGB转换；LittleCMS10例原零差失败保留，以交接为准，非完整移植。

此前233：[单对象图片替换](docs/OBJECT-IMAGE-REPLACEMENT.md)已完成有界实现和独立控制；以交接为准，不代表完整移植。

此前232：[超高文本表格行分段](docs/SPLIT-TEXT-TABLES.md)已完成有界实现与独立控制；以最新交接为准，不代表完整移植。

此前231：[共享图片资源替换](docs/IMAGE-RESOURCE-REPLACEMENT.md)已完成有界实现和独立控制；以最新交接为准，不代表完整移植。

此前230：[简单整形段落的自动换行与分页](docs/SHAPED-PARAGRAPHS.md)已通过有界功能和独立控制；完整移植未完成，以[交接](HANDOFF.md)为准。

此前229：[按目录原子刷新XML缓存](docs/DIRECTORY-XML-FLUSH.md)已完成有界实现与独立控制；完整移植仍未完成，以[最新交接](HANDOFF.md)为准。以下旧批次条目为历史记录。

最新225：[GPOS单字形定位](docs/GPOS-SINGLE-POSITION.md)，完整移植仍未完成，以交接入口为准。

最新228：[批注纸幅适配](docs/ANNOTATION-PAGE-FIT.md)。现有注释与正文等比缩放，修复新冗余裁剪视觉差异；以[最新交接](HANDOFF.md)为当前状态，以下旧批次摘要为历史记录。

最新227：[带内部链接的静态SVG导出](docs/SVG-OBJECT-LINK-OMISSION.md)已接入独立显式选项；功能/30项同后端控制通过，旧失败保持，以最新交接为准。

此前226：[页面等比适配纸张](docs/PAGE-FIT.md)已接入编辑API/CLI；严格视觉11通过/1保留失败，详见最新交接。

最新224：画布四向文字与字距，见[交接入口](HANDOFF.md)及[范围](docs/CANVAS-TEXT-DIRECTIONS.md)。历史统计不代表当前完整度。

# OFDRW.NET

最新220：[异体字富文本与表格](docs/RICH-VARIATIONS.md)补齐显式cmap14在样式化中文表单中的传递，默认与复杂整形拒绝边界保持。实际当前验收以交接入口为准。

最新219：[显式附件ID命名空间合并](docs/ATTACHMENT-MERGE.md)支持相同ID的独立业务附件，保留默认严格拒绝。当前验收和剩余缺口以交接入口为准；旧批次统计不是当前完整度。

> **最新交接入口：[HANDOFF.md](HANDOFF.md)**。适用于新机器、Plus及其他AI；含可执行构建测试、真实能力/失败、接续步骤与Git恢复。以下批次数字为历史快照，不作为当前完成率。


当前有界SVG转换已支持[双向延伸轴向渐变](docs/SVG-AXIAL.md)及[同心径向渐变](docs/SVG-RADIAL.md)，含真实中文多页、裁剪和编辑合并样例。完整移植仍未完成：14模块0完整/9部分/5待做，570主Java源码映射212部分/358待做；这不是功能数量或完成率。当前范围见[迁移清单](docs/MIGRATION.md)，视觉通过与未通过项分别见[当前视觉状态](docs/VISUAL-STATUS.md)及各能力文档。

SVG另补齐[水平/垂直轴不延伸与单向延伸](docs/SVG-AXIAL-EXTENTS.md)，保持填充裁剪和完整描边；严格对照的1/1/2通道差异仍未通过。

[1/4/8位索引BMP](docs/BMP-INDEXED.md)补齐未压缩黑白扫描件及调色板图片的原生/PDF/SVG与图片导入；不支持RLE或调色板Alpha，不代表整体视觉通过。

[径向图层中的图片](docs/IMAGE-INHERITED-RADIAL.md)修复继承填充导致整页拒绝的问题；图片保留自身像素和Alpha，继承声明仍完整验证，不生成图片渐变着色。

[SVG径向渐变外圆范围](docs/SVG-RADIAL-EXTENTS.md)支持零起始半径的缺省Extend0及有界单端延伸，填充按圆形范围裁剪、描边完整保留；需要内孔的组合仍拒绝。

[共享渐变元数据复用](docs/PAINT-METADATA-CACHE.md)消除同一不可变声明的重复解析分配，仍逐次验证页面颜色作用域；实测暖读取零分配不代表整份文档转换零分配。
[段落框左右外边距](docs/PARAGRAPH-MARGINS.md)为中文表单保留真实外侧留白，自动扣除内容宽度并整块分页；显式溢出拒绝，不缩字或丢文字。
[画布小数角度旋转](docs/CANVAS-ROTATION.md)补齐斜向文字、图片和路径绘制所需的有界变换；保留原整数接口与四个既有角度的精确矩阵。
[原生 RGB 采样归约修复](docs/NATIVE-RGB-REDUCTION.md)通过实际子样本定位最终求和的方向误差，保留原采样和零差门槛；历史冻结图像与当前动态判定分别记录。
[带导航文档叠加](docs/OVERLAY-HOST-NAVIGATION.md)允许叠加无导航来源并保留主体书签、大纲和正确目标坐标，无须先清除导航；其余未支持组合明确拒绝。

[集合字体普通字形](docs/COLLECTION-MONO-METADATA.md)支持 TTC/OTC 中有界 COLR0/CPAL0 元数据，保留精确 face 选择；实际彩色字形继续拒绝。

[XYZ 缺省坐标](docs/XYZ-DEFAULT-AXES.md)支持内部跳转省略 Left/Top 时按 OFD 世界坐标0解析，并贯通 PDF、编辑合并；不执行动作或声称 GUI 验收。

[SVG 直线描边裁剪](docs/SVG-STROKE-CLIPS.md)新增纯描边 Clip 子集；混合填充并集明确拒绝，原有文字裁剪和跨后端视觉失败继续保留。

[SVG 填充文字裁剪](docs/SVG-TEXT-CLIPS.md)已接入内嵌字形、模板与编辑合并；独立 SVG 控制两页零差，原生/PDF 对 SVG 的四项严格比较仍失败，不能称全视觉通过。

[可复用径向渐变参数](docs/RADIAL-PARAMETERS.md)补齐 Path 从图层、Relative 和 Composite 继承同心圆填充的转换能力；沿用原坐标和透明度，不扩展文字/图片渐变。

[带 COLR0/CPAL0 的字体中的普通字形](docs/MONOCHROME-COLOR-METADATA.md)现在可按原轮廓显示；实际彩色字形继续明确拒绝，不静默丢色或替代字体。

[渐变图层中的图片](docs/IMAGE-INHERITED-FILL.md)已修正误拒绝：图片验证继承画笔而不使用其填充色，保留像素和自身Alpha，不代表新增图片渐变着色。

轴向渐变另支持[可复用DrawParam填充继承](docs/AXIAL-PARAMETERS.md)，保持整字段覆盖、作用域和精确Alpha，不扩展为所有渐变或全视觉通过。

读取与转换另支持[页面/模板资源中的嵌套矢量](docs/PAGE-VECTOR-RESOURCES.md)，含中文字体、图片和编辑合并；这是有界作用域能力，非Java页面资源加载等价。

原生预览另支持[实线圆端帽零长线点标记](docs/POINT-MARKERS.md)，保留理想圆96通道/max8的严格像素失败；不把内部区域检查当作完整视觉通过。

下文逐批记录是历史检查点；旧统计和当时失败不代表当前代码的状态，保留供追溯。

第105批补充[外部引用与矩形裁剪诊断](docs/INCREMENT-105.md)，提供[中文OFD/PDF样例和命令](samples/documents/archive-reference-clips/README.md)。23个有界规则ID均有实现，仍不是完整OFD-A或完整模块等价；不访问外链或载荷。新增Cairo零差170通道/max187失败明确保留，原生像素与PDF文字一致但整体视觉未通过。14模块0完整/9部分/5待做，570源码映射201部分/369待做，不是功能完成率。

第104批补充[物理页面四项归档诊断](docs/INCREMENT-104.md)：Size/HScale/Interpolate/PageBlock深度，标准Content/Layer有界遍历与上游直子节点选择差异明确。当前21/23有界规则，SIGNATURE-only仍只是索引声明诊断且NOT_VERIFIED。14模块0完整/9部分/5待做，570源码映射199部分/371待做，不是功能完成率。保留103的FD/路径安全与原失败门槛。

第九十九批增加[注释／顶层大纲归档检查和真实中文样例](samples/documents/archive-structure/README.md)，修复声明资源XML非.xml后缀的预检缺口；当前13/23默认规则，仍非完整OFD-A。14模块0完整/9部分/5待做，570源码映射191部分/379待做，不是功能完成率。见[精确范围](docs/INCREMENT-99.md)。

第九十八批增加[图像魔数与颜色资源检查](samples/documents/archive-resources/README.md)，归档预检扩至11/23默认规则；完整图像有效性、ICC与OFD-A符合性均未宣称。当前14模块0完整/9部分/5待做；570源码映射189部分/381待做，不是功能完成率。见[准确范围](docs/INCREMENT-98.md)。

第九十七批新增[八条归档元数据预检与真实中文样例](samples/documents/archive-preflight/README.md)，提供只读CLI、共享预算及明确的规则失败/未检查状态；不是完整OFD-A符合性认证。当前14模块0完整/9部分/5待做，570上游源码映射186部分/384待做，均不是功能数或完成率。见[精确范围](docs/INCREMENT-97.md)。

第九十六批补齐纯托管SM3原始引用摘要比较，支持同一资源的SHA256/SM3混合缓存、明确预算及失败行为；所有结果仍为`NOT_VERIFIED`，不是密码学验签。[四页中文OFD/PDF、摘要清单和复现命令](samples/documents/sm3-references/README.md)、[范围与恢复/回归策略](docs/INCREMENT-96.md)。14模块仍0完整/8部分/6待做；570源码映射175部分/395待做，不是功能数或完成率。

第九十五批增加内嵌字形的文字描边／描边后填充，贯通原生、PDF和SVG及页面旋转合并；保持旧API签名和单份PDF Unicode搜索层。[范围及未过视觉门槛](docs/INCREMENT-95.md)。完整移植未完成：14模块0完整/8部分/6待做，570源码映射175部分/395待做，不是完成率。

第九十二批增加自动测量并整块分页的普通/富文本段落框，支持四边内距、不透明背景和等宽实线边框。[中文3/6/4/7页样例与十二条复现命令](samples/documents/paragraph-boxes/README.md)、[支持边界与分页修复](docs/INCREMENT-92.md)。这是有限段落布局，完整移植未完成；14模块0完整/8部分/6待做，570源码映射173部分/397待做，不是完成率。

第九十一批补齐跨 TextCode 的源关键词片段检索，按固定上游的包含优先、前缀与最后后缀规则，保留每个片段的来源、局部UTF16偏移和基线坐标。[中文3/4/7页样例及十二条复现命令](samples/documents/source-spans/README.md)、[规则、预算和支持边界](docs/INCREMENT-91.md)。这不是可见字形/OCR/脱敏或验签；旧失败与原门槛保留，完整移植未完成，14模块及570源码映射口径不变。

第九十批增加有界 TIFF Deflate（8/32946）纯托管解码，覆盖严格zlib校验、strip/行预测及既有中文OFD→PDF流程；[样例与复现](samples/documents/deflate-tiff/README.md)、[支持边界](docs/INCREMENT-90.md)。原失败门槛保留，完整移植未完成；14模块0完整/8部分/6待做，570源码映射173部分/397待做，不是完成率。

第八十八批补齐有界TIFF LZW解码和水平预测，贯通中文自动表格、原生显示、PDF及页面编辑合并；没有新增运行时第三方库。[4/5/9页样例与九条复现命令](samples/documents/lzw-tiff/README.md)、[现代码流、预算及JDK连续Clear限制](docs/INCREMENT-88.md)。原JDK一例参考NPE及全部旧视觉失败保留，完整移植仍未完成；14模块0完整/8部分/6待做，570主Java源码映射170部分/400待做，不是完成率。

第八十七批增加显式文档/页序合并计划：跨文件、跨文档选择、重复/交错页、元数据选择，保留既有资源、注释、附件和导航边界。[中文样例与五条复现命令](samples/documents/page-selection/README.md)、[范围及恢复载荷去重](docs/INCREMENT-87.md)。恢复原29,962逻辑路径对应22,875唯一载荷，不删除原证据；完整移植仍未完成，14模块0完整/8部分/6待做，570主Java源码映射170部分/400待做，不是完成率。

第八十六批增加按物理密度批量导出PNG：页面选择、顺序/重复、整页旋转、分辨率元数据和ZIP清单，非零原点及小数尺寸不拉伸；晚失败和超预算明确拒绝。[中文与边缘样例及两条命令](samples/documents/png-export/README.md)、[支持范围、上游差异和验收边界](docs/INCREMENT-86.md)。仅不透明RGB PNG子集，默认2像素/mm；完整转换器和全库移植未完成。14模块0完整/8部分/6待做，570主Java源码映射170部分/400待做，不是完成率。所有旧视觉失败原阈值保留。

第八十批推进签章模块的基础子集：只读声明与包内 SHA-256 原始字节比较，所有结果始终 `NOT_VERIFIED`，不是验签、签名真实性或信任判断；不读取签名值、不生成密钥，带签编辑／转换继续拒绝。[无签中文4/5/9页、外部清单和十一条命令](samples/documents/reference-digests/README.md)、[实际范围与安全边界](docs/INCREMENT-80.md)。14模块仍0完整，8部分/6待做；570主Java源码映射160部分/410待做，不是完成率。旧失败和原容差保留。

第七十九批补齐有界文档初始视图读写和真实 PDF Catalog：页面布局、侧栏、标题/隐藏提示及首实际页缩放；冲突或无法等价表达时明确拒绝，不是 GUI 强制执行。[中文4/5/9页及九条复现命令](samples/documents/view-preferences/README.md)、[上游语义、映射与限制](docs/INCREMENT-79.md)。14模块仍0完整/7部分/7待做；570主Java源码映射151部分/419待做，不是完成率。旧视觉失败原门槛不变。

第七十八批增加有界文档权限声明读写、检查及保守变换准入：无限制声明在原生/PDF/编辑合并中保留，受限声明和任意有效期明确拒绝，不是DRM或认证。[中文4/5/9页样例及九条命令](samples/documents/permissions/README.md)、[上游语义、严格日期差异和范围](docs/INCREMENT-78.md)。14模块仍0完整/7部分/7待做；570主Java源码映射144部分/426待做，不能当完成率。旧视觉失败与已测版本边界保留。

第七十七批逐例复现并解释原PackBits的Java13项与Magick9项零差失败，原输入/输出/门槛不变且失败仍为false；随后补齐有界RGB8分平面TIFF(raw/PackBits)读取、原生显示、PDF及编辑合并。[新的中文4/5/9页样例及九条命令](samples/documents/planar-tiff/README.md)、[逐阶段归因、支持边界与原失败](docs/INCREMENT-77.md)。不把参考差异解释当互操作通过，不宣称完整TIFF/Java或整库等价；14模块/570源码映射统计不变。

第七十六批增加有界 TIFF PackBits(32773) 解码，贯通原生显示、中文表格、PDF和编辑合并；逐行、strip、输入和工作预算严格拒绝损坏数据。[中文4/5/9页样例及九条复现命令](samples/documents/packbits-tiff/README.md)、[标准依据、边界和实际参考失败](docs/INCREMENT-76.md)。新原始语料的裸JDK13项与Magick灰度9项零差失败保留；不宣称完整TIFF或Java兼容。14模块、570源码映射统计不变，完整移植未完成。

第七十五批增加上游 `PlaceholderSpan` 的有界行内占位：预留指定毫米宽度，不插入假空格、隐藏字或文字对象；支持富文本、表格、对齐和分页组合。[中文6/6/7/13页样例及十二条复现命令](samples/documents/placeholders/README.md)、[尺寸、预算及Java差异](docs/INCREMENT-75.md)。14模块仍0完整/7部分/7待做；570个主Java源码文件映射141部分/429待做，不是完成率。旧视觉失败保留。

第七十四批补齐按上游 `PageAreaFiller` 语义的手动分页：支持开头/连续空页、延迟尾部标记、与表格及页眉页脚组合，预算超限明确拒绝。[中文6/7/13页样例及九条复现命令](samples/documents/page-breaks/README.md)、[上游语义和限制](docs/INCREMENT-74.md)。14模块仍0完整/7部分/7待做；570个主Java源码文件映射140部分/430待做，不是完成率。原TIFF/GIF/旧视觉失败和阈值保持。

第七十三批逐例解释原14个TIFF/Magick零差失败：实测Q16灰度及传递曲线正确，显式降8位使用截断，与产品/Java的最近8位舍入不同；121个灰度值完整预测原差异。[逐阶段证据、范围与复现](docs/INCREMENT-73.md)。原输入、预期及14个失败PNG原字节保留，仍为失败；本批未改产品实现、未扩大格式或降低门槛。

第七十二批增加有界TIFF图片解码、布局、原生显示、PDF和编辑合并，并修复线性灰度直接当RGB导致偏暗的16例真实缺陷。[中文样例/九条命令](samples/documents/tiff-images/README.md)、[TIFF子集、颜色依据与14项Magick零差失败](docs/INCREMENT-72.md)。压缩、多页、ICC等明确拒绝；全库和全视觉验收仍未完成。

第七十一批增加富文本不可拆片段 `FlowSpan.Integrity`，可用于单号、金额、短中文标签及表格内容格；超宽明确拒绝，不丢文字。[真实中文样例与九条复现命令](samples/documents/integrity/README.md)、[固定上游语义及限制](docs/INCREMENT-71.md)。默认行为、原标点规则及页眉页脚范围保持；并非完整Java布局等价，旧视觉失败仍保留。

第七十批增加自动布局页眉、页脚和当前页码：按真实字体度量放入已有边距，不移动正文；未知模板、缺字、复杂脚本和溢出明确拒绝。[中文3/4/7页真实样例与九条命令](samples/documents/page-text/README.md)、[上游onPage依据、11/21/12/23页独立验证及限制](docs/INCREMENT-70.md)。生成后是普通固定文字，复制/旋转/合并不自动重编号；不是任意页面回调或全布局完成。14模块仍0完整/7部分/7待做，570个主Java源码映射138部分/432待做，不是完成率。

第六十九批逐例定位原20个小尺寸交错GIF差异：原输入、预期像素和Java失败字节不变；80个隔离控制及三种独立解码器证明已测Java存在短首块问题，其中8例另有空交错阶段问题，未发现本产品解码缺陷，未扩功能或修改运行时。[逐例归因、复现和限制](docs/INCREMENT-69.md)、[20例表](docs/GIF-INTERLACE-CASES.csv)。原Java20失败仍保留，不计为互操作通过。

第六十八批补齐有界单帧 GIF87a/89a 图片解码，贯通现有布局、原生显示、PDF及编辑合并；新增 `decode-gif`，修正第67批样例中的实际 NOTICE 路径。[真实中文4/5/9页与九条命令](samples/documents/gif-images/README.md)、[范围、独立验证及JDK交错差异](docs/INCREMENT-68.md)。动画、局部画布及未支持扩展明确拒绝，不静默取首帧；GIF注释仍未支持。全库移植、视觉验收和跨平台验收仍未完成。

第六十七批增加有界 `FitR` 矩形页内目标，接入书签/大纲、正文及模板 CLICK、PDF、复制/旋转/裁剪/合并重绑定；缺省轴为0，四边必须完整可表示且在页面内。修复合并管线遗漏 Right/Bottom 的实际缺陷。[真实中文2/3/5页与九条复现命令](samples/documents/rectangle-navigation/README.md)、[上游语义和验收范围](docs/INCREMENT-67.md)。剪切、退化或部分裁剪的目标、外部动作及签名编辑明确拒绝；不是通用动作或全模块完成。旧视觉失败保持原门槛。

第六十六批补齐四种 `ReadDirection` 的显式坐标读写及原生/PDF/编辑合并支持，并修复紧排竖向、反向PDF整词检索和提取顺序；原字形和基线保持。新 `AddPositionedText` 要求内嵌字体和两轴逐标量间距，不是自动竖排或复杂整形。[实际中文2/3/5页与八条命令](samples/documents/reading-direction/README.md)、[范围与验收](docs/INCREMENT-66.md)。完整移植及全库视觉验收仍未完成；旧失败原门槛保留。

第六十五批补齐有界 `FitH`（宽度适配＋Top）/`FitV`（高度适配＋Left）页内目标，接入书签、大纲、对象CLICK链接、PDF及旋转/裁剪/合并重绑定；缺省轴采用原OFD语义0，不采用PDF保留位置的null。[真实中文2/3/5页样例与九条复现命令](samples/documents/axis-navigation/README.md)、[语义及验收边界](docs/INCREMENT-65.md)。当批未支持的FitR（已在第67批补齐有界子集）、部分XYZ、剪切轴变换、外部动作和签名编辑继续明确拒绝。完整移植及全库视觉验收未完成；14模块0完整/7部分/7待做，570个Java源码映射137部分/433待做/0完整，不是完成率。

第六十四批增加非交错1/2/4位灰度/索引PNG，接入现有布局、原生显示、PDF、PNG注释和编辑合并；`decode-png input.png new.png` 可显式验证并转为RGBA8。修正tRNS高位透明值语义，未支持的16位、Adam7、动画和颜色管理仍明确拒绝。[范围与原始失败边界](docs/INCREMENT-64.md)记录独立像素、中文多页流程和恢复预算；完整移植及全库视觉验收仍未完成。

构建现固定SDK10.0.403，保留真实Git版本并规范编译路径；[可复现构建说明及真实双构建命令](docs/REPRODUCIBLE-BUILDS.md)比较全部11个产品DLL、11个PDB及发布目录原始字节。不同提交或SDK仍是不同输入；关闭隐式SourceLink后，调试需映射`/_/`到本地源码。实际结果以对应构建收据为准，不能用功能测试通过替代字节复现。

第六十二批补齐CharDirection字符方向：0/90/180/270度逐字形旋转，保持源锚点/Delta，接入原生/PDF、模板矢量、编辑合并。修复新旋转PDF隐藏文字层的整词检索问题，保留旧API二进制签名；643测试/23发布检查与真实中文2/3/5页见[范围及失败记录](docs/INCREMENT-62.md)、[实际文件与十二条命令](samples/documents/character-direction/README.md)。安全回收仅本任务两份已结束临时副本760.73MiB，未删持久历史；恢复计划采用一次完整主恢复＋验证增量补入以降低峰值，最终状态以恢复凭据为准。**完整移植与视觉验收未完成；14模块0完整/7部分/7待做，570源码映射137部分/433待做/0完整，不是完成率。**

第六十一批补齐有界BMP图片资源：40字节信息头、未压缩24/32位、双向行序及填充；接入布局、原生/PDF、编辑和合并，并校验共享资源缓存的真实格式。634项测试/23发布检查、63步真实中文3/4/4/7页和独立Pillow/PDF/原Java验证见[范围说明](docs/INCREMENT-61.md)、[实际文件与十一条命令](samples/documents/bmp-images/README.md)。**旧视觉失败原门槛保持、完整移植未完成；14模块0完整/7部分/7待做，570源码文件映射136部分/434待做/0完整，不是完成率。**

第六十批补齐有界业务元数据（主题、摘要、关键词列表、自定义名称/值），修复语义CR/CRLF写出损失，并提供显式合并元数据选择。624项测试/23发布检查及真实中文3/4/7页、43步流程、独立XML/PDF与原Java差异见[范围说明](docs/INCREMENT-60.md)、[实际文件及十条命令](samples/documents/document-metadata/README.md)。含新元数据的普通合并须显式 `--metadata-source SOURCE[:DOCUMENT]` 或API输出策略；不默选、不合并冲突。**旧视觉失败保持，完整移植未完成。14模块0完整/7部分/7待做，570源码映射136部分/434待做/0完整，不是完成率。**

第五十九批补齐Unicode `cmap` 格式6显式BMP数组和13恒定字形组，保持既有4/12选择优先级，不扫描或替换系统字体。617项测试/23发布检查及真实中文3/4/7页、共享内嵌集合、不同Unicode共用字形的PDF文字、独立FontTools/原Java映射及渲染控制见[范围与证据](docs/INCREMENT-59.md)、[实际OFD/PDF及九条命令](samples/documents/compatibility-cmaps/README.md)。**14模块0完整/7部分/7待做，570源码文件映射133部分/437待做/0完整，不能作为完成百分比。旧视觉失败、复杂整形/IVS/签章与Win/mac未验边界保持；下文各轮数字为历史快照。**

第五十八批新增有界多关键词源文字检索：保留输入重复词，按源对象/TextCode、输入索引、原UTF16非重叠偏移输出，计划在打开文件前完整校验。612项测试/23发布检查，真实中文双字体2/3/5页链与独立控制见[范围说明](docs/INCREMENT-58.md)、[实际文件与十一条命令](samples/documents/keyword-batches/README.md)。恢复采用用户批准的[完整57基线＋持久增量链](docs/RECOVERY-CHAIN.md)，必须持有全部父包，哈希不等于签名真实性。**旧视觉失败、源基线非OCR/字形框/脱敏和完整移植未完成状态保持。14模块0完整/7部分/7待做，570源码映射133部分/437待做/0完整，不是完成率。**

第五十七批新增有界源文字关键词检索：完整TextCode内Ordinal非重叠匹配后再按区域筛选，保留原UTF16索引、Unicode标量基线及模板/矢量来源身份；拒绝不完整Unicode和预算超限，不做跨段拼接或字体矩形猜测。606项测试/23发布检查及独立控制已验，真实中文双字体3/4/7页流程与历史恢复证据见[本轮范围](docs/INCREMENT-57.md)。**源基线不是可见字形框/OCR/脱敏；旧视觉失败原门槛保持。14模块0完整/7部分/7待做，570源码映射133部分/437待做/0完整，不能当完成率。**

第五十六批新增有界全Unicode名称记录读取及内嵌集合多语言family别名匹配：format0/1、语言标签、简繁中文/补充平面、唯一匹配与独立名称预算。600项测试/23发布检查、34步真实流程（22成功CLI、10拒绝、2独立PDF渲染）通过，中文4/8/5/12页与版权/OFL PDF声明已验；旧55九个输出哈希保持。[实际样例与十条命令](samples/documents/localized-fonts/README.md)、[范围与证据](docs/INCREMENT-56.md)。**不做系统扫描/静默替代/模糊匹配；PS名称仍按ASCII规范，原视觉失败与完整视觉未通过状态保持。14模块0完整/7部分/7待做，570源码文件映射132部分/438待做/0完整，不能当完成率。**

第五十五批补齐内嵌TTC/OTC集合字体的唯一精确名称选择及reader/path/face缓存身份，接入读取、原生/PDF、文字注释和文字编辑，拒绝默认/模糊/歧义替代。594项测试、23项发布检查与36步新流程（22成功CLI、12明确拒绝、2独立PDF渲染）通过，真实中文4/8/5/12页、同路径不同字形/度量已验。[实际OFD/PDF与九条命令](samples/documents/embedded-collection/README.md)、[边界与证据](docs/INCREMENT-55.md)。**仅FontLoader有界子集，不是完整系统字体加载或全库兼容；历史视觉失败原门槛保留，完整视觉验收仍未通过。14模块0完成/7部分/7待做，570源码文件映射131部分/439待做/0完整。下文各轮为历史快照，当前集合选择范围以第55轮为准。**

第五十四批新增显式字体集合面选择：有界无签名TTC1/2、共享表绝对偏移、按零起始索引提取独立TTF/OTF并重建校验和，新增集合信息/提取CLI与写入器嵌入API。589测试/23发布检查通过；实际发布程序49项检查及FontTools八个面独立校验通过，真实中文宽/窄/编辑/合并为4/8/5/12页。原始Java读回四份实际OFD的模型、字体和图片一致。[范围与证据](docs/INCREMENT-54.md)。**原始Java的CFF集合空轮廓及v2 DSIG字段读取缺陷保留记录；原始TTC自动选面/名称回退仍不支持，旧视觉失败与完整视觉验收未通过状态保持。**

第五十三批新增有界纵向行跨度：RowSpan默认1、范围1–16，与ColumnSpan共同精确覆盖逻辑网格；整格对齐、被覆盖的内边线省略和相连行组不拆页。584测试/23发布检查通过；39步含37次CLI预期退出和2次独立PDF后端渲染，宽/窄/编辑/合并为4/8/5/12页。[实际样例与十二条命令](samples/documents/row-span-table/README.md)、[范围与证据](docs/INCREMENT-53.md)。**旧50空白下划线Splash三点失败及旧PDF视觉失败保留，完整视觉验收仍未通过；RowSpan是.NET适配器，不是上游不存在的Table/rowSpan API完整移植。**

第五十二批新增有界横向列跨度：ColumnSpan默认1、范围1–16，物理单元格跨度精确覆盖逻辑列，合并列宽换行并省略被覆盖的竖分隔线。578测试/23发布检查通过；68步含66次CLI预期退出和2次PDF渲染，宽/窄/编辑/合并为3/4/4/7页。[实际样例与十二条命令](samples/documents/column-span-table/README.md)、[范围与证据](docs/INCREMENT-52.md)。**旧50空白下划线Splash三点失败及旧PDF视觉失败保留，完整视觉验收仍未通过；这不是上游不存在的colspan/Table API完整移植。**

第五十一批新增有界单元格内容块：同格文字→图片→说明文字按独立间距纵向堆叠，最后After间距、整格对齐及重复表头参与分页。570测试/23发布检查通过；56步流程含54次CLI预期退出和2次PDF渲染，宽/窄/编辑/合并为3/4/4/7页。[实际样例与十二条命令](samples/documents/cell-block-table/README.md)、[范围与证据](docs/INCREMENT-51.md)。**完整视觉验收仍失败：旧50空白下划线Splash三点255未达<235，旧PDF失败保留；局部色心通过不等于全视觉通过。**

第五十批新增有界 Span 下划线：富文本段落/表格共用 RGBA 描边、完整 run advance 和描边感知行高。563测试/23发布检查及44次CLI预期退出通过；**新增空白下划线视觉门槛失败：240×200三点原生159/Cairo0/Splash255，要求<235，主流程故意返回1，完整视觉验收仍未通过**。[实际样例与十二条命令](samples/documents/underline-table/README.md)、[范围、失败与证据](docs/INCREMENT-50.md)。旧47–49产物保持，完整移植未完成。

第四十九批新增有界富文本单元格：同格字体/字号/颜色/字距共同换行、共享基线，接入重复表头和整行分页。真实中文宽版3页/窄版4页、PDF/旋转替换合并已验；556测试/23发布检查通过。[实际富文本表单命令](samples/documents/rich-table/README.md)、[范围与证据](docs/INCREMENT-49.md)。原47/48产物、锚点和精确像素回归保持；旧视觉失败不变，完整移植仍未完成。

第四十八批新增真实 PNG/JPEG 图片单元格：显式宽高/对齐、共享资源、重复图片表头、自动分页，中文宽版3页/窄版4页及PDF/编辑合并已验。549测试/23发布检查通过；损坏压缩、越界、混填和放大预算明确拒绝。[实际图片表单命令](samples/documents/image-table/README.md)、[范围与证据](docs/INCREMENT-48.md)。旧表格/锚点/像素参考及视觉失败保留，整体移植仍未完成。

第四十七批新增自动表格的独立单元格字体/字号/颜色及上中下对齐：真实中文表单宽版3页、窄版4页，旋转/替换/合并与PDF读写已验。542测试/23发布检查通过；旧表格字节和旧四参数调用保留。固定上游没有两端对齐枚举，本轮不冒称移植该功能。[实际样例命令](samples/documents/styled-table/README.md)、[范围与证据](docs/INCREMENT-47.md)。14模块仍未完成，旧视觉失败保持。

第四十六批补齐区域源文字提取的 TextCode 独立坐标继承：省略轴沿用上一条声明值，空段可更新锚点，不沿用字符绘制结束位置。真实中文多段表单/模板/嵌套/替换旋转合并已验证；534测试/23发布检查通过。JSON/API形状和原预算不变，未建立轴、CGTransform/方向等仍拒绝；源基线不等于可见字形/OCR/脱敏。[样例命令](samples/documents/text-anchors/README.md)、[范围与证据](docs/INCREMENT-46.md)。旧视觉失败及14模块未完成状态保持。

第四十五批新增 reader 按矩形区域提取源文字：返回整 Unicode 字符、UTF16 偏移和世界坐标基线，支持明确的模板/矢量实例选项及工作预算。真实中文表单读取、字段替换、旋转、裁剪、多文档及合并验证通过；529测试/23发布检查通过，旧画笔精度和 PDF 失败保持。[实际表单与命令](samples/documents/region-text/README.md)、[范围、差异与验证](docs/INCREMENT-45.md)。这是基线源文字筛选，不是可见字形/OCR；14模块仍0完成/7部分/7未开始。

第四十四批补齐有界 Pattern 网格仿射 CTM：旋转、剪切、缩放、平移及负行列式变换，保持对象路径/裁剪坐标。524测试/23发布检查、真实中文编辑合并及独立精确原生像素通过；新增4组有限展开 PDF 视觉比较与极小剪切精度差异仍失败，未改门槛。[实际样例与命令](samples/documents/pattern-affine/README.md)、[范围与完整失败说明](docs/INCREMENT-44.md)。组透明度仍明确拒绝；完整移植未完成。

将 [ofdrw/ofdrw](https://github.com/ofdrw/ofdrw) 逐步移植为纯 .NET 的独立项目。当前为 **0.1.0 增量移植阶段；以下为第四十三批历史范围：修复Pattern原60个边缘失败、直线路径联合裁剪精度与旋转一致性，保留有界平铺和单元ID修复，保留一般仿射Composite/对象编辑及无效包装写入的原子校验，保留8级嵌套Composite、精确Alpha及编辑合并；保留精确透明度修复；宽版富文本的Splash低分辨率像素门槛仍未通过**，不是完整移植或全兼容实现。运行时仅使用 .NET 基础类库，不调用 Java、不包装 Java 服务。

上游基线：[`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`](https://github.com/ofdrw/ofdrw/tree/cfff87a210109080fbdf2bdf4025da5c3a70d3a3)，根 Maven 版本 2.5.0。根许可证为 MIT，保留 `Copyright (c) 2020 Quan guanyu` 和完整许可文本；第三方代码、字体和依赖另见 [许可证审计](docs/DEPENDENCIES.md)。

[多色段画笔与实际OFD/PDF样例](samples/documents/multistop/README.md) 使用显式递增位置的2–16个不透明RGB8色段、连续插值及PDF FunctionType3分段函数，支持既有局部变换、模板/嵌套矢量、裁剪、编辑合并。省略的中间位置、变动色段透明度和组透明度仍拒绝；500项套件/23发布检查通过，新85次调用达到预期退出；原生40个色心通过，PDF后端24/120零容差比较失败（最大19），整体仍未通过。旧39径向9/48和其他失败保持，不表示全库兼容。

[一般仿射矢量样例](samples/documents/affine-composites/README.md) 支持剪切、非直角旋转、反射及原host Composite坐标编辑，原Boundary/名义视口/逐层裁剪保持。507项套件/23发布检查通过；两页源图在原生/Cairo/Splash与独立几何参考全buffer一致，单对象旋转PDF顶点处仍有4/5通道差异，整体未通过。第40轮1824/5632旧失败保留；独立原始PDF复现Splash880内部点，未把全部差异归为同一后端原因。

[Pattern精度修复与最小复现](samples/documents/pattern-precision/README.md)：原固定70点的60个失败已全部修复，原10个通过保持；预选9480点独立Fraction64区域从218处失配变为零，当前整页旋转像素一致。519项套件/23发布检查通过。旧逐单元位图对照仍保持失败（其中参考自身存在已证误差），PDF后端与其他历史失败未消除；曲线/文字/描边裁剪和任意原始层级的精确语义未获本轮保证，完整移植仍未完成。原样例/预览作为历史证据保留。

[矢量平铺样例](samples/documents/patterns/README.md) 支持 Object/Normal/identity-Pattern-CTM、单一不透明RGB8直线多边形单元、透明间隔/负相位、独立资源和ID、真实PDF Type1Pattern及编辑合并。514套件/23发布检查通过；50次CLI达到预期退出，十二个独立色心/间隔检查通过。剪切原生、旋转与PDF逐像素门槛仍失败，整体未验收通过；组透明度和通用CellContent继续拒绝。14模块仍0完成/7部分/7未开始；570 Java主源码文件映射为123Partial/447Pending/0Complete，不能当完成百分比。

代码仓库：[729827930/OFDRW.NET](https://github.com/729827930/OFDRW.NET)（私有）。已通过标准 Git 上传完整历史，并重新克隆核对源码、测试和许可证。完整移植尚未完成；当前已知宽版 Splash 像素门槛失败、额外原生旋转3像素差异、组合半透明注释的 Cairo 通道误差2超过容差1，以及原 Java AWT 非零原点/旋转显示差异，新增图片边界 Splash 逐像素检查也未通过。当前新增范围见 [第五十九批说明](docs/INCREMENT-59.md)，历史失败见相应原始批次。

模板链接样例：[可直接打开的 OFD/PDF、计划和预览](samples/documents/template-links/README.md)。支持首层模板中默认 Boundary 的内部 CLICK 链接、物理模板增改删除与所有实例同步、旋转展开及合并目标重绑定；显式 Region 支持单矩形、非零对象原点与单位 CTM 的对象局部坐标子集；外部/自动动作和通用交互仍未支持。507 项测试与发布目录验收通过不代表全库兼容或旧视觉门槛通过。

显式 Region 样例见 [运行说明及真实 OFD/PDF](samples/documents/regions/README.md)。只更新目标会保留原点击区域；`Region:[x,y,width,height]` 明确设置区域，`DefaultBoundary:true` 才恢复默认矩形。Region 是对象局部坐标，解析后的 Boundary/HitTest 是页面世界坐标；纯源对象平移可用，其余源变换、曲线/多区域和无法等价表示的输入会明确拒绝，GUI 点击未验。

非零原点样例见 [实际 OFD/PDF、平移/重排/复制/目标旋转计划](samples/documents/local-regions/README.md)。本轮依据规范的一般对象内部路径规则采用 Boundary-local 解释；Action Region 专用 CTM 规则和真实 OFD GUI 点击仍未验，不能视作完整 Region 语义已证。

`samples/documents/regions/README.md` 保留第二十九批的历史限制说明；当前非零原点与平移范围以第三十批说明为准，旧样例及原始验证证据不变。

有界嵌套页块已提供 `PageBlock.Parse/Create`、`PageLayer.Entries` 和 `AddBlock/FixedBlockBuilder`；保留既有叶对象次序，新增层级保留编辑、统一拒绝与缓存/聚合预算。[实际中文样例及命令](samples/documents/page-blocks/README.md)、[第三十三批范围与验证](docs/INCREMENT-33.md)。这不是首次支持展平读取/渲染；原四项视觉失败仍在。

可复用矢量样例见 [Composite OFD/PDF、CLI 生成及页编辑复现](samples/documents/composites/README.md)。支持文档级 Path/Text/Image 资源和最多8级无环嵌套、精确定位和逐层裁剪；包装对象 Alpha 必须255；文档级 Layer DrawParam 已可按字段继承。包装对象自身 DrawParam 与通用线型字段已支持；组透明度和页级遮蔽资源闭包明确拒绝。独立裁剪压力样例的 Splash 最大通道误差29超过容差1，仍未通过；公共样例也存在边缘差异，不能称全部视觉通过。[冻结的四页失败与复现命令](samples/documents/composite-clipping/README.md)、[第三十二批分层诊断](docs/INCREMENT-32.md) 保留原参考和门槛，没有产品回退。实际源码覆盖121 Partial /449 Pending /0 Complete，完整移植尚未完成。

向量与注释分组的 [两/三页中文 OFD、真实 PDF、预览和可复现计划](samples/documents/grouped-content/README.md) 已提供。向量支持64组/64叶/深8；注释支持64组/深8且恰好一个现有矩形、PNG或文字叶，支持保组更新、复制旋转合并和显式 PDF 展平。多叶外观、注释Composite、组样式/变换/透明度仍拒绝；向量Content的受限嵌套见第三十八批。14个上游模块为0完成/7部分/7未开始；570行是主源码文件映射，不能当模块或完成百分比。

[图层继承与颜色样例](samples/documents/styles/README.md) 提供真实中文两/三页 OFD/PDF、发布 CLI 与诊断命令。增量35的87项功能流程及当前复测均完成，但保留的精确色心门槛仍失败（Cairo通道差1、原容差0）；整体样式验收脚本返回1，不能称全视觉通过。原109已定位为双线性采样，225被拆为位置/变换、重复叠画及Java子透明度问题，原失败参考与门槛仍保留。

[高精度透明度与包装样式样例](samples/documents/precision/README.md) 提供实际四/五页 OFD/PDF及 CLI。原生保留完整 Alpha 乘积、连续 RGB 叠画，最终采样才转8位；独立分数控制通过。新88命令功能流程完成，但24个零误差色心中 Cairo/Splash 仍有失败，65层低透明度后端灰190对精确参考198，整体脚本返回1；不能称所有后端视觉通过。历史35样例保持原8位输出，当前输出差异单独记录，未改变旧参考/容差。

[双RGB色标轴向渐变样例](samples/documents/axial/README.md) 已提供两/三页OFD/PDF和对象编辑版。支持Path内联Direct渐变、Extend0–3、各色标独立颜色空间、可逆CTM、模板/Composite/裁剪与编辑合并。第三十七批记录471项测试和23项发布检查通过，75次CLI调用达到预期退出状态；新48个零容差色心仍有16项PDF后端失败（Cairo最大1、Splash最大3），整体渐变脚本返回1。独立手写PDF复现差异；未改旧门槛/参考，也未把所有预期退出调用称作全视觉通过。上述第三十七批样例保留双色标范围；当前多色标范围见第四十批。渐变DrawParam/Text/Stroke、重复/反射和组透明度仍拒绝。

[嵌套矢量样例与命令](samples/documents/nested-composites/README.md) 提供实际两/三页OFD/PDF、独立Fraction展开和预览。最多8级文档资源无环图，最近包装字段逐项继承，每层视口/裁剪和深度优先绘制顺序保持，循环/实例/叶/XML/累积裁剪预算明确拒绝。第三十八批记录482项测试与23项发布检查通过；65次功能调用达到预期退出，原生/Cairo对独立展开两页全buffer一致，Splash第一页最大差9超过原容差1，整体验收仍返回1。既有9/24、16/48等失败不变，不称全兼容。14模块和570源文件映射统计不变：0完成/7部分/7未开始，120Partial/450Pending/0Complete。

[同心圆径向画笔样例](samples/documents/radial/README.md) 提供两/三页实际OFD/PDF、对象编辑、原生预览及独立原始PDF。Direct双色标、环形区域、Extend0–3、局部逆CTM、双层Composite/模板/裁剪/编辑合并可用；原始圆经过剪切可显示椭圆。492测试/23发布检查通过，95功能调用达到预期退出；原生16个Decimal64色心及独立1408控制像素通过。Cairo5、Splash4个新色心仍失败（最大18/6、原容差0），独立原始PDF复现，整体脚本返回1，旧失败不变。共享4096轴向+径向画笔可用，4097明确拒绝。14模块仍0完成/7部分/7未开始；570源码文件映射121Partial/449Pending/0Complete，不是完成百分比。

## 当前可运行的功能

| 项目 | 已实现的范围 |
| --- | --- |
| `Ofdrw.Core` | 有界PageBlock树/条目、严格块ID与兼容读取；受限 CompositeGraphicUnit / CompositeObject 读写与毫米几何；OFD 命名空间、受限 XML 解析、`ST_Box` / ID、文档元数据、页树、四类页面区域、模板、有界书签/层级大纲/Fit与XYZ目标、文字/路径/图片快照、仿射矩阵和选定资源描述 |
| `Ofdrw.Packaging` | ZIP 包读写、区分大小写的包内路径、相对/绝对资源路径、输入大小/数量限制、拒绝危险或重复条目；读取时不落地解压，校验实际内容 CRC-32（非真实性验证） |
| `Ofdrw.Font` | 受限 SFNT/cmap4/12及6/13/Unicode0/4格式10兼容/度量；无 hint 的 glyf/复合/CFF1 CID 轮廓；显式 Latin/Han liga+kern 整形子集 |
| `Ofdrw.Imaging` | 实际受限 8 位 JPEG 解码及 RGB matrix/TRC ICC→sRGB；其余明确失败 |
| `Ofdrw.Layout` | 真正自动单栏段落换行/分页、字体度量和外伸边界、图片等比布局、基础整行表格/重复表头、多字体字号/RGBA/字间距富文本、整段/孤行寡行分页约束；复杂排版明确未完成 |
| `Ofdrw.Tool` | 多 OFD 合并及无签章页删除/移动/重排/复制/插入/受限裁剪、直角旋转/整页叠加、有界文字/路径/图片对象仿射变换、选定对象颜色/线宽/透明度/可见性、内嵌字体单/多TextCode文字替换及元数据更新；独立矩形 Path / PNG 图片 / 单行中英文文本 Watermark 注释新增/更新/跨页移动/删除；作用域资源/模板/ID/路径重绑定；独立附件增改删、合并及页面编辑保留（保留/删除引用不代表脱敏）；书签/大纲整体替换和显式清除、合并/页操作重绑定；签章或未实现语义明确拒绝 |
| `Ofdrw.Reader` | 文档级有界无环矢量资源闭包、逐实例递归渲染展开、实例/ID/XML预算及失败缓存；多文档选择、一开始的页码、模板尺寸继承、文档/页面资源目录、字体/图片原始字节、绘制参数继承、混合对象顺序和字面文本抽取；严格注释索引/页关联/矩形、受限 PNG 图片和单行文本外观；文档附件元数据/相对路径/按 ID 读取及配额；书签/大纲页引用及视口校验、规范包路径共享模型和导航总预算 |
| `Ofdrw.Writer` | AddBlock/FixedBlockBuilder嵌套结构；AddComposite / FixedCompositeBuilder 最多8级无环可复用矢量定义及页面引用；新建多页 OFD、模板、固定坐标文字、路径、内嵌 RGB PNG、继承绘制参数、字体名称引用、唯一 ID 和保护已有文件 |
| `Ofdrw.Converter` | 受限Path轴向Shading2/径向Shading3与Function2矢量渐变；实际 OFD→PDF1.7：Form 矢量轮廓及隐藏 Type3/Unicode 文本、描边/弧线、选定复合裁剪、PNG/JPEG；受支持范围内可搜索，受支持矩形/PNG/文本注释需显式同意静态展平，可显式嵌入文档附件（重复名不覆盖、空文件可用），命名目标/层级大纲与附件共用 Names 字典；未支持内容明确拒绝 |
| `Ofdrw.Graphics` | 双色标Direct轴向/同心圆径向Path填充、局部逆CTM连续插值；8 倍采样、48MiB 分块缓冲页面预览：填充直线/二次/三次曲线/弧线、内嵌字体文字及 HScale、选定 PNG/JPEG、样式/透明度、正宽路径端点/连接/正虚线、Path/Text 分组裁剪及 ApplicationBox；其余明确 Unsupported |
| `Ofdrw.Cli` | `create-composite` / `inspect-composites` 真实矢量生成和检查；`create` 生成两页文字样例，`create-graphics` 生成模板/文字/路径/图片样例，`inspect` 读取元数据与直接文字；`inspect-attachments` / `extract-attachment` / `edit-attachments` |

写入的坐标、页面尺寸、字号和字符间距单位均为毫米。字体可按名称引用，或通过 `AddEmbeddedFont` 注册已获使用权的 SFNT 字体。内嵌字体按 cmap/hmtx 生成间距；名称引用仍使用统一一个字号的间距，不冒充字体度量。`AddShapedText` 可显式启用 Latin/Han 的有界ccmp（GSUB1/2/4及extension7）、liga和kern；多字形输出限单标量或完整不等计数源簇、名义横向定位。等计数多源簇、非名义多字形定位、组合附加符号、BiDi、locl和复杂整形仍缺；单栏段落/图片/基础表格可由 FlowDocument 自动布局分页。

## 构建、测试与运行

安装受支持的 **.NET 10 SDK**。选择理由和本次工具链见 [DOTNET.md](docs/DOTNET.md)。项目没有第三方 NuGet 依赖，`NuGet.Config` 清空源；不需要用户凭据或数据库。

```sh
dotnet build OFDRW.NET.sln --configuration Release
dotnet run --project tests/Ofdrw.Tests --configuration Release -- artifacts/test-results.xml

# 先创建输出目录；create 默认保护已有文件，不覆盖。
mkdir -p artifacts
dotnet run --project samples/Ofdrw.Cli -- create artifacts/sample.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect artifacts/sample.ofd
dotnet run --project samples/Ofdrw.Cli -- create-graphics artifacts/graphics.ofd
# 字体文件应已核对使用权；示例文字须在字体字形覆盖范围内。
dotnet run --project samples/Ofdrw.Cli -- create-measured /path/to/licensed.ttf artifacts/measured.ofd "Hello OFDRW.NET"
```

Linux/macOS 也可运行 `./scripts/test.sh`。Windows 可直接运行上面的 `dotnet` 命令并用 `mkdir artifacts` 建目录。测试是无需测试框架包的可执行回归套件：失败返回非零退出码，可选输出 JUnit XML；请使用这里的命令，`dotnet test` 不会执行此套件。

最小使用示例：

```csharp
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

var document = new FixedDocumentBuilder(
    new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "示例"));
var font = document.AddFont("Noto Sans CJK SC");
document.AddPage().AddText("你好，OFD", new Box(20, 20, 100, 10), font, 5,
    advances: [5, 5, 5, 5, 5]);
document.Write("example.ofd");

using var reader = OfdReader.Open("example.ofd");
Console.WriteLine(reader.GetPageCount());
Console.WriteLine(string.Concat(reader.ExtractText()));
```

## 带注释合并和页编辑

[四页真实样例及命令](samples/documents/annotated-pages/README.md) 覆盖多个 OFD 合并后再复制、插入、移动、删除、重排和裁剪，保留独立注释索引、正文/字体图片和资源作用域。裁剪不删除注释或正文数据，不构成脱敏。新增每个 reader 共享的资源遍历/解析/作用域索引预算，拒绝超预算文件；同序资源作用域共享缓存。

## 矩形注释样例与命令

小型自生成样例见 [samples/documents/annotations](samples/documents/annotations/README.md)：内含原始 OFD、编辑计划、真实注释 OFD、静态展平 PDF 和预览。OFD 保留独立 `Annotations/PageAnnot` 文件及 Unicode 注释元数据；PDF 仅展平可见矩形，正文仍可搜索，不生成交互式 PDF 批注。

```sh
dotnet run --project samples/Ofdrw.Cli -- edit-annots samples/documents/annotations/edit-plan.json artifacts/annotated.ofd samples/documents/annotations/source.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect-annots artifacts/annotated.ofd
dotnet run --project samples/Ofdrw.Cli -- convert-pdf artifacts/annotated.ofd artifacts/annotated.pdf --flatten-annotations
```

单文档无签章编辑支持填充无描边矩形 `Path`，以及单 PNG `ImageObject` / 单行 `TextObject` 的 `Watermark` 注释。支持新增、整体更新、移到目标页注释末尾、删除；`ReadOnly` 缺省为 true，样例显式设为 false。普通合并及删页/重排/复制/插入/裁剪、直角旋转、显式注释层序同意的叠加和选定正文对象/文字编辑可保留这三种受支持注释。其他注释形状/类型、参数、差异打印与缩放/旋转锁定标志明确 Unsupported。删除、隐藏和展平不构成脱敏，注释备注也不会变成 PDF 正文。

## PNG 图片注释

[可复现的三页 OFD/PDF 和命令](samples/documents/image-annotations/README.md) 支持真实 PNG 透明像素、整体透明度、直角朝向、局部视口以及页编辑/合并；不支持通用注释外观或签章。新增 `GetAnnotationAppearances` 返回混合 Path/Image；旧 Path-only 查询遇图片明确拒绝。Native/Cairo 全缓冲像素检查通过；Splash 图片边界逐像素门槛仍失败，详见第二十二批记录。

## 文本注释

[真实中英文三页 OFD/PDF 与命令](samples/documents/text-annotations/README.md) 使用已有文档内嵌字体和实际 cmap/hmtx/字形轮廓，支持单行增改移删及混合注释页编辑/合并/展平。缺字、复杂脚本、溢出或未支持字体明确拒绝。已修复重复合并后生成超过 Reader 聚合预算的不可读文件问题；现在完成包验证通过后才返回。新文本切片通过实际 CLI、独立 FreeType/字体/Unicode 验证；整库原视觉失败保持。

## 明确的边界

尚未完成完整布局、完整字体/复杂整形、通用图形栅格化（已支持选定正宽度路径描边和 Path/Text 裁剪，完整语义仍待实现）、通用图片解码、完整裁剪/通用 ICC/渐变、完整 PDF 导入/导出及通用图片/HTML/SVG 转换、通用合并/对象编辑（选定无签章页操作已实现）、签章/验签、国密算法、文档加密与长期保存校验。没有为这些功能提供空实现，也不宣称可一键转换或完全兼容。

读取器默认要求 OFD 2016 命名空间；可用 `inspect --legacy-namespace` 精确接纳旧 URI `http://www.ofdspec.org`，拒绝 URI 前缀冒充、空命名空间及混杂模式。日期默认兼容非补零年月日，`--strict-dates` 保留严格模式；不做模糊区域设置解析。经典单磁盘 ZIP 可读；ZIP64、多磁盘 ZIP 和自解压/带额外尾部结构的 ZIP 不在本阶段支持范围。未知页面节点可从该页的 XML 快照取回，但高层模型不是任意文档无损编辑器；`FixedDocumentBuilder` 只生成新文档。

`GetPageText` 返回页面直接 `TextObject/TextCode` 的字面内容及 XML 顺序；`GetPageTextWithTemplates` 按模板/页面/图层顺序包括模板的字面文字。二者均不重建正文的字形映射或几何阅读顺序，不输出注释文字；`GetPageTextWithTemplates` 仍经完整绘制场景进行严格注释校验。缺省 `TextCode.X/Y` 在模型中保留为 `null`；选定绘制层解析继承、Delta 和单字形 CGTransform，其他高级映射明确拒绝。页面尺寸按页面区域、模板声明层序、文档区域依次继承，完全缺失区域时回退 A4。未声明的模板和恶意资源路径明确报错。

本阶段在 Debian 13 / .NET 10.0.14 上通过 297 项回归、23 步发布目录验收、57 项真实带注释页流程检查及 32 项真实多段文字检查；旧编辑/页面组合/对象/外观流程的 78/69/38/33 项回归通过。此前批次的原生栅格、自动布局、合并、图片、PDF、绘制证据继续保留。真实中文/连字、路径/描边/弧线、复合裁剪和图片已实际导出为 PDF，并用 pypdf、Poppler、FreeType/Pillow 核对文字、字体程序、页数、版面和像素。72 个自制 JPEG 经独立解码比对；这不等于任意 JPEG 的完整有效性保证。完整视觉/字体/图片格式、PDF/A/UA、Windows/macOS 和签章互操作尚未验收。[验证记录](docs/VALIDATION.md) 区分实际证据与限制。

## 完整移植的跟踪方式

- [第二十三批单行中英文文本 Watermark 及聚合输出可读性修复](docs/INCREMENT-23.md)

- [第二十二批 PNG 图片 Watermark 注释及尚未通过的 Splash 边界门槛](docs/INCREMENT-22.md)
- [第二十一批渲染差异独立诊断](docs/INCREMENT-21.md)
- [第二十批带注释旋转/叠加及正文编辑](docs/INCREMENT-20.md)

- [第十九批带注释页编辑/合并及资源聚合预算](docs/INCREMENT-19.md)

- [第十八批矩形注释读写、编辑及显式展平](docs/INCREMENT-18.md)

- [第十四批对象仿射编辑、输出有界性及TTF精确根因](docs/INCREMENT-14.md)
- [第十三批直角旋转、整页叠加与覆盖率诊断](docs/INCREMENT-13.md)
- [第十二批无签章页编辑、复制文本顺序修复及Splash原因对照](docs/INCREMENT-12.md)
- [第十一批富文本、Cairo相位修复及仍未通过的Splash像素诊断](docs/INCREMENT-11.md)
- [第十批段落分页约束、原生描边/复杂裁剪与已知渲染器差异](docs/INCREMENT-10.md)
- [第九批原生小字修复、填充弧线及独立像素验收](docs/INCREMENT-09.md)
- [第八批真实自动布局和原始小字失败诊断历史](docs/INCREMENT-08.md)
- [第七批合并/ICC/裁剪历史](docs/INCREMENT-07.md)
- [第六批 JPEG/缩放/区域历史](docs/INCREMENT-06.md)
- [第五批可搜索矢量 PDF 历史](docs/INCREMENT-05.md)
- [第四批真实中文/OTF 绘制历史](docs/INCREMENT-04.md)
- [第三批历史范围与验收](docs/INCREMENT-03.md)
- [第二批增量、语义差异及恢复步骤](docs/INCREMENT-02.md)
- [上游精确来源与可复现清单](docs/UPSTREAM.md)
- [14 个模块的迁移范围、依赖顺序及验收条件](docs/MIGRATION.md)
- [全部主源码、测试、资源和 Maven 依赖清单](docs/inventory/summary.json)
- [第三方许可证、复制源码与字体风险](docs/DEPENDENCIES.md)
- [架构与源码映射](docs/ARCHITECTURE.md)

这是全新目录、独立 Git 仓库。未混入其他业务工程、数据或凭据。仓库未配置 NuGet 发布或部署流程。

`render-polygons <input.ofd> <page> <width> <height> <new.png>` 仅接受选定的无描边、纯色 S/M/L/C 多边形页面及可支持的裁剪。文字、图片、曲线、描边和复杂裁剪会返回错误并不生成输出；它不是通用 OFD 转图片器。`convert-pdf` 已实现下面所述的有限 PDF 导出。历史范围见第三批说明，当前 PDF 扩展见第五批说明。


`create-drawing <licensed-font.otf> <new.ofd>` 生成真实中文/ffi 连字/字距、曲线和 PNG 的绘制样例；`render <input.ofd> <page> <width> <height> <new.png>` 绘制选定页面子集。可直接使用仓库 [OFL 测试字体](tests/Ofdrw.Tests/Fixtures/LicensedFonts/)，其版权/完整许可/固定来源和重命名派生记录单独保留，不适用代码的 MIT 许可。完整原字体也做了实际导入绘制，但未将 16 MiB 原文件提交。

```sh
dotnet run --project samples/Ofdrw.Cli -- create-drawing tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf artifacts/drawing.ofd
dotnet run --project samples/Ofdrw.Cli -- render artifacts/drawing.ofd 1 960 640 artifacts/drawing.png
```

原生 `render` 已支持选定路径描边和文字/曲线裁剪；发丝线、零长度虚线项/退化子路径、普通 TextObject 描边、Boundary/嵌套裁剪、未内嵌字体或缺字会明确报错并不创建输出；选定 JPEG 已可实际解码绘制。`render-polygons` 保留更窄的直线预览接口。所有输出名称默认保护已有文件。当前范围、仍失败的富文本像素诊断与复现实验见第十一批说明。原八页小字失败诊断已在完全相同输入和参考像素下通过原门槛：IoU 0.96543–0.97609，旧失败证据保留。8 倍采样保留原页级工作限制，复杂或高密度页面可能触发限制并明确失败。


PDF 导出可以直接运行：

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf input.ofd artifacts/output.pdf
dotnet run --project samples/Ofdrw.Cli -c Release -- create-pdf-sample tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf artifacts/pdf-sample.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/pdf-sample.ofd artifacts/pdf-sample.pdf
```

当前 PDF 用共享 Form 画可见矢量轮廓，并保留位置一致的隐藏 Type3/ToUnicode 可搜索文本、矢量路径和独立图片对象，不是全页截图。它保存已用字形轮廓，不嵌入原始 TTF/OTF 二进制字体程序。需要已内嵌且允许轮廓嵌入/子集的字体；无字体、缺字、复杂文字属性、签章/未支持注释/动作、未支持的裁剪/颜色/页面区域等会在输出前报错。JPEG 必须在资源限制内实际熵解码和像素重建成功后才保留 DCT 数据；不宣称任意 JPEG 完整有效或所有损坏均可识别。HScale、ApplicationBox、物理页内的 ContentBox/ArtBox 与 BleedBox 已支持，扩展印刷区域仍拒绝。输入/Unsupported 返回1，参数用法错误返回2，已有文件不会覆盖。`--legacy-namespace` / `--strict-dates` 也可用于 PDF 转换。当前范围、许可和未测项见第六批说明。

本地可展示样品已保全在 `artifacts/samples/increment-06/image-sample.pdf`、`image-sample-1.png`、`image-sample-2.png` 和多文档 `multi.pdf`，完整样品包为 `artifacts/OFDRW.NET.samples.zip`。这些产物不会自动包含在 Git 中；运行 [样品保全脚本](scripts/preserve_samples.py) 可从通过的验收目录重新生成，版权/OFL/来源和 SHA256 随包保留。它们仅含本项目自制内容和许可字体。


可直接合并受支持的 OFD，再导出真实 PDF：

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- merge-ofd artifacts/merged.ofd first.ofd second.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/merged.ofd artifacts/merged.pdf
```

当前合并保留页面顺序、独立作用域的字体/图片/DrawParam/模板引用和页面区域；同名文件和相同源 ID 分配独立新 ID。新文档有自己的元数据；它不是无损整库编辑器。签章输入明确拒绝；动作/未支持注释/附件/加密等未实现内容也拒绝。合并包装二进制不等于完整字体/图片验证，导出/预览仍需实际解码。矩阵/TRC 型 RGB JPEG ICC 已实际转为 sRGB；LUT/CMYK/HDR、PNG iCCP 和矢量 ICC 仍未支持。PDF 和原生预览均支持选定带 Area DrawParam 的描边文字/路径裁剪；完整裁剪仍待实现。

合并样品：`artifacts/samples/increment-07/merged.ofd`、`merged.pdf` 和五页 `merged-N.png`，含三个源 OFD、真实不同轮廓的许可 CJK 字体和图片。五页与源 PDF 的独立渲染像素完全一致。旧样品保留，当前样品 ZIP/完整 Git bundle/恢复 tar 包含许可和 SHA256 清单；合并生成方法见[第七批记录](docs/INCREMENT-07.md)。Windows/macOS、完整布局/签章/视觉兼容仍未验收。


自动布局可直接输入段落，按字体度量换行和跨页，调用者无需指定每行坐标：

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- create-layout-sample tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf artifacts/layout.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- layout-text licensed.otf prose.txt artifacts/prose.ofd 120 100
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/layout.ofd artifacts/layout.pdf
```

样品自动生成五页，包含真实中文段落、按比例放置的图片和跨页重复表头的基础表格；同样正文改变纸宽后为5页/57行与3页/29行，文字完整保留。当前流式文字是明确的未整形 Latin/Han 子集，尚无复杂整形、完整复杂排版、浮动、多栏和完整断行规则。`LineSpacing` 是最小字号倍率，其他尺寸用毫米。OFD/PDF 布局路径通过独立验收；第八批原生小字失败诊断已在第九批通过原门槛，原输入和参考像素完全相同，旧失败证据保留。Type3 字形/Unicode 不等于原字体二进制嵌入。

自动布局样品在 `artifacts/samples/increment-08/layout.ofd`、`layout.pdf` 和五页 `layout-N.png`；其 `diagnostics` 保留原始失败历史。最新修复后的持久样品在 `artifacts/samples/increment-09/`：窄版/宽版 OFD、PDF、原生 PNG 和同一 FreeType/Poppler 参考，以及填充/旋转弧线、CFF/TTF 分数像素位置样品。旧样品全部保留。Windows/macOS、完整视觉/布局/签章互操作仍未验收。

段落可用 `layout-text licensed.otf prose.txt output.ofd 70 100 --orphans 3 --widows 3`，或 `--keep-together` 要求整段放在一页；约束无法满足会在写文件前明确失败。孤行/寡行参数是托管扩展，不能据此宣称 Java 布局 API 等价。当前新增可用范围、独立验证及低分辨率 Cairo Type3/Splash 虚线接缝差异见[第十批记录](docs/INCREMENT-10.md)。第十批历史中该中文描边文字裁剪800×600预算拒绝；第十一批按实际掩码位跳过空白工作，原预算内已通过800×600。复杂/高密度页面仍可能预算拒绝，不保证所有1M像素页面都能完成。持久新样品位于 `artifacts/samples/increment-10/`，历史样品保留。

富文本可运行 `layout-rich rich.json new.ofd licensed-cjk.otf licensed-latin.ttf`；JSON字段严格匹配，示例和可用范围见第十一批说明。原Cairo低分辨率Type3问题已通过不改输入/参考的矢量轮廓绘制解决，原八页Cairo1× IoU0.97534–0.98650。新增双色字体/字号/透明度宽版在Splash1×仍为0.94309，低于0.95；原生和Cairo通过，Splash8×通过不等于1×通过。新富文本验收报告保持 `passed:false` 并返回1，不宣称所有渲染器视觉一致。已知失败、样品和恢复路径见 `docs/INCREMENT-11.md`。


`edit-ofd <plan.json> <new.ofd> <base.ofd> [insert-sources...]` 已实际实现无签章页操作，JSON示例、严格页码规则、预算与验证见[第十二批](docs/INCREMENT-12.md)。输出保护已有文件；带签输入明确拒绝。裁剪/删页不是脱敏，未用资源及裁剪外文字可能仍能取回。PDF隐藏Unicode层已按整页源顺序排队，修复pypdf富文本误插换行；PDF仍未标记结构，不承诺PDF/UA或通用几何阅读顺序。宽版Splash1×仍为0.943089<0.95，报告保持false。


`edit-ofd` 新增 `rotate`（degrees90/180/270）与 `overlay`（显式source/sourcePage、dx/dy、behind）操作。实际转动OFD对象/模板/裁剪与四类页框，整页叠放保留目标Physical/Application画布；具体坐标、上游差异和六页验证见[第十三批](docs/INCREMENT-13.md)。这仍是受限新文档编辑，不是通用对象/注释编辑或签章有效性保留。当前Library附件传递连接失败，没有确认的library_file_id；已验证PDF/OFD与恢复包保留在本地artifacts。

`inspect-objects input.ofd page` 返回可编辑直接对象的ID；`edit-ofd` 的 `transform-object` 支持有界非奇异世界仿射矩阵，并保留变换后的原硬边界/裁剪与资源。模板/混合来源需先生成并重新检查，详见[第十四批](docs/INCREMENT-14.md)。TTF3像素差异已精确归因于采样边界规则，默认结果仍false；没有用坐标补偿或有反例的采样候选伪称修复。Library授权重试仍因初始连接失败，没有确认附件ID。

`inspect-object-order` / `edit-object-order` 可按完整 ID 列表重排同一正文 Layer/PageBlock 的直接子项，保留父子关系、坐标、资源及其他包部件；源文字和 PDF 文字层次序随绘制次序改变。[范围与命令](docs/OBJECT-ORDER-EDITING.md)、[两页中文 OFD/PDF](samples/documents/object-order/README.md)。这不是 OCR、几何阅读顺序或脱敏；模板/资源内容/注释不在选择范围，带签及有歧义输入拒绝。

`inspect-font-bindings` / `embed-fonts` 可按精确资源部件、字体 ID 和原声明名称，为没有 FontFile 的字体补入调用者指定且获许可的静态 TTF/CFF1 OTF，保留原文字/坐标/ID 与其他包部件。[范围与拒绝条件](docs/FONT-EMBEDDING.md)、[真实中文 OFD/PDF 与运行计划](samples/documents/font-embedding/README.md)。不扫描系统字体、不证明所选字库是原字体、不替换已有字体或重新排版。旧 18 个非构建/运行必需的历史归档载荷已按用户具体决定删除，相关旧历史回放已退役；旧轮次中的“全部历史保留”是当时快照，当前源码及必要测试仍保留。

`edit-document-info` 可只修改标题、作者、主题、摘要、创建工具信息和有序关键词；保留原 DocID、日期文本和所有其他包部件，不走页面重建。组合补丁按最终状态一次验证，空字符串、删除和不修改含义不同。[API/边界](docs/DOCUMENT-INFO-EDITING.md)、[中文样例与计划](samples/documents/document-info/README.md)。这不是脱敏或签名验证，也不会自动修复缺失字体。

`VectorCanvas` 提供有界矢量路径、RGB 填充/描边、仿射变换及路径/状态保存恢复，可向固定页面或模板追加有序图元块。[API、固定视口裁切和 Java 语义差异](docs/VECTOR-CANVAS.md)、[中文 OFD/PDF 及生成命令](samples/documents/vector-canvas/README.md)。不是完整 HTML Canvas、Java Canvas/Div 或文字/图片画布 API；旧视觉失败仍保留。

`VectorCanvas.Clip()` 支持捕获变换后的直线 NonZero 多边形及孔洞，并保存/恢复或替换区域；输出显式 OFD 1.2 TransFlag=false，后续绘制变换不移动旧区域。[三页中文裁剪/模板样例](samples/documents/canvas-clip/README.md)。曲线裁剪及原 Java 逆矩阵 wire 全等价未实现/未声称。

`ImageMaskOperations` 提供有界 RGBA 蒙版和去白背景；CLI `image-mask`、`image-clear-white` 输出透明 PNG，可供现有 OFD writer 使用。[上游 B/R 灰度次序等精确范围](docs/IMAGE-MASKS.md)、[中文图像 OFD/PDF 样例](samples/documents/image-mask/README.md)。不是 OFD 脱敏或电子签章。

`FlowDocument.AddPositionedParagraph/AddPositionedRichParagraph` 在指定页面毫米矩形内测量多行文字，不推进正文；溢出拒绝，`layout-rich` 支持互斥的 `position` 框。[API 与上游绝对段落差异](docs/POSITIONED-PARAGRAPHS.md)、[中文两页表单与命令](samples/documents/positioned-paragraph/README.md)。定位下划线、复杂整形及完整 Java 布局未完成。

第十五批新增 `SetObjectAppearance` / CLI `set-appearance`：按原始对象ID修改选定文字/路径的RGB颜色、路径线宽及对象透明度/可见性，保留继承参数和显式颜色空间；不切换绘制开关，隐藏不是脱敏。范围、实际文件验证与仍失败的门槛见 [第十五批说明](docs/INCREMENT-15.md)。第十六批另提供 [可运行的OFD/PDF样例](samples/documents/text-edit/README.md)；项目样例交付不代表Library附件已保存。

文字替换 API 与CLI边界、字体/Unicode/布局验证及两个仍失败的历史门槛见 [第十六批说明](docs/INCREMENT-16.md)。样例目录含 [两页OFD](samples/documents/text-edit/edited.ofd)、[可搜索PDF](samples/documents/text-edit/edited.pdf) 和可复现命令；不含个人数据。

第十七批 `ReplaceTextCodes` / CLI `replace-text-codes` 按原顺序原子替换全部固定位置TextCode，保留省略坐标和空段锚点，重新测量间距。它不自动续排、增删段或重建段落。字段和边界见 [第十七批说明](docs/INCREMENT-17.md)，同一小型样例目录已更新，旧固定提交链接与恢复样例保留。

第二十批新增 [可复现注释组合样例](samples/documents/annotation-composition/README.md)：真实中文正文替换、路径变换/改色、90°/270°旋转、来自非零原点页面的叠加，注释保留独立结构、元数据和裁剪。`overlay` 遇到声明注释的文档必须显式设置 `annotationLayers: true`：所有正文先按来源顺序绘制，所有注释随后绘制；不能在另一来源的注释之上插入正文。功能验收通过和视觉门槛未过分别记录，完整移植仍未完成。

第二十一批没有提交未经跨渲染验证的修复。Cairo2>1、原生TTF旋转3像素、宽版Splash和原JavaAWT差异仍失败；已加入 [无字体最小复现及冻结参考](samples/documents/render-reliability/README.md)。隔离组候选因破坏Splash被否决，产品源码/CLI和已有用户样例保持49e43a1的精确字节。

## 文档附件切片

已可按精确字符串 ID 读取、增改删、显式导出中文文本/PDF/零字节附件；[可复现小样例](samples/documents/attachments/README.md) 与 [完整范围及测试证据](docs/INCREMENT-24.md)。附件不执行、不自动解包，显示名称不作为输出路径。第二十四批曾拒绝附件合并/PDF；当前第二十五批已支持上述有界保留与显式嵌入。未启用嵌入选项、同 ID 冲突或无载荷元数据等情况仍明确拒绝，绝不是脱敏。独立审查发现并修复了 STORED/DEFLATED ZIP 内容与 CRC 不符仍能导出的缺陷；CRC 只检测损坏，不是签章。

固定570份上游主源码当前映射为 **133 Partial / 437 Pending / 0 Complete**（7 Partial/7 Pending 模块）。31329063 的实际旧值是89/481，87/483已过期。第二十四批新增附件映射，第二十六/二十七批新增有限导航/动作映射，第二十九批新增四个 Region 结构映射，第三十一批新增五个单层 Composite 映射。第三十二批是渲染诊断，没有新增运行时行为或提升覆盖状态；第三十三批新增两个有界PageBlock结构映射；第三十四批扩展10个已有Partial映射；第三十五批新增两个有界样式解析器Partial映射，并扩展八个已有Partial映射。第三十六批扩展已有精度/样式行为，第三十七批新增四个有界轴向颜色结构映射，第三十八批扩展十三个既有Partial映射，第三十九批新增一个有界径向结构Partial并扩展八个既有Partial。详见清单逐项目标/剩余行为。

## 附件合并与 PDF 嵌入

[六页真实 OFD/PDF 样例及复现命令](samples/documents/attachment-pipeline/README.md)覆盖中文/英文、重复名称/载荷和零字节附件。合并按 reader/文档保留整份列表一次，跨文档同字符串 ID 明确拒绝；页编辑保留基础文档及成功插入/叠加过的文档附件，即使随后删掉其全部页面。PDF 须显式 `--embed-attachments`，本样例另须 `--flatten-annotations`；没有丢弃附件的默认成功。元数据保存在自定义字段，PDF 文件名采用安全唯一名称，未承诺通用查看器隐藏规则。元数据记录没有 FileLoc 时仍拒绝嵌入，真正零字节文件可用。独立提取发现并修复空 Flate 流编码缺陷，详见第二十五批说明；删除引用从不等于脱敏。

## 书签、大纲与内部跳转

[七页 OFD/PDF 与复现命令](samples/documents/navigation/README.md)包含中英文标题、Fit/完整 XYZ、命名书签、展开/折叠层级，以及五个附件。`edit-navigation` 整体替换/清除两组导航；`inspect-navigation` 读取。合并/页面重排与旋转保留引用，重复页绑定首个输出实例；删掉目标页或裁剪排除目标点会拒绝，可显式 `clear-navigation` 后操作。暂不支持带导航叠加、外部/自动/Region 动作和一般页内点击区域；第二十七批新增下述默认外接矩形子集。独审发现并修复多 DocBody 别名重复缓存导航树的资源放大问题。资料限制、未验平台及旧视觉失败仍保留，完整迁移未完成。


### 第二十七批：正文矩形页内链接

[七页可复现 OFD/PDF](samples/documents/links/README.md)支持正文 Text/Path/Image 对象的单个 CLICK/Goto：默认外接矩形、直接 Fit/完整 XYZ 或命名书签。`edit-links` 增改移除、`inspect-links` 检查；页面重排、复制、直角旋转和合并重新绑定实际页 ID/目标点，重复目标绑定首个输出实例，PDF 输出真实 Link 注释。附件、原有注释和文档导航同时保留。链接不会执行任何动作或访问网络。

删除仍被链接的目标页会拒绝；先显式移除链接再操作。部分裁剪点击区域、隐藏链接对象、斜切/任意角度变换、链接叠加、模板链接、显式 Region、页面打开/外部动作均未支持。GUI 点击、Windows/macOS、PDFUA 和完整标准/Java API 兼容没有验收；旧视觉失败仍保留。见 [本批证据与边界](docs/INCREMENT-27.md)。


Increment81 adds bounded atomic exact TextCode maps for selected original-host pages, preserves unmatched XML spacing, refuses unsupported glyph/fallback/reflow semantics, and explicitly emits only the selected input document. [Chinese reproducible sample](samples/documents/text-maps/README.md), [scope and evidence](docs/INCREMENT-81.md). 14 modules0Complete/8Partial/6Pending;570main Java source mappings161Partial/409Pending/0Complete. These are not completion percentages; old visual failures and NOT_VERIFIED digest boundaries remain.


Increment82 adds bounded detached custom XML catalogs and explicit PDF embedded-file preservation. No XSD execution/validation, automatic external access, opaque ID rebinding, PDF structure-tag or signature-validity claim. [Chinese reproducible sample](samples/documents/custom-tags/README.md), [scope/evidence](docs/INCREMENT-82.md).14modules0Complete/8Partial/6Pending;570main Java source mappings163Partial/407Pending/0Complete, not completion percentage.

Increment83 adds explicit-font bounded Unicode TXT→OFD/PDF and source TextCode UTF8/LF export. See [scope and verification](docs/INCREMENT-83.md) and [replayable Chinese samples](samples/documents/plain-text/README.md). Full migration, shaping/signatures and existing visual failures remain incomplete.

第84轮：PNG/JPEG完整解码后分页导入、双轴等比缩小与默认15PPM、原编码载荷保留及PDF/旋转合并链；历史回放统计改为清单实算。[范围和未通过的零差观察](docs/INCREMENT-84.md)，[可重放图片样例](samples/documents/image-pages)。完整移植仍未完成。

第85轮：[原图片差异分层定位及有界源文字过滤](docs/INCREMENT-85.md)，支持`export-text --objects`，原视觉失败保持false；[小型可重放筛选样例](samples/documents/filtered-text)。

Increment 89 adds bounded optional document classification (`DocUsage`) through read/write, metadata edit, selected merge and per-document PDF XML. It also consolidates exact frozen recovery containers into bounded providers without increasing historical identity limits. See [increment 89](docs/INCREMENT-89.md), [representative documents](samples/documents/document-usage/README.md) and [recovery format](docs/RECOVERY-PROVIDERS.md). Current source-file mapping counts are 0 Complete / 173 Partial / 397 Pending across 570 main Java files; the 14 modules remain unfinished.

Whole ZIP payload verification (including unused resources): `Ofdrw.Cli verify-package input.ofd`. See [the exact scope and commands](docs/package-integrity.md); CRC/SHA are not OFD conformance or cryptographic verification.

PDF ordered page export: `Ofdrw.Cli convert-pdf input.ofd new.pdf --pages 4,2,1,4`; explicit `--document N` for multiple documents. See [scope and navigation policy](docs/INCREMENT-108.md) and [Chinese commands](samples/documents/pdf-page-selection/README.md).

Offline static HTML preview is now available through `export-html`; see [scope, limits and verification](docs/INCREMENT-109.md) and [Chinese sample commands](samples/documents/offline-html/README.md). This bounded SVG-image preview has no HTML text selection or interactive navigation.

Local109 continuation: HTML display acceptance is **blocked by managed browser policy** in this environment. The explicit static probe does not start a browser and cannot pass browser/full acceptance. [Exact independent scope and source-text export extension](docs/INCREMENT-109-CONTINUATION.md).

Selected original package bytes can be exported with
`export-part input.ofd /Doc_0/Res/font-1.otf new-font.otf --max-bytes 8388608`.
The new `OfdPackage.CopyPartTo` stream/file API checks length/CRC before target
writes and avoids a full decoded-part array; it does not verify XML/OFD semantics,
unselected payloads or signatures. See [the exact scope](docs/INCREMENT-110.md).

`OfdPackage.GetDirectory` now exposes a bounded borrowed read-only ZIP directory
view, including inferred/explicit containers, immutable child names and existing
checked part/XML/copy operations. `inspect-directory input.ofd /Doc_0/Res` inspects
metadata without decompressing payloads. Opening the package still buffers the ZIP;
this is not a mutable filesystem container. See [scope and budgets](docs/INCREMENT-111.md).

Increment112: [bounded mutable package drafts](docs/INCREMENT-112.md), including direct file replacement/removal, detached XML snapshots and whole-package Flush with empty directories. Full upstream mutable filesystem/cache semantics remain pending; the administrator-blocked HTML chain stays local.

Increment113: [existing package snapshots](docs/INCREMENT-113.md) import all decoded parts and explicit empty directories into detached drafts, with guarded unsigned/unrestricted OFD entry and `repack-ofd` CLI. Raw container copying is not full OFD validation or signature preservation; this unverified HTML chain remains local.

图片分页导入可使用 `convert-images new.ofd scan.bmp scan.gif scan.tif --page 210 297 --ppm 15`。受支持的静态 BMP/GIF/单页 TIFF 解码为 PNG 资源；原 PNG/JPEG 仍保留编码字节。动画、多页 TIFF 等超范围输入明确拒绝，扫描文字不产生 OCR 或可搜索文字。见[格式子集、预算和兼容边界](docs/INCREMENT-114.md)。HTML 显示验收仍受管理员限制，本地提交链尚未推送。

页面正文对象可通过 `edit-ofd` 的 `{"action":"remove-object","page":1,"object":12}` 按原输入 ID 移除；支持的嵌套 PageBlock 叶子保持顺序和空组，模板/注释不在选择范围。删除绘制内容不等于脱敏，旧资源和附件可能保留。见[范围及失败边界](docs/INCREMENT-115.md)。

Bounded fixed-writer internal bookmarks/outlines: see [increment116](docs/INCREMENT-116.md). All generated targets are validated at Build against current body page areas. This is partial generation support, without external actions or GUI acceptance.

Writer正文图元内部链接：`SetLastObjectLink` 可设置、替换或清除最后一个正文 Text/Path/Image 的单一内部 CLICK Goto，生成时重验当前目标与页面区域。范围和验证入口见 [第118批说明](docs/INCREMENT-118.md)；不执行外部动作，不包含GUI点击验收。

Body PageBlock callbacks can now assign bounded internal links with `FixedBlockBuilder.SetLastObjectLink`; template/resource groups remain refused. See [scope and sample](docs/INCREMENT-119.md).

Attachment lifecycle editing now preserves validated supported document navigation and passive business XML; active Document.xml aliases remain refused. See [scope](docs/INCREMENT-120.md).

Navigation replacement/clear now preserves supported passive business XML and attachments; [scope and validation](docs/INCREMENT-123.md). Page rebinding of business XML remains unsupported.

Unicode `cmap10` 字体兼容现已进入内嵌中文 OFD、原生/PDF/SVG 与分页流程；[边界与证据](docs/UNICODE-CMAP10.md)、[实际样例](samples/documents/unicode-cmap10/README.md)。保留现有映射选择优先级，不拼表、不猜编码，不扩称 Windows 或 Java 完整等价。

[二值图像蒙版](docs/DOCUMENT-IMAGE-MASKS.md) 已接入原生、PDF、SVG及模板/嵌套Composite/编辑合并：[中文OFD/PDF样例](samples/documents/binary-image-masks/README.md)。支持同尺寸黑白PNG蒙版与PNG/JPEG原图，不支持软蒙版或Substitution；原视觉失败保留。

[固定字位文字替换](docs/POSITION-PRESERVING-REPLACEMENT.md) 支持同scalar数的二维/定向正文文字，保留原X/Y/DeltaX/DeltaY及方向：[中文实测样例](samples/documents/positioned-replacement/README.md)。旧自动替换行为不变；不推断纵排、不重排、不当作脱敏。

当前新增：[显式书签命名空间合并](docs/BOOKMARK-MERGE.md)支持同名目录的成套文档合并，默认冲突拒绝保持；完整移植仍未完成。

当前新增：[显式活XML缓存及局部刷新](docs/LIVE-XML-CACHE.md)保持未变部件原字节，整批失败不部分写入草稿；不是完整Java容器或自动OFD修复。

多文档PDF可显式启用[书签命名空间](docs/PDF-SCOPED-NAVIGATION.md)，避免不同源文档同名书签冲突；默认拒绝和已有验收边界保持。最新状态以HANDOFF为准。
