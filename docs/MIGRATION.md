253接通不等计数的完整多源字符簇：Writer/Flow原子换行、原文一次及PDF搜索，支持有界多码到多/较少字形；等计数歧义和非名义定位仍拒绝。1811全套、23发布检查通过；独立5HB/19映射、77CLI/22PDF页/33同后端零差及双提取器原文一次核验通过。旧失败和未验边界保持。 [范围](OVERLAP-CLUSTER-TEXT.md) · [证据](verification/increment-253-overlap-cluster-text.json)

252补齐单个Unicode标量到2–256名义横向字形的Writer/Flow输出、原文查询和PDF可搜索性，原文只保留一次；252当时多字符重叠簇仍拒绝，253已支持不等计数子集；等计数歧义及非名义定位仍拒绝。6专项、8批量回归、1806全套、23发布检查通过；独立66CLI/20PDF页/30同后端零差与双提取器原文一次核对，旧簇23HB/42零差回归通过。旧严格失败及未验边界保持。 [范围](EXPANDED-SCALAR-TEXT.md) · [证据](verification/increment-252-expanded-scalar-text.json)

当前237：[表格简单整形](SHAPED-TABLES.md)接入实际连字/字距换行并完成独立控制；旧失败保持，以交接为准，非完整迁移。

251推进簇模型：字体GSUB2可返回共享UTF16原文簇，插入不递归，部分重组范围归并，完整重组保留源字符。251当时Writer/Flow尚拒绝最终多字形簇；该限制已由252单标量及253不等计数多源簇子集部分替代，等计数歧义和非名义定位仍拒绝；最终单字形重组贯通中文多页输出编辑。5专项、1800全套、23发布检查及独立23HB/FontTools(含非BMP)、8OFD对象、92CLI/28PDF页/42同后端零差通过。旧type2输入未改，旧严格失败保留。 [范围及核心后续](DECOMPOSITION-CLUSTERS.md) · [证据](verification/increment-251-decomposition-clusters.json)

250多行重复表头API支持0–16前导行，统一整行/正文跨行组/超高文字图文分片，保留原逻辑索引和旧字符串0/1入口字节；6专项、1795全套和23发布检查通过。独立FontTools/四页计划核对40文字行及108网格边界，74CLI/32PDF页/48同后端零差通过。表头RowSpan仍缺；250阶段的ccmp分解缺口已由251–253部分补齐，旧失败及未验边界保持。 [范围](MULTI-ROW-HEADERS.md) · [证据](verification/increment-250-multi-row-headers.json)

249显式简单整形新增有界ccmp前置阶段（GSUB1/4/extension7），保留原文簇并接入固定文字/段落/表格；4专项、1789全套及23发布检查通过。独立20HarfBuzz/FontTools字形度量、8OFD对象、87CLI/28PDF页/42同后端零差通过。249当时类型2分解尚拒绝，现已由251–253覆盖有界子集；附标/上下文/复杂整形仍拒绝，旧严格失败及未验范围保留。 [范围](CCMP-SHAPING.md) · [证据](verification/increment-249-ccmp-shaping.json)

248高层API/CLI创建与更新2–32段显式文字批注，独立位置、同样式，保留ID和透明页块；4专项、1785全套、23发布检查通过，独立60CLI/20PDF页/30同后端零差与FontTools字距核对通过。初始资源后缀分类探针错误已记录纠正；旧严格失败及未验边界不变。 [范围](TEXT-CODE-EDITING.md) · [证据](verification/increment-248-text-code-editing.json)

247补齐chunky GrayAlpha8 TIFF，明确非关联alpha，贯通中文OFD导入显示/PDF/SVG/旋转合并；4专项、1781全套和23发布检查通过。39libTIFF原始样本+独立公式一致，65CLI/8PDF页/12同后端零差；Pillow16异常+23直接RGBA严格差异保留，探针exit1。非完整TIFF、非全库视觉通过。 [范围](TIFF-GRAY-ALPHA.md) · [证据](verification/increment-247-gray-alpha-tiff.json)

246透明嵌套页块中的2–64笔路径批注，保留分支/空组/绘制顺序/隐藏笔画和全部ID，支持编辑转换合并。6专项、10旧分组、1777全套及23发布检查通过；独立75CLI/26PDF页/39同后端零差、8路径几何和99身份核对通过。仅透明组去除对照；244原6项默认失败、旧77PDF字节及其他旧失败未清除。 [能力与限制](GROUPED-PATH-ANNOTATIONS.md) · [证据](verification/increment-246-grouped-path-annotations.json)

245定位原生圆端帽/连接的14边采样相位差，新增显式四象限模式（CLI --round-strokes quadrants），13组原生零差；为保留137冻结画笔，默认6项失败不改。精确扫描逐轮廓缓冲保持原4MiB限制。7专项、1771全套及23发布检查通过；独立最小SVG4失败/2通过仅限定本机RSVG/Cairo，非全库视觉通过。 [原因和限制](ROUND-STROKE-PHASE.md) · [证据](verification/increment-245-round-stroke-phase.json)

244多路径批注：2–64条同框实色路径保留全部笔画、顺序和逐路径透明度/隐藏状态，支持读取/绘制/PDF/SVG及移动、裁剪、精确缩放旋转、复制合并；不含混合/分组多路径或高层自由手写API。1770全套、23发布检查通过；独立70CLI、26PDF页、8路径几何和39严格比较（33通过/6失败max2）；旧批注适配回归62CLI/22PDF页/33零差通过。颜色资源重分配的探针假设已纠正并保留原失败；旧参考解码/视觉/77 PDF字节失败和未验边界不变。 [范围](MULTI-PATH-ANNOTATIONS.md) · [证据](verification/increment-244-multi-path-annotations.json)

243显式沿阅读方向替换文字：保留基线/字形方向，支持变长Latin/Han及16种方向组合，字体宽度或字号生成新DeltaX/Y；不是竖排整形/自动换行/脱敏。6专项、1764全套、23发布检查通过；独立16Java/FontTools字距、47CLI、8PDF页与24同后端零差通过；旧保留字位回归53CLI/9PDF页/27零差通过。原窄框越界输入仍拒绝，初始探针模板计数和CTM假设修正记录保留；旧参考解码和77 PDF字节失败不变。 [当前交接](../HANDOFF.md) · [范围](READING-DIRECTION-REPLACEMENT.md)

242无符号Gray16 TIFF：完整16位线性强度转sRGB8，支持大小端/条带压缩/16位水平预测/方向/显式多页，贯通中文OFD导入显示、PDF/SVG和编辑合并；非16位无损转码，signed/float/RGB16/alpha/ICC仍拒绝。6专项、1758全套、23发布检查通过；44libTIFF样本及65536灰阶公式精确，76CLI/8PDF页/12同后端零差。Pillow8解码错误及36直接RGBA严格失败、Java22预测拒绝保留，参考探针exit1；旧RGBA回归77CLI/8PDF/12零差通过。旧77 PDF字节差异及其他旧失败不变。 [最新交接](../HANDOFF.md) · [范围](TIFF-GRAY16.md)

241多段定位文字批注：单个Watermark TextObject支持2..32个同样式显式TextCode，贯通分组、读取显示、PDF/SVG扁平化、移动裁剪旋转缩放复制合并；总4096 UTF16单位，旧高层AddText/UpdateText仍单段，非自动排版/复杂整形。6专项、1752全套、23发布检查通过；独立33CLI/6段FontTools/12PDF页/24同后端零差，旧批注纸幅回归62CLI/22PDF页/33零差通过。新发现Cairo678/max116、RSVG2/max1源于冗余软遮罩，本输入修复并保留原失败；旧77 PDF字节差异和其他旧失败不改。 [最新交接](../HANDOFF.md) · [范围](MULTI-CODE-TEXT-ANNOTATIONS.md)

240包目录子树删除：有界内存草稿可删除直接子目录及全部后代，显式空目录与推导目录均支持，保持同名前缀隔离、缓存冲突和原子拒绝；不是引用修复、磁盘删除或脱敏。6专项、1746全套、23发布检查通过；独立29CLI/12PDF页/16同后端零差，相关目录XML刷新23CLI/18PDF页/20零差重跑通过。旧239发现的77 PDF字节差异仍失败，不能称全部旧PDF/整体视觉通过。 [最新交接](../HANDOFF.md) · [范围](DRAFT-DIRECTORY-REMOVAL.md)

239补齐经典RGB8 TIFF非预乘alpha；最新支持范围和未验边界以[交接](../HANDOFF.md)为准，不由历史摘要推导整体等价。

当前238支持显式保留同尺寸二值PNG蒙版的单host图像替换；真实范围、旧失败及未验边界以[最新交接](../HANDOFF.md)为准，历史条目不代表当前全量能力。

此前236：[图文单元格跨页](SPLIT-CONTENT-TABLES.md)完成有界实现及独立规划核对；旧失败保持，以最新交接为准，非完整迁移。

此前235：[显式图片替代资源](IMAGE-SUBSTITUTION.md)已接入PDF/SVG/native及编辑合并；以交接为准，非完整移植。

此前234：[PNG内嵌ICC](PNG-ICC.md)支持有界RGB转换；LittleCMS10例原零差失败保留，以交接为准，非完整移植。

此前233：[单对象图片替换](OBJECT-IMAGE-REPLACEMENT.md)已完成有界实现和独立控制；以交接为准，不代表完整移植。

此前232：[超高文本表格行分段](SPLIT-TEXT-TABLES.md)已完成有界实现与独立控制；以最新交接为准，不代表完整移植。

此前231：[共享图片资源替换](IMAGE-RESOURCE-REPLACEMENT.md)已完成有界实现和独立控制；以最新交接为准，不代表完整移植。

此前230：[简单整形段落流](SHAPED-PARAGRAPHS.md)；范围与实际验证见[最新交接](../HANDOFF.md)，历史批次不代表完整度。

当前229：[按目录原子刷新XML缓存](DIRECTORY-XML-FLUSH.md)已完成有界实现与独立控制；完整移植仍未完成，以[最新交接](../HANDOFF.md)为准。以下旧批次条目为历史记录。

最新225：[GPOS单字形定位](GPOS-SINGLE-POSITION.md)，完整移植仍未完成，以交接入口为准。

最新228：[批注纸幅适配](ANNOTATION-PAGE-FIT.md)。现有注释与正文等比缩放，修复新冗余裁剪视觉差异；以[最新交接](../HANDOFF.md)为当前状态，以下旧批次摘要为历史记录。

最新227：[带内部链接的静态SVG导出](SVG-OBJECT-LINK-OMISSION.md)已接入独立显式选项；功能/30项同后端控制通过，旧失败保持，以最新交接为准。

此前226：[页面等比适配纸张](PAGE-FIT.md)已接入编辑API/CLI；严格视觉11通过/1保留失败，详见最新交接。

最新224：Canvas四向文字及字距，见[交接入口](../HANDOFF.md)和[实际范围](CANVAS-TEXT-DIRECTIONS.md)。历史统计不代表完整度。

# Current migration status

最新220：[异体字富文本与表格](RICH-VARIATIONS.md)补齐显式cmap14在样式化中文表单中的传递，默认与复杂整形拒绝边界保持。实际当前验收以交接入口为准。

最新219：[显式附件ID命名空间合并](ATTACHMENT-MERGE.md)支持相同ID的独立业务附件，保留默认严格拒绝。当前验收和剩余缺口以交接入口为准；旧批次统计不是当前完整度。

> 新会话以[交接入口](../HANDOFF.md)及[最新能力清单](handoff/STATUS.md)为先；本页后部保留历史快照，不能将旧统计当当前状态。

## Increment216: explicit Unicode variation sequences

[Bounded cmap14 lookup and explicit shaped text](UNICODE-VARIATIONS.md), preserving UTF16 clusters and original PDF text. SVG now accepts one validated glyph covering a complete TextCode without deltas, while multiple unpositioned glyphs still refuse. Fixed Java format14 is ignored: this is an explicit .NET/spec extension, not Java API parity or module completion. Linux1607/1607, FontTools/HarfBuzz8/8, realCLI50 and same-backend30zero pairs; prior failures/blocked cold SDK unchanged.

## Increment215: compressed palette BMP

共享解码补齐完整行 RLE4/RLE8 编码与原始索引段，贯通中文 OFD 显示、PDF/SVG、导入及编辑合并；跳位、缺行和未支持头部仍拒绝。保留既有失败和预算，见 [BMP-RLE.md](BMP-RLE.md)。

## Increment214: explicit legacy TrueType kerning

显式整形在无 GPOS 时支持有界水平 kern 字距，含连字后的叠加/覆盖。HarfBuzz10.2.0 的4项覆盖字距严格差异仍未通过，不代表完整整形或 Java API 等价；见 [LEGACY-KERN.md](LEGACY-KERN.md)。

## Increment213: TIFF scan orientation

共享 TIFF 解码补齐 Orientation1–8 的精确旋转/镜像归一化，贯通导入、原生/PDF/SVG、Canvas/Flow 与图像注释；5–8同步交换尺寸，按原预算提前计费。1593/0功能、131次CLI预期状态、72份Pillow/独立像素及30组页面零差控制通过；不扩展编码/ICC/多页或宣称ImageIO等价，旧视觉失败保持。见 [TIFF-ORIENTATION.md](TIFF-ORIENTATION.md)。

## Increment212: nonpainting source text conversion

PDF/SVG 接受 `Fill=false Stroke=false` 的既有源文字，画面不增加字形，PDF 保留可提取文字、SVG 保留源 Unicode 元数据。1588/0 功能、77 次 CLI 预期状态、16 张四方向空白页和30组同后端页面零差控制通过；非法输入仍拒绝。不是 OCR、脱敏或可选择 SVG 文字，不扩展注释/裁剪文字解析，旧视觉失败和平台未验保持。见 [UNPAINTED-TEXT.md](UNPAINTED-TEXT.md)。

## Increment211: palette TIFF document resources

共享解码补齐1/2/4/8位调色板TIFF、多条带及现有raw/PackBits/LZW/Deflate，贯通导入、显示、PDF/SVG与编辑合并。1584/0功能、121CLI预期状态及30组页面控制通过；Pillow44组零差，Java43组零差、1组139通道/max1仍失败，原probe exit1保留。16位色表采用高字节RGBA8策略，不代表完整色彩管理、TIFF或Java等价。见[TIFF-PALETTE.md](TIFF-PALETTE.md)。

## Increment210: declared-sRGB PNG input

共享解码接受显式sRGB及标准gAMA/cHRM配套块，补齐图片导入/显示/转换，并修复非法sRGB块静默忽略。1579/0功能、90CLI预期状态、20种独立元数据像素对及30组实际页面对照通过。仍不支持任意伽马/ICC/HDR或设备意图映射，旧视觉失败不改判。见[PNG-SRGB.md](PNG-SRGB.md)。

## Increment209: diagonal axial SVG extent clipping

SVG补齐已有Direct轴向渐变的本地斜轴Extend0/1/2转换，精确有理数半平面交集后单次binary64舍入，保留独立描边、Alpha及模板/Composite裁剪。见[SVG-DIAGONAL-EXTENTS.md](SVG-DIAGONAL-EXTENTS.md)。1573/0功能通过，30组独立精确几何通过；有限参考6组简单零差通过、10组中文组合仍1或4通道/max1失败。原16组超长参考失败与无产品控制证据保留。旧视觉失败、签名与平台未验边界保持，不代表全模块等价。

## Increment208: bounded SVG vector pattern fills

SVG补齐已有Object/Normal不透明多边形图案，按有界矢量单次Alpha展开，保留间距、仿射及模板/Composite裁剪。独审修复命令合计越界及病态逆矩阵漏格准入；修正新路线漏选几何裁剪造成的10组差异，原材料与零门槛保留。最终1569/0和15组独立名义几何全页对照通过；旧视觉失败不改判，CI Actions读取被拒仍未知。见[SVG-PATTERNS.md](SVG-PATTERNS.md)，不代表全模块或任意CTM像素等价。

## Increment207: static16-bit alpha PNG images

共享PNG解码补齐GrayAlpha16/RGBA16，普通/Adam7及5种字节滤波沿原预算，完整样本高字节缩减为straight RGBA8，保留隐藏RGB和默认原始PNG。完整功能1561/0；4份FFmpeg原始16位参考、8份旧无Alpha参考和30组全页Native/RSVG/Cairo控制通过。原JPEG17项严格像素失败及其他旧失败不改判；这不是完整16位输出、色彩管理、全ImageIO或模块等价。见[PNG16-ALPHA.md](PNG16-ALPHA.md)。

## Increment199: static Highlight annotation appearances

Core/Reader新增有界Highlight类型，复用严格单路径外观并保留原类型字面值、文档资源及独立Alpha；支持已测显示、显式PDF/SVG扁平化、分组移动和页面编辑合并。专项6/0、全套1501/0，21组同后端控制通过；不推断选中文字、特殊混合或交互式PDF高亮。旧失败和模块未完成状态保留，见[HIGHLIGHT-ANNOTATIONS.md](HIGHLIGHT-ANNOTATIONS.md)。

## Increment198: SVG radial inner holes

补齐Direct同心圆径向渐变正起始半径的Extend0/2 SVG转换，采用独立于描边的evenodd圆弧几何裁剪；旧circle/pad字节路线、原生/PDF算法与预算上限保持。仍不支持任意渐变或完整Batik等价，旧视觉失败不改判。见[SVG-RADIAL-HOLES.md](SVG-RADIAL-HOLES.md)。

## Increment197: Canvas quadratic/cubic curve clipping

Canvas捕获当前Q/B曲线的全部控制点和端点变换，保留曲线XML及替换/Save/Restore/预算语义，供已有Native/PDF/SVG后端使用。多边形轻量预览仍拒绝曲线，非共线控制点准入不证明非零面积；既有视觉失败和未验范围保留。见[CANVAS-CURVE-CLIPS.md](CANVAS-CURVE-CLIPS.md)。

## Increment196: PNG16 surface diagnosis and complete merged-page controls

保留195原6项Pillow12.3.0零差失败及exit1；两种整数模式穷举控制和无PNG色键控制证明默认表面转换不能充当当前高字节/全16位色键语义的参考，没有据此修改运行时代码。新增独立核验全部5页合并像素、页序和中文文字，20组同后端零差控制通过；专项7/0、全套1485/0、普通23检查通过。完整视觉验收仍未通过，见[PNG16.md](PNG16.md)。

## Increment195: bounded Gray16/RGB16 PNG input

共享解码器支持16位灰度/真彩及Adam7，原16位色键先比较再取高字节RGB8。连续16位Alpha仍拒绝；原raw/decoded数组上限和旧低位深路径保持。全套1485/0、专项7/0；8个FFmpeg原始16位参考和9组同后端控制通过，Pillow表面6项零差失败及probe exit1保留。见[PNG16.md](PNG16.md)，不宣称完整16位输出或全视觉通过。

## Increment194: explicit legacy Chinese ZIP names

新增GBK未标记文件名读取与受保护UTF8重包完整流程，EFS始终UTF8；中央/局部名称一致性、路径碰撞、7075拒绝和原载荷预算保留。真实中文模板/字体/图片/附件、Python独立ZIP、编辑页序合并与Native/Cairo控制通过；默认API/JSON保持。旧失败、签名和平台未验边界不变。见[LEGACY-ZIP-NAMES.md](LEGACY-ZIP-NAMES.md)。

## Increment193: explicit JPEG EXIF orientation import

Bounded singleIFD0 direction1..8 import is opt-in; non1 pixels are permuted into PNG, final dimensions drive placement. Default拒绝、原JPEG解码算术、no-op字节及旧API/JSON保持。双端序/资源预算/中文模板/editmerge及发布CLI已实测；Pillow严格gray9/max1、旧color3/max1和后置APP1尺寸失败保留，专门probe仍exit1。见[JPEG-EXIF-ORIENTATION.md](JPEG-EXIF-ORIENTATION.md)。未新增模块完整等价或全视觉验收声明。

Current inventory after bounded [explicit glyph batches](GLYPH-BATCHES.md):14 modules are0 Complete/9 Partial/5 Pending;570 main-source-file mappings are212 Partial/358 Pending/0 Complete. These are source mappings, not feature counts or a completion percentage. The selected global-offset mapping behavior promotes CGTransformMap from Pending to Partial; its raw lookup/duplicate semantics and full renderer parity remain different. Archive exposes23 bounded diagnostic IDs, not complete OFD-A. Entry file-set inspection always remains NOT_VERIFIED; the crypto module is not promoted. Earlier increment counts below are historical snapshots.

New-document [writer attachment generation](WRITER-ATTACHMENTS.md) extends existing Partial OFDDoc/Attachment behavior mappings without promoting another file or module. Actual bounded capabilities, errors and managed differences are documented; these counts are unchanged.

[Annotation edits retaining document context](ANNOTATION-CONTEXT.md) preserve supported existing bookmarks/outlines and passive attachment parts while changing supported notes. Mutable-part attachment aliases refuse; object links, opaque custom tags and signed/restricted bases remain outside this editor. This extends an existing Partial behavior mapping without changing the counts.

[Existing raster codecs in Canvas](CANVAS-RASTERS.md) close the PNG-only consumer gap for already-supported JPEG/BMP/static GIF/TIFF assets, using bounded decoding and exact PNG crop snapshots. Source encoding/metadata and complete codec/Java parity are not implied; existing mapping/module counts remain unchanged.

[Explicit SVG context omission](SVG-CONTEXT-OMISSION.md) allows page-appearance export of supported navigable/attached forms only with separate loss-consent options and omission-count metadata. Default refusal, signature/permission/link/custom-tag limits and current mapping/module counts stay unchanged; this does not complete document-context conversion or HTML display acceptance.

[Final page-count margin text](TOTAL-PAGE-TEXT.md) now supports `{pages}` after one body pagination pass using bounded Background templates. This extends the already Partial VPageHandler/OFDDoc adaptations without claiming complete callback/layout parity; inventory counts stay unchanged.

[Explicit glyph batches](GLYPH-BATCHES.md) add BMP equal-count CGTransform rendering and fixed-writer replacement/clear with embedded font validation, explicit positions, source Unicode preservation and template/Composite/edit/merge evidence. The subsequent [output-ordinal cluster-position fix](GLYPH-CLUSTER-POSITIONS.md) repairs a confirmed legacy count-changing-cluster display defect. General many-to-many shaping remains unfinished; all unrelated old visual gates remain unchanged. No mapping or module promotion for the position fix.

[Explicit font-width compatibility](TEXT-ADVANCE-MODES.md) adds `TextAdvanceMode.FontMetrics` / `--missing-deltax font` for supported embedded SFNT text in native/PDF/SVG. It selects pinned AWT's preceding-output-glyph hmtx/one-em behavior; existing model-zero Native/PDF defaults and the default SVG missing-deltas refusal stay unchanged. Actual Chinese source/control display, matrix/metric and editing/merge checks pass. Java1ulp and generated-DocID raw-byte false results remain separately recorded; neither complete shaping nor unique normative OFD interpretation is claimed. Inventory counts are unchanged.

[Current visual status](VISUAL-STATUS.md) records the exact original105 clip/glyph case passing on the current159 chain, with a byte-preserving Glyph Group ablation restoring its170/max187 Cairo failure. Existing isolation is effective in this case; no new production-runtime change or all-visual claim. Frozen old results remain unchanged and other current cases require their own evidence.

[Round-cap dotted strokes](ROUND-DOTS.md) repair native rejection of the bounded `Round + [0, positive gap]` pen, including shared stroked text/clip geometry, phase carry, CTM and overlap opacity. Final full suite1262/0 and23 ordinary published checks pass; the separate strict PDF visual probe still fails (Cairo first row180/max255, Splash four rows111/93/102/141 channels). PDF/SVG bytes remain unchanged. Other zero-dash modes and complete antialiasing-edge parity remain outside the native subset; no mapping/module promotion or full visual claim.

[Optional PDF source circles](PDF-SOURCE-DOTS.md) expand bounded unfilled polyline Round zero dashes, preserving source half-open placements and union opacity. On the unchanged161 selected-page case Cairo's180/max255 difference becomes0 in this explicit mode; Splash remains false (93/99/81/150 channels). Default literal-dash PDF bytes remain unchanged. Without curve flatness the whole original sample still refuses because page2 contains curved glyph strokes; no full visual claim, mapping promotion or threshold change.

[Glyph dots with explicit curve flatness](PDF-CURVE-DOTS.md) convert the complete unchanged two-page sample when the caller additionally selects bounded local-mm Q/B flattening. Glyph size/HScale/direction precede the millimetre pen; q/Q preserves independent stroke/fill color and alpha. Strict mode still refuses implicit curves and default bytes remain unchanged. Actual FontTools nominal-path pairs pass at tolerance0; old Splash gates remain false. No exact-arc-length, global-error, all-visual or module-completion claim.

[Padded axial SVG fills](SVG-AXIAL.md) now map the existing Direct RGB8 Extend=3 Path subset to local userSpaceOnUse gradients, preserving explicit knots, independent alpha/stroke, geometric clipping and scoped page composition. Unsupported extension/paint modes still refuse. Two source pages and a rotated merged page match independent raw-OFD/FontTools SVG controls at tolerance0; old mask-based draft failures and all unrelated visual failures remain recorded. No mapping or module promotion.

[Concentric radial SVG fills](SVG-RADIAL.md) add the existing Direct RGB8 Extend=3 circular Path subset, including a constant nonzero inner disk, to static SVG. Normalized thin/lossy knot intervals explicitly refuse; full object CTM, precise independent alpha/stroke and geometric clips are retained. Two source pages and a rotated merged page pass independent Fraction/raw-OFD/FontTools controls at tolerance0. Native/PDF algorithms and all inherited strict failures remain unchanged; no mapping/module promotion.

[Native point markers](POINT-MARKERS.md) now admit positive-width solid Round explicit open zero-L subpaths, including overlapping union opacity, affine frames and stroked Path clips. Body/clip arc-preconversion admission was independently reviewed and fixed; other degenerate forms refuse. Real native/PDF/SVG/Chinese editing flows work, while the ideal8x whole-buffer gate remains false at96 channels/max8. The tested55-edge-circle representation fully reproduces that sample; no default tolerance change or module/file promotion.

[Non-padded axial SVG fills](SVG-AXIAL-EXTENTS.md) add Direct local horizontal/vertical Extend=0/1/2, including omitted0, reversed axes, fill-only endpoint clipping and independent full stroke, across existing affine/template/vector/edit/merge frames. Local diagonal nonpad axes refuse. Logical/published workflows pass; three new strict buffers remain1/1/2channels/max1 false. Equivalent-enclosure controls only narrow the sample's representation dependence, not full visual parity. No module/file promotion.

[Page/template vector resources](PAGE-VECTOR-RESOURCES.md) add declaration-scoped Composite closure, local host styles, reader-owned scope identity and merged resource rebinding. Document vectors cannot capture page-only dependencies; cycles, shadowing and existing budgets remain strict. The pinned Java loader ignores PageRes, so this is not Java loading parity. Scoped Chinese native/PDF/SVG and editing flows are tested; old visual failures remain. No mapping/module promotion.

[Reusable axial parameters](AXIAL-PARAMETERS.md) add Direct RGB8 Path FillColor through DrawParam/Relative, layer and Composite inheritance, page scopes and merged stop-CS rebinding. Only selected axial consumers are added; legacy solid queries still refuse. Complex Fields XML copies are charged separately before raw/effective parsing, with unchanged wire return costs and upper limits. Chinese source/inline-control workflows pass; old strict visual gates remain inherited. No mapping/module promotion.

[Images under inherited fill](IMAGE-INHERITED-FILL.md) fix ImageObject misclassification under valid axial parameters. Selected inherited declarations/references still validate, while images retain intrinsic pixels/object Alpha and no fill shader. Basic-image output and unsupported Text/inline/radial/pattern boundaries remain. Selected source/basic-control equivalence passes; old strict visual gates remain inherited. No mapping/module promotion.

# Migration scope and roadmap

The current work establishes a .NET foundation for namespace-aware OFD XML, package I/O, document/page metadata, direct/template text extraction, scoped resources, ordered path/image snapshots and writing fixed-position text/path/RGB-image/template content. It does not establish complete parity with upstream 2.5.0. The full pinned source inventory is in [UPSTREAM.md](UPSTREAM.md).

## Historical foundation module snapshot (superseded by current inventory)

The table below is an older foundation snapshot; use [current module inventory](inventory/modules.json) and the current counts above. `Partial` describes a bounded foundation with substantial remaining work. `Pending` means the module's upstream behavior has not been ported and validated. No module is complete. Main and test counts are source-file counts, not feature or API percentages.

| Upstream module | Main Java | Test Java | Status | .NET adaptation and remaining work |
| --- | ---: | ---: | --- | --- |
| `ofdrw-core` | 174 | 87 | Partial | `Ofdrw.Core`: secure XML/namespace handling, value types and selected document/page/text/font-resource structures. Actions, remaining annotation types, complete attachment semantics, outlines, full composite/path/image semantics, colors/gradients, clipping, signatures, encryption, extensions, permissions and versions remain. Selected templates, path/image XML, affine mapping and resource descriptors are now adapted. |
| `ofdrw-pkg` | 14 | 15 | Partial | `Ofdrw.Packaging`: package paths, safe ZIP access and building. Upstream `VirtualContainer`, directory hierarchy, element cache, namespace rewriting and specialized directories remain. |
| `ofdrw-layout` | 76 | 38 | Partial | Actual managed single-column metric-based paragraph flow/pagination, images and bounded table ColumnSpan/RowSpan geometry with unsplit connected row groups/repeated headers now work (explicit .NET adapters; pinned upstream has no Table API). Unshaped Latin/Han subset, explicit overflow/Unicode/output budgets. Full rich typography, shaping, floats/multicolumn, full tables/canvas/events, full attachment/layout APIs and complete layout parity remain pending. |
| `ofdrw-font` | 23 | 1 | Partial | Managed SFNT horizontal metrics and cmap4/12 plus bounded6/13 and Unicode0/4 format10 compatibility now work, including bounded binary loading and measured embedding. Unhinted glyf/composites and CFF1 CID outlines, bounded ccmp(GSUB1/2/4/extension7), liga+kern shaping and real CJK assets now work. General shaping/locl/BiDi/marks, unrestricted discovery, general collection/Type1/variations and general subsetting remain. New parser is original from the OpenType specification; inherited Apache/iText provenance still matters for future copied-source ports. |
| `ofdrw-full` | 1 | 0 | Pending | This Java module contains `Keep.java` plus aggregate dependencies. Design a .NET convenience package only after constituent packages exist. Upstream aggregate does not directly include `crypto` or `archive`; do not equate it to all 14 modules. |
| `ofdrw-reader` | 27 | 12 | Partial | `Ofdrw.Reader`: initial metadata, resource locations and direct text extraction. Selected template area/order inheritance, resource catalogs/binaries and DrawParam Relative inheritance now work. Complete style cascade, clipping/region extraction, keywords/positions, seal documents, general annotations, codecs and rendering remain. |
| `ofdrw-sign` | 36 | 23 | Partial | Only bounded unauthenticated raw SHA256 reference comparison (increment80); NOT_VERIFIED is never a signature-validity verdict. Cryptographic validation/signing/containers/SES/CMS/trust/time/seals remain pending. |
| `ofdrw-gv` | 1 | 0 | Pending | `GlobalVar` reports 2.4.0 while root Maven version is 2.5.0. Define .NET assembly/package version policy explicitly; do not advertise Java global-version parity. |
| `ofdrw-gm` | 51 | 11 | Pending | Certificates, PEM/PKCS#12, SM2/SM3/SM4, ASN.1 and SES v1/v4/v5. Requires byte-level known-answer vectors and provider/version review. |
| `ofdrw-converter` | 86 | 51 | Partial | Native8x RGB tiled preview supports filled curves/arcs/text/HScale, PNG/JPEG and ApplicationBox. Original BCL PDF1.7 now exports searchable Type3 glyphs, strokes/arcs, filled/stroked Path/Text compound clips with Area pens, PNG/JPEG and selected RGB matrix/TRC JPEG ICC. General codecs, complex fonts/clips, binarySFNT embedding, full PDF import/export, HTML/SVG and general ICC/gradients remain pending. |
| `ofdrw-crypto` | 17 | 5 | Pending | Document encryption, decryption/protection, provider interfaces and cryptographic packaging. Separate these from ZIP encryption. |
| `ofdrw-tool` | 6 | 4 | Partial | Original strict append/ordered selection merge now rebinds scoped resources/templates/IDs/paths, deduplicates binaries and preserves page areas; signed inputs refuse. Strict unsigned page delete/move/reorder/duplicate/insert/contained crop and selected metadata now work. Selected90/180/270rotations and managed whole-source scene overlays now work with explicit source/target viewports. Full Java mixing/template semantics, arbitrary transforms, general annotations, complete object editing, remaining metadata and parity remain pending. |
| `ofdrw-graphics2d` | 7 | 4 | Pending | Java AWT `Graphics2D` recording semantics, transforms, curves, clipping, paint, strokes, compositing and text metrics need a platform-neutral .NET drawing model. |
| `ofdrw-archive` | 51 | 7 | Pending | Archival rule checking and conversion handlers, including fonts, color profiles, multimedia, layers, external resources, permissions, signatures and encryption. Rule coverage is distinct from formal conformance certification. |
| **Total** | **570** | **258** | **8 Partial / 6 Pending** | **165 Partial / 405 Pending / 0 Complete per-file mappings.** |

The [per-file JSON](inventory/java-main-files.json) and [CSV](inventory/java-main-files.csv) enumerate every main file, including repeated names in different Java packages. Initial .NET types may combine or split upstream concepts, so file counts are not a completion metric. Upstream tests are indexed for later adaptation; they have not all been translated or run by the inventory audit.

The current167 partial entries map selected core/package/reader, attachment, font, converter, tool and layout behaviors; exact class targets and remaining scope are in the generated inventory. Increment06 extended existing Partial mappings with actual bounded JPEG dependency adaptation, HScale and selected PDF page hints; no status is promoted to Complete. Increment07 adds three tool concepts with real merge/selection/context evidence; all modules remain incomplete. Exact targets, remaining scope and test evidence are in [migration-status.json](inventory/migration-status.json). [INCREMENT-05.md](INCREMENT-05.md) records searchable vector PDF, strokes/arcs/clips/images and actual independent parse/text/layout/render checks; none establishes full Java API or renderer parity.

## Foundation boundary

The initial `Ofdrw.Writer.FixedDocumentBuilder` emits selected fixed-position text, paths, RGB PNG images, templates and package metadata. Reading text does not prove visual fidelity, layout parity, embedded-font handling or support for every OFD text encoding. Resource binary loading and ordered graphics snapshots do not implement font decoding or a renderer. See [INCREMENT-02.md](INCREMENT-02.md) for exact new boundaries. Selected color/style/clip and font behavior now have executable coverage; complete geometry and text rendering remain pending. Unknown/unsupported content must remain explicitly unsupported; future features require working behavior, not methods that silently return empty results.

Model parsing requires the OFD namespace `http://www.ofdspec.org/2016`; unqualified or foreign-namespace roots are rejected rather than repaired. The foundation reader handles bounded classic single-disk ZIP archives. ZIP64 and multi-disk archives explicitly throw `NotSupportedException`. These restrictions differ from the broader upstream library and must remain visible to callers.

The first release should document the XML elements/attributes it reads and writes, reject unsafe ZIP/XML input, and provide stable errors for invalid packages. Security limits need tests for entry traversal, duplicate normalized entries, oversized/decompression-ratio input, malformed XML, entity expansion and references escaping package boundaries. Preserving arbitrary unsupported content during read-modify-write is a separate behavior to design and test.

## Phases and acceptance evidence

| Phase | Work and dependency order | Acceptance evidence before calling it complete |
| --- | --- | --- |
| 0: audited baseline and foundation | Pin source; retain license; index all modules/files/dependencies; implement Core → Packaging → Reader and bounded fixed-text Writer. | Reproducible inventory; documented source provenance; .NET build/tests; metadata/text reading from an attributed upstream fixture; independent Java-reader opening of generated output when available. A local .NET round trip alone does not prove Java interoperability. |
| 1: document model and package fidelity | Complete core basic types, resources, references, document/page hierarchy, templates, draw parameters, annotations and attachments; port package directory semantics and reader resource resolution. | Every migrated API linked to a per-file mapping; schema/semantic XML assertions; multi-document and nested-reference fixtures; round trips preserve supported data; deterministic error/ownership behavior. |
| 2: fonts and drawing | Approve a platform-neutral backend; implement font metrics/shaping, path/image objects, transforms, clipping, paint, transparency and display-list semantics. | Licensed fonts plus subset/CFF/TTC/Type1 vectors; glyph-position/metrics assertions; headless Linux and Windows tests; image-diff baselines with stated tolerance, DPI and font versions. Resolve Apache/iText copied-code provenance first. |
| 3: layout and converters | Build layout atop Phase 2; implement pagination/tables/canvas; add independent PDF, image, HTML and SVG adapters with explicit capability tables. | Golden page breaks and geometry; text extraction checks; image/PDF visual comparisons; clipped/rotated/transformed text, CJK and glyph substitutions; documented PDF backend license/redistribution decision. |
| 4: GM, signatures and encryption | Port ASN.1/SES/certificates, then sign/verify and document encryption/protection through a reviewed provider interface. | Public deterministic test keys; SM2/SM3/SM4 known-answer vectors; DER and signed-byte equality; upstream-generated signature verification in .NET and reverse verification; tamper/expiry/algorithm tests. No claims of regulatory or cryptographic certification from these tests. |
| 5: manipulation, archival checks and packaging | Implement merge/delete ID/resource rebasing, archival rule checking/conversion and aggregate package; release only supported functionality. | Merge/delete reference-integrity tests; explicit signature invalidation policy; rule-by-rule archival fixtures; compatibility matrix, transitive license notices, package smoke tests and independent review of completion claims. |

Phase 4 can progress alongside drawing once model/package semantics are stable. It still has its own acceptance evidence. A later upstream bug fix should be assessed against the immutable baseline, adapted with a regression fixture and recorded in the per-file status evidence.

## Concrete adaptation risks

| Area | Evidence in pinned source | Required .NET design decision |
| --- | --- | --- |
| XML/object model | dom4j/Jaxen fluent element wrappers and `ST_*` serialized value types | Use secure .NET XML parsing, preserve namespace and lexical formats, define invariant numeric/date formatting and element ordering. Do not assume `XElement` serialization is byte-identical where signatures are involved. |
| ZIP/package behavior | zip4j, Commons Compress and temporary virtual directories | BCL ZIP APIs need explicit package-relative reference normalization, archive limits and lifetime/stream ownership policy. ZIP metadata/encryption behavior is not automatically equivalent. |
| Fonts | FontBox 2.0.27 dependency; README says parser adapted from PDFBox 3.0.0; AWT font metrics; modified iText 7.1.13 parser source | Distinguish dependency version from copied-source origin. Support malformed/subset fonts deliberately, bound table reads, define fallback/shaping behavior, and acquire per-font embedding/distribution rights. |
| Graphics | AWT `Graphics2D`, Batik, affine transforms, paths, blends and clipping | Define units, matrix order, winding rules, stroke scaling, alpha/premultiplication, font metrics and image color conversion. Backend evaluation must include headless cross-platform execution and any native deployment/license requirements. |
| PDF | Separate PDFBox/iText exporters and PDFBox-based import, with direct mandatory iText converter dependencies | Keep adapters independently selectable; measure import/export feature coverage. Original BCL PDF1.7 exporter now provides the selected Type3/vector slice without third-party runtime packages. Binary font embedding, full parity/import and any future dependency graph still require implementation/review. |
| Cryptography | Bouncy Castle Java ASN.1/cert APIs, GM algorithms and SES versions | C# provider APIs and available algorithms differ. Define OIDs, encodings, SM2 user ID, signed byte boundaries, certificate validation and key handling; use provider-specific interoperability tests. No Java dependency version implies a matching .NET package version. |
| Manipulation/archival | ID/path rewriting, many archival checks and conversion handlers | Rebase all references and resources, preserve unsupported content when promised, and report signature invalidation and rule violations rather than silently claiming archival compliance. |

## Status update rule

Record a concrete upstream path, .NET target, supported subset, evidence path/test and remaining behavior in `inventory/migration-status.json` before promoting a file to `Partial`. Promote to `Complete` only after reviewed upstream public API and behavior coverage, including errors, serialization and relevant interoperability. Regenerate the inventories and update this module table if status counts change. Module and file statuses are deliberately separate.

Increment09 resolves the retained small-text native diagnostic without changing its original0.95/1px gates and adds real native filled endpoint arcs. Frozen original references, analytic rotated ellipses, fractional CFF/glyf phases and shared tile budget/seam regressions are in [INCREMENT-09.md](INCREMENT-09.md). All77 Partial mappings remain incomplete.

Increment11 adds reviewed bounded ParagraphRender/Span output mappings and real mixed-style measured flow, shared visible PDF glyph Forms and sparse-mask iteration. This remains78Partial/492Pending/0Complete. All original eight text gates including Cairo1x pass; the new wide styled Splash1x .943089 gate remains failed/exit1. INCREMENT-11.md distinguishes working functionality from visual acceptance. General unsigned editing/page operations and the pending signature/crypto/archive modules remain concrete next dependencies; no completion follows from layout demos.

Increment12 adapts the exact upstream OFDPageDeleter snapshot/removal/date concepts through OfdEditor, with deliberate strict1-based/atomic validation and additional managed page operations. Selected metadata/ModDate, new content+metadata identity and real CJK/template/image CLI workflows are verified; deletion/crop are not redaction. Visible PDF graphics now precede a page logical text queue, correcting a real inline copy newline bug without altering pixels. Wide rich Splash original gate remainsfalse; reproducible font-free coverage controls explain a contributor. Inventory79Partial/491Pending/0Complete; see [INCREMENT-12.md](INCREMENT-12.md).

Increment13 extends existing Partial tool mappings with actual quarter-turn/whole-scene composition, scoped resource/template flattening and coordinate/text/clip preservation. Main211, packaged23, new69composition, prior78editing and seven established regression gates pass in their stated subsets; original richwideSplashfalse remains. Source layering intentionally differs from Java globaltemplateunion; no new file/module Complete status. Signature/crypto/archive and remaining generalized APIs still require real implementations.

Increment14 adds real bounded original-host Text/Path/Image world affine edits and typed ID inspection, preserving transformed hard clip quadrilaterals, resource scopes and literal text; mixed/template editing needs a materialized snapshot. A demonstrated namespace output/allocation fanout is fixed without foreign aliasing. TTF pixel mismatch is exactly explained by legacy half-open sample ownership; four-phase proposal rejected with exactcounterexample, so defaultfailure and originalSplashfalse remain. Existing79Partial/491Pending/0Complete counts unchanged; full object/content/container/signature/archive parity is still pending.

Increment15 adapts CT_GraphicUnit direct-property precedence, CT_Color explicit RGB/default/palette and distinct alpha semantics, plus CT_Path/CT_Text color setters into bounded original-host appearance editing. This extends specific Partial behaviors; arbitrary text/annotation editing, paint/gradient/ICC/signature/API parity remain pending. See INCREMENT-15.md for field matrix and actual independent/runtime evidence.

Increment16 adapts the existing Partial TextCode content/explicit coordinates/DeltaX behavior into measured single-run replacement with conservative fit and immutable editor state. Java setContent alone does not remeasure; inherited/multiple/vertical codes, CGTransform, complex scripts and paragraph/annotation parity remain pending. See INCREMENT-16.md for precise input/field policy and actual output evidence.

Increment17 extends the existing Partial TextCode mapping to atomic exact-count multiple-code replacement, optional-axis/empty-anchor semantics, measured scalar spacing and preserved run/node order. Insertion/deletion/reflow, DeltaY, explicit glyph maps, complex scripts, annotations and Java converter parity remain pending. The precise contract and independent positioning evidence are in INCREMENT-17.md.


## Increment18

Increment18 adds the first separate annotation chain: index/PageID/FileLoc and one filled rectangle Path appearance, immutable metadata, strict document color scope, unsigned single-document add/update/move/remove, native display and explicit static PDF flatten. General annotation types/APIs remain pending; see INCREMENT-18.md for exact semantics and actual file evidence.


## Increment19

Increment19 carries supported separate rectangle annotations through merge/basic page edits and implements shared reader resource/strict-ID work budgets. IDs/default colors/metadata/page association retain precise scopes; composition with annotations still refuses. Existing Partial mappings are extended; no new Complete count. See INCREMENT-19.md.


## Increment20

Rectangle annotations now remain separate through quarter-turn/explicit tier overlay and original-host body text/affine/appearance editing. Exact source viewports, metadata, fresh IDs and staged limits are covered by real CJK files. General annotation appearances/signatures and all-module completion remain pending. Existing statuses are unchanged; see [INCREMENT-20.md](INCREMENT-20.md) for actual passing functions and retained visual failures.


## Increment21

Rendering reliability investigation only: no new Partial/Complete promotion and no accepted production renderer change. New no-font documents distinguish Cairo compositing quantization, native exact-boundary sample ownership and original Java origin/PathCTM behavior. All visual failure gates remain as documented in [INCREMENT-21.md](INCREMENT-21.md).

Increment24 audit corrects the stale87/483 report to89/481 at31329063, then adds four bounded attachment mappings to93Partial/477Pending/0Complete. Actual metadata/payload lifecycle and safe CLI export now work; PDF embedding and merge/page reconstruction with attachments still explicitly refuse. Package reads now verify actual ZIP CRC before returning bytes after an independent stale-CRC defect reproduction. See INCREMENT-24.md for exact API/wire behavior, dated evidence, remaining scope and source mapping rationale. No whole-module promotion.

Increment25 extends existing93Partial mappings with actual attachment-preserving merge/basic and composed page edits and opt-in PDF1.7 document embedding. Cross-document opaque-ID collision refuses; duplicate names/payloads and zero bytes survive, strictCRC/budget closure retained. PDF generated filenames are safe/unique, original metadata is separately serialized; metadata-only cannot be embedded. No source-file/module promoted;93Partial/477Pending/0Complete is cardinality only. See INCREMENT-25.md.

Increment26 adds eight bounded source bindings for inline Bookmarks/Outlines/Fit+explicitXYZ and direct/named Goto targets. Existing Reader/Document/Merger/Editor/PDF mappings gain actual page-scope/rotation/first-copy/deleted-target/clear behavior and a shared canonical document/nav budget repair. Counts101Partial/469Pending/0Complete; no complete API/module claim. General actions remain pending independently of the recognized CLICK wrapper. See INCREMENT-26.md.


Increment27 adds two Partial bindings for Actions/CT_Action with actual defaultBoundary object CLICK read/write and internaltarget semantics. EventType and CT_Region remain Pending; recognizing CLICK is not generalized event/region support. Existing page/graphic/reader/merge/edit/PDF bindings gain the tested bounded chain. Current103Partial/467Pending/0Complete across570files; no module completed. See INCREMENT-27.md.


Increment28 extends existing Partial action/template/reader/merge/PDF bindings with actual first-level reusable-template CLICK/defaultBoundary read/edit/instancing/page/PDF behavior. Eleven Java fallback assertions,373standalone tests and66published driver calls provide bounded evidence. Explicit Region remains Pending rather than inferring ambiguous CTM semantics. No mapping promoted:103Partial/467Pending/0Complete;7Partial/7Pending modules. Full-library pure .NET target remains unchanged; next dependencies include true Region geometry, broader action/annotation/document models and pending layout/font/edit/crypto/sign/archive modules. See INCREMENT-28.md.


Increment29 adds four real bounded Partial mappings for CT_Region/CT_Area/Line/Close, based on strict rectangular wire/closed-corner parsing, managed lifecycle, hit testing, shared-template merge/PDF and target rebinding.107Partial/463Pending/0Complete;7Partial/7Pending modules. Generic Region, owner-offset/CTM semantics, other commands and complete class/mutable APIs are still pending; tests are behavior evidence, not completion percentages. Full pure .NET goal unchanged. See INCREMENT-29.md.

Increment30: [bounded nonzero owner-local Region/identityCTM and pure world translation evidence, validation and remaining ambiguity](INCREMENT-30.md). No new dependencies/fonts or Complete mappings;107Partial/463Pending/0Complete. Action-specific/OFDGUI hit semantics and all historical visual failures remain unverified/failed. Next recommended core chain: bounded reusable composite vector resource expansion, not implemented in30.

Increment31: [document-scoped single-level composite vector read/write/render/PDF/merge/page chain, budgets, P2 fix and explicit renderer limits](INCREMENT-31.md). Existing MIT/OFL assets only, no new dependency.112Partial/458Pending/0Complete; five new bounded core mappings. Raw scene identity remains separate from placed renderable snapshots; actual clipping/style/resource restrictions and new Splash29>1 false gates remain explicit. Rejected hard-clip candidate is preserved, not shipped. Region/GUI/full API parity is not expanded.

## Increment33 coverage

CT_PageBlock and PageBlockType move Pending→Partial on real immutableordered APIs, writergeneration, explicitvalidation/budgets and hierarchy-preserving editor outputs. Old internal flattening/basicrender/merge already existed and is not counted as new. Current114Partial/456Pending/0Complete (570main sources;7Partial/7Pendingmodules). VectorContent/annotationAppearance nestedblocks and full mutableAPI/Layer dispatch/fullschema remainpending. Existingvisualfails stayfalse. See inventory source mappings and INCREMENT-33.md.


Increment81: [atomic exact TextCode maps for selected original-host pages](INCREMENT-81.md), with scoped embedded font measurements and preservation of unmatched XML spacing. One DocContentReplace mapping moves Pending to Partial, giving161Partial/409Pending/0Complete source-file mappings;14actual modules0Complete/8Partial/6Pending. Null/fallback/callback/complex glyph mapping and in-memory repeat semantics deliberately differ; not full upstream API equivalence.


Increment82: [bounded detached CustomTags XML read/edit and explicit PDF EmbeddedFile preservation](INCREMENT-82.md). Two core source mappings move toPartial, giving163Partial/407Pending/0Complete across570main files;14modules0Complete/8Partial/6Pending. Generic page edit/merge refuses opaque ID semantics; no XSD validation or PDF/UA/cryptographic claim.

Increment111 adds a bounded immutable ZIP directory view of the pinned
VirtualContainer read-only lookup context; that one source mapping becomes Partial.
Counts are204Partial/366Pending/0Complete main-source mappings,14actual modules
0Complete/9Partial/5Pending. This does not count completed features or establish
mutable/cache/flush/Java API parity; see [INCREMENT-111.md](INCREMENT-111.md).

Increment112 extends the existing bounded VirtualContainer Partial mapping with [mutable package drafts](INCREMENT-112.md): explicit directory creation, copied replacement/removal, detached XML snapshots and whole-package Flush. Mutable filesystem/cache identity, dirty-file flush and full API parity remain pending. No count promotion.


Increment153: [PNG grayscale tRNS causal diagnosis and explicit RGBA8 import](PNG-NORMALIZATION.md). Correct decoder unchanged; original five tool zero-difference failures retained. Explicit opt-in adapter, default source bytes/ID preserved; no mapping promotion. 14 modules0Complete/9Partial/5Pending;570main-source mappings0Complete/208Partial/362Pending, not feature completion.


Increment154: [explicit-frame positioned rich underlines](POSITIONED-UNDERLINES.md), exact separate wire translation/stroke enclosure and existing budgets; ordinary flow/default output retained. Unrepresentable multiline control remains Unsupported. No mapping promotion or full visual/API parity;14modules0Complete/9Partial/5Pending and570source mappings0Complete/208Partial/362Pending.

Increment172: [ordinary monochrome glyphs under validated COLR0/CPAL0 metadata](MONOCHROME-COLOR-METADATA.md). Per-GID base-record admission, cached bounded validation, actual color/component refusal; no color drawing, replacement, collection/tool-admission expansion or full font parity. Targeted7/0, full1335/0,23 published checks; two-page native/Cairo source/control zero at original tolerance0, not overall visual acceptance. Existing14modules0Complete/9Partial/5Pending and570main-source mappings0Complete/212Partial/358Pending remain; no mapping promotion.

Increment173: [reusable bounded radial Path fill parameters](RADIAL-PARAMETERS.md), whole-field Relative/layer/Composite inheritance, declaration/host stop closure and merge rebinding using existing local geometry/alpha and limits. Text/Image radial, gradient strokes, DP Pattern and general source radial semantics remain unsupported; original39/170 blanket refusals superseded by positive checks, historical failure retained. No renderer algorithm, tolerance or module promotion change.

Increment174: [SVG filled boundaryless Text clip Areas](SVG-TEXT-CLIPS.md) share positioned glyph definitions/budgets and use geometric whole Text ClipSets, including Composite viewports. Source/Area/conditional-owner transforms and union/intersection are independently checked. Pure Path sets/visible text keep prior bytes. Final1349/0+23published checks; raw-OFD/FontTools SVG two-page0, but Native2070/2152max63 and Cairo721/734max63 strict failures remain, probeexit1. Upstream AWT skips Text clips; no Java/fullvisual/API parity or mapping promotion.

Increment190 adds selected classic opaque RGB555/RGB565 and standard RGB888 BMP masks across existing raster consumers; see [scope and precision](BMP-BITFIELDS.md). No completion promotion or change to JPEG/other strict visual failures.

Increment191 brings existing bounded BMP/static GIF/TIFF codecs into Watermark image annotation reading/editing and display/export with shared failure-accounted work; see [scope](RASTER-ANNOTATIONS.md). Original strict failures remain; no module promotion.

Increment192 adds bounded ordinary solid polygon/polyline/Bezier Path annotation appearances while retaining the legacy rectangle API; [scope and exact-edit refusal boundaries](PATH-APPEARANCES.md). No completion promotion or visual-gate relaxation.

Increment192 strict rotated controls remain false: Cairo4/max1 and headlessSVG200/max1, tolerance0 unchanged; functional tests do not establish full visual acceptance. Environment resume preserved records, outer probe exit remains unknown and uncertain working roots are retained.

Increment200 adds bounded Unicode cmap10 compatibility to the existing font/consumer flows; [scope and independent mapping/render controls](UNICODE-CMAP10.md). No status promotion or completion percentage; 14 modules remain0Complete/9Partial/5Pending and570 main-file mappings0Complete/212Partial/358Pending.

[Document binary ImageMask](DOCUMENT-IMAGE-MASKS.md) connects body/template/nested vector references to native/PDF/SVG and typed merge, with explicit writer reference generation. PNG/JPEG source plus exact same-size opaque bilevel PNG only; no general mask/Substitution or Java renderer parity. Existing module/source mapping status is unchanged.

[Position-preserving text replacement](POSITION-PRESERVING-REPLACEMENT.md) adds explicit fixed-field editing for original two-axis/directed TextCodes with equal scalar counts, leaving spacing and old automatic APIs intact. New outline/viewport/work admission and pending-edit rejection are tested; no vertical shaping/full module claim or mapping-status promotion.

Increment217: [opt-in Unicode variation paragraph flow](VARIATION-FLOW.md) measures declared variants, preserves indivisible source clusters and uses existing wrapping/alignment/pagination. Plain Latin/Han only; no GSUB/GPOS/kern/rich/table equivalence. Fixed Java TxtGlyph is char-based; explicit .NET extension, no module/file promotion. Independent FontTools and real published native/PDF/SVG/editmerge controls passed; older visual failures remain.

Increment218: [complete bounded TIFF scan-page import](MULTIPAGE-TIFF.md), opt-in next-IFD traversal, cycle/global-range and aggregate budgets, existing codecs/orientation and real OFD/PDF/editmerge controls. Pinned Java ImageConverter remains oneimage-per-call; explicit .NET extension, no module/file promotion or full TIFF/visual claim.

当前新增：[显式书签命名空间合并](BOOKMARK-MERGE.md)支持同名目录的成套文档合并，默认冲突拒绝保持；完整移植仍未完成。

当前新增：[显式活XML缓存及局部刷新](LIVE-XML-CACHE.md)保持未变部件原字节，整批失败不部分写入草稿；不是完整Java容器或自动OFD修复。

多文档PDF可显式启用[书签命名空间](PDF-SCOPED-NAVIGATION.md)，避免不同源文档同名书签冲突；默认拒绝和已有验收边界保持。最新状态以HANDOFF为准。
