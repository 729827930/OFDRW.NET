# OFDRW.NET 项目交接入口

275提交`69815e68b074ecca9d97c1081bfa13438413cec9`；集合字体face提取与子集写回：TTC/OTC先`SfntFontCollection.ExtractFace(FaceIndex)`得到独立sfnt再TrueType子集（保留ID或--compact-glyphs），包内替换为独立子集字体，其余部件字节不变；缺失face/CFF集合/越界/损坏/超限拒绝。新增自有单面TTC fixture与collection样例；8+8专项、全套1904、publish 27文件两构建一致、独立acceptance（TTC880→772/glyph3、CLI输出一致、文本/240×160 PNG一致）与常规acceptance 23项通过。 [范围](docs/FONT-SUBSET-PACKAGE.md) · [证据](docs/verification/increment-275-font-subset-collection.json) · [追加记录](docs/verification/increment-275-completion.json)
274提交`d0b6438d6e8b40326a0b8ce5715c802ad05cd952`；TrueType复合字形闭包子集：保留复合字形时递归保留全部组件（深度≤8、组件≤100000，循环/越界拒绝）；重编号时改写组件glyphIndex为新ID并保留flags/变换字节，非重编号保持原ID，未引用复合字形仍可清空；新增自有合成fixture与composite包样例。专项8+7、全套1903、publish 27文件两构建一致、独立acceptance（复合字体680字节/glyph3、组件改写为紧凑base字形、文本/240×160 PNG一致、CLI输出与样例一致）与常规acceptance 23项通过。 [范围](docs/FONT-SUBSET-PACKAGE.md) · [证据](docs/verification/increment-274-font-subset-composite.json) · [追加记录](docs/verification/increment-274-completion.json)
273提交`fd1daaf1b929467b79ed91af25470c8a71dc1d21`；TrueType完整子集第一阶段（glyph重编号，opt-in）：`RenumberGlyphs`把glyph0+used紧凑到新ID，重写glyf/loca（long）、hmtx/hhea.numberOfHMetrics、maxp.numGlyphs、cmap format4/12（映射新ID）、post v3、head indexToLocFormat与校验和；保留复合字形/其他cmap格式/损坏/裁空映射拒绝；CLI`--compact-glyphs`默认关闭，包重写仍只替换字体载荷。专项7+6、全套1901、publish 27文件两构建一致、独立acceptance（compact字体1188→1108、glyphCount12→3、A/V映射新ID1/2、CLI输出与样例一致、文本/PNG不变）与常规acceptance 23项通过。 [范围](docs/FONT-SUBSET-PACKAGE.md) · [证据](docs/verification/increment-273-font-subset-compact.json) · [追加记录](docs/verification/increment-273-completion.json)
272提交`7f1186a23d0e5450f7491373ab9e9a83f6eb4259`；TrueType子集cmap裁剪（显式opt-in，保留glyph ID）：`TtfSubsetter.Subset(...,options:new(PruneCmap:true))`删除映射到已清空字形的编码、保留used映射/glyph ID，重建format4/12子表与cmap编码记录偏移；format14等不支持格式/损坏/裁空子表显式拒绝；经`OfdFontSubsetLimits.TtfOptions`与CLI`subset-fonts --prune-cmap`接入，默认关闭保持旧字节；包重写仍只替换字体载荷。专项6+5、全套1899、publish 27文件两构建一致、独立acceptance（pruned字体1364→1188、cmap 12→3、used A/V映射不变、CLI输出与样例一致、文本/PNG不变、PDF/覆盖拒绝/源不变）与常规acceptance 23项通过。 [范围](docs/FONT-SUBSET-PACKAGE.md) · [证据](docs/verification/increment-272-font-subset-cmap.json) · [追加记录](docs/verification/increment-272-completion.json)
271提交`52ada7304cd2ac140aade2b63f98b92e4283bb77`；字体子集写回OFD包（仅字体载荷替换）：新增`OfdFontSubsetter.Build`与CLI`subset-fonts`，仅替换被页面/模板/Composite/注解文本引用的TrueType FontFile载荷，其余部件逐字节不变；新包重开核对文档/页数，未变小项跳过，源/目标不覆盖保护；CFF/集合/保留复合字形/坏字体/超限拒绝且无部分输出。4专项、全套1897、publish 27文件两构建一致、独立`acceptance_font_subset_package.py`（仅字体部件变化、FontTools glyph顺序/cmap/hmtx、空轮廓、CLI export-text一致、240×160 PNG像素一致、PDF有效、subset-fonts与样例一致、覆盖拒绝、源不变）与常规acceptance 23项通过；font-subset-package样例入库。 [范围](docs/FONT-SUBSET-PACKAGE.md) · [证据](docs/verification/increment-271-font-subset-package.json) · [追加记录](docs/verification/increment-271-completion.json)
270提交`4d56e4027f09aab8022d32d25e122bfd1142a71e`；TrueType保留glyph ID的字体子集写入首版（真实字体字节，未写OFD包）：`TtfSubsetter.Subset`复制除glyf/loca外表、未用字形空轮廓、保留字形逐字节、glyph顺序/cmap/hmtx不变，重写loca/glyf与sfnt目录校验和/head.checkSumAdjustment；CFF/OTTO、TTC/OTC、截断/越界/保留复合字形显式拒绝；不重编号/不裁剪cmap/hmtx、非PDF-A/OFD-A。5专项、全套1893、publish 27文件两构建一致、独立`acceptance_ttf_subset.py`（sfnt逐表+整字体校验和、FontTools glyphCount/cmap/hmtx/used轮廓一致、未用空轮廓、1568→1364）与常规acceptance 23项通过；样例ttf-subset入库。 [范围](docs/FONT-SUBSET-WRITING.md) · [证据](docs/verification/increment-270-ttf-subset.json) · [追加记录](docs/verification/increment-270-completion.json)
269提交`74115e633f95970bc108496a133fc6844e44fb0c`；字体子集只读报告扩展至Composite展开与注解外观文本（仍不写字体）：新增Page/Template/Composite/Annotation TextObject计数与Composite/Annotation实例计数，按嵌入字体数据路径/face去重，恒ReadOnly=true、SubsetWritingSupported=false；不写/不改字体、不裁剪、不读系统字体/网络、不输出文本；缺失字体/坏字体/超限拒绝。6专项、全套1888、publish 27文件两构建一致、独立`acceptance_font_subset_report.py`扩展（全XML 4 TextObject/8标量、类别1/1/1/1、FontTools 757/757、CLI计数、无文本泄露、broken退出1）与常规acceptance 23项通过；extended样例入库。 [范围](docs/FONT-SUBSET-REPORT.md) · [证据](docs/verification/increment-269-font-subset-extended.json) · [追加记录](docs/verification/increment-269-completion.json)
268提交`1977149c401ab9c4c13622d752dd7a217ff6a389`；字体子集化只读使用报告（不写字体）：新增`OfdReader.ReadFontSubsetReport`与CLI`inspect-font-subset`，对页面+首层模板TextObject按解析后嵌入字体数据路径/face聚合glyphCount、去重usedGlyphCount（cmap+显式CGTransform）、去重usedUnicodeScalars、missingGlyphScalars、IsCff/CanEmbedOutlines/显式变换标志；恒ReadOnly=true、SubsetWritingSupported=false；不写/不改字体、不裁剪表、不读系统字体/网络；缺失字体/坏字体/超限拒绝；注解/Composite/PDF文本不在范围。5专项、全套1887、publish 27文件两构建一致、独立`acceptance_font_subset_report.py`（XML标量+FontTools 757/757/12核对+CLI计数/无文本泄露+broken退出1）与常规acceptance 23项通过；样例入库。 [范围](docs/FONT-SUBSET-REPORT.md) · [证据](docs/verification/increment-268-font-subset-report.json) · [追加记录](docs/verification/increment-268-completion.json)
267提交`457fa7df2229a07d72814c8d9f962e7642b27e6f`；全新克隆冷启动验收（验证轮，不新增API）：从origin/main浅克隆`027105f`到空目录，仅用跟踪`scripts/dev-env.ps1`与克隆内CLI Home/测试资产；冷构建0警告0错误10.01s、全套1882/1882、publish 27文件、平台矩阵58/58（29命令×2、19输入OFD、25输出/次）、常规acceptance 23项通过，文档输出与提交参考逐字节一致。发现并记录：克隆内官方SDK下载超时（回退既有隔离SDK10.0.403）与跨目录发布二进制非位级一致（27文件中23个DLL/PDB/exe不同、Licenses一致），后者列入BACKLOG N1待调查，未解决前不宣称跨目录二进制复现。模块/源码状态不变（0/9/5、0/212/358）。 [范围](docs/FRESH-CLONE.md) · [证据](docs/verification/increment-267-fresh-clone.json) · [追加记录](docs/verification/increment-267-completion.json)
266提交`ce0feb9db3c78612118c4cc0e158b8387d0911df`；平台与互操作验收矩阵（验证轮，不新增API）：Windows隔离SDK10.0.403+空PATH发布产物，在独立HOME/TMP/DOTNET_CLI_HOME下两次运行29条命令×2，覆盖URI动作/Stamp/Extensions-Versions/表头RowSpan/多源簇区域/非Goto动作/多源簇文本/多行表头/OFD-A引用闭包/签名链诊断/摘要链（含多文档）；25输出/次逐字节与提交参考一致且两跑一致，19输入OFD独立ZIP CRC/XML校验，PDF/SVG/HTML/JSON形状与拒绝退出码核对；全套1882/1882、常规acceptance 23项通过。矩阵通过不代表任意文档/平台通过；Windows-only、Linux渲染器/GUI/PDF-UA/完整验签仍NOT_VERIFIED，模块/源码状态不变（0/9/5、0/212/358）。 [范围](docs/ACCEPTANCE-MATRIX.md) · [证据](docs/verification/increment-266-acceptance-matrix.json) · [追加记录](docs/verification/increment-266-completion.json)
265提交`b07587d3816b0717b2ff3aae8ef86111ddcdeb4d`；签名声明引用摘要比较支持多文档作用域：按一基文档号选择多DocBody包中的签名索引（越界/所选无签名显式拒绝）；多文档时对其他文档签名元数据做有界跨文档别名检查（共享索引/描述/SignedValue或损坏声明均拒绝），逐文档Relative链与逐签名摘要比较不变；状态恒NOT_VERIFIED/UNAUTHENTICATED、不读SignedValue/证书私钥、不修复。5专项、全套1882、publish 27文件两构建一致、独立`acceptance_signature_digest_chains.py`扩展（两DocBody独立索引、Python SHA256、CLI按文档选择、alias/越界退出1、committed multi-report）与常规acceptance 23项通过；样例入库。 [范围](docs/SIGNATURE-DIGEST-CHAINS.md) · [证据](docs/verification/increment-265-signature-multi-document.json) · [追加记录](docs/verification/increment-265-completion.json)
264提交`657d0f37270c5e88801d1b0e6cf48de23ae71c67`；签名声明引用摘要比较支持已解析Relative链（仍不验签）：先验证Relative图（缺失/自引用/环/超深在读取摘要字节前拒绝），再逐签名比较References（显式SHA256/SHA-256/SM3、32字节、规范绝对FileRef；不读SignedValue/证书私钥）；结果带ChainDepth/Relative，报告带SignatureCount/Roots/MaxChainDepth，状态恒NOT_VERIFIED/UNAUTHENTICATED；不匹配仍AllListedDigestsMatch=false（CLI exit2），不修复。6专项、全套1877、publish 27文件两构建一致、独立`acceptance_signature_digest_chains.py`（Python SHA256重算、CLI链深、mismatch exit2、broken退出1、无证书部件/无有效性声明）与常规acceptance 23项通过；样例入库。 [范围](docs/SIGNATURE-DIGEST-CHAINS.md) · [证据](docs/verification/increment-264-signature-digest-chains.json) · [追加记录](docs/verification/increment-264-completion.json)
263提交`8dceda73b6e7a31a349a180c39ad9689cdac22e1`；签名SignedInfo未解释子树只读结构摘要：`OfdSignatureDescription.ExtraSummaries`对`Seal`/`StampAnnot`/`Parameters`/`Provider.ExtendData`记录名称/命名空间/深度/属性数/文本字符数（单字段≤256节点、深度≤8、属性≤64、文本≤4096、序列化≤16Ki，合计≤512节点）；不输出文本值/URL/外部目标、不解释、不访问；注释/PI/超限拒绝；摘要进入`SignatureChainNode`与CLI`inspect-signature-chains`/`inspect-signatures`，状态仍`NOT_VERIFIED`；既有签名行为不变。5专项、全套1871、publish 27文件两构建一致、独立`acceptance_signature_diagnostics.py`与常规acceptance 23项通过；样例入库。 [范围](docs/SIGNATURE-DIAGNOSTICS.md) · [证据](docs/verification/increment-263-signature-extra-summaries.json) · [追加记录](docs/verification/increment-263-completion.json)
262提交`3273a22eccabfabe24484bbacf9e4dfe127de82a`；OFD签名索引只读结构诊断：`ReadSignatureDiagnostics`/`SignatureChainReport`解析声明索引与`Relative`链（深度/根/顺序），对未声明方法/日期/CheckMethod、不可解析日期、声明0字节SignedValue、未解释SignedInfo字段给出有界只读诊断；缺失/自引用/环/超深Relative显式拒绝；状态恒`NOT_VERIFIED`，不打开SignedValue内容、不算摘要、不验签/证书/时间戳/信任、不联网、不修改。新CLI`inspect-signature-chains`；`inspect-signatures`与摘要比较不变。6专项、全套1866、publish 27文件两构建一致、独立`acceptance_signature_diagnostics.py`与常规acceptance 23项通过；样例入库。 [范围](docs/SIGNATURE-DIAGNOSTICS.md) · [证据](docs/verification/increment-262-signature-diagnostics.json) · [追加记录](docs/verification/increment-262-completion.json)
261提交`bf64b24b10b1b0753d32601ea15a86e7db2d6e92`；Document Extensions/Versions有界只读约定：新增`OfdExtensions`/`OfdDocument.Extensions`/`OfdReader.GetDocumentExtensions`，被动扩展根只保留XML infoset（元素≤256/属性≤1024/深度≤16/文本≤64Ki/单根序列化≤256Ki；注释/PI/非空白文本/容器属性/空/重复拒绝），不执行/联网/解释；`Version`限定1..16 ASCII数字与点无空段、`DocType`1..32可打印ASCII。PDF/SVG/HTML静态转换新增`OmitDocumentExtensions`显式同意（CLI`--omit-document-extensions`），缺省拒绝不静默丢弃；文档重写型编辑/合并继续拒绝。6专项、全套1860、publish 27文件两构建一致、独立`acceptance_extensions_versions.py`与常规acceptance 23项通过；样例入库。 [范围](docs/EXTENSIONS-VERSIONS.md) · [证据](docs/verification/increment-261-extensions-versions.json) · [追加记录](docs/verification/increment-261-completion.json)
260提交`c7db7cfd094f6f70df19e92b819d09b0db0a1a87`；OFD-A预检新增第24条有界规则`REFERENCE_CLOSURE`：从`OFD.xml`默认DocRoot做XML部件引用闭包/深度检查（Document指针、Pages/TemplatePage、Page/Template/PageRes、Res的FontFile/MediaFile/ICC载荷、注解外观、附件载荷）；悬空/重复页或模板ID/未声明模板/注解页ID不匹配=ERROR，不可达XML=WARN；`MaxReferenceDepth`默认16（1..64）；不打开载荷、不解析内联内容/资源ID、不修复、不签名。7专项、全套1854、publish 27文件两构建一致、独立`acceptance_reference_closure.py`（clean/broken/orphan、退出码2/0、24规则）与常规acceptance 23项通过；样例入库。 [范围](docs/REFERENCE-CLOSURE.md) · [证据](docs/verification/increment-260-reference-closure.json) · [追加记录](docs/verification/increment-260-completion.json)
259提交`6b45ce7048775c80b0f9b45a314d51b8a389020c`；253多源字符簇的区域命中保守子集：`GetPageTextClustersInRegion`/`TextClusterRegionHit`只对完整不等计数多源簇按源基线原点半开矩形整簇返回一次（Text/Utf16Length/SourceScalarCount/GlyphCount），不返回逐字符坐标、不用输出字形间距冒充源坐标；模板/复合需显式include；等计数歧义、非水平、缺显式X/Y、非整簇/超长源继续拒绝。6专项、全套1847、publish 27文件两构建一致、独立`acceptance_cluster_regions.py`与常规acceptance 23项通过；样例入库。 [范围](docs/CLUSTER-REGIONS.md) · [证据](docs/verification/increment-259-cluster-regions.json) · [追加记录](docs/verification/increment-259-completion.json)
258提交`b8c91be87782e8c882f843da6222562b04cf349c`；多行重复表头支持表头带内 RowSpan：前导表头单元格纵向合并不跨入正文行，合并表头组每页只绘制一次、背景覆盖整组高，正文从表头后继续；表头可结合 ColumnSpan/富文本/Content/图片/垂直对齐/MinimumHeight，跨入正文、split 模式 RowSpan、表头组超高明确拒绝；正文 RowSpan 与既有非跨行输出不变。7专项、全套1841、publish 27文件两构建一致、独立`acceptance_header_rowspan.py`（6页全部重复合并表头、PDF/SVG重生成、Pillow）与常规acceptance 23项通过；样例入库。1项旧表头RowSpan拒绝探针改为跨入正文仍拒绝并保留原记录。 [范围](docs/HEADER-ROWSPAN.md) · [证据](docs/verification/increment-258-header-rowspan.json) · [追加记录](docs/verification/increment-258-completion.json)
257提交`cd2f7aee9fa7964f70aaad3da970e3375f1b5584`；非Goto/URI动作只读容错：GotoA/Sound/Movie/页面PO/DO、非CLICK自动事件与未知动作不再阻断页面加载；`OfdPage.UnsupportedActions`/`OfdReader.GetPageUnsupportedActions`/`UnsupportedActionUsage`记录页面+首层模板实例；不执行/不联网/不导航，PDF不输出、静态SVG容忍无锚点，合并/页面组合/链接编辑明确拒绝，CLI `inspect-links`报告。5专项、全套1834、publish 27文件两构建一致、独立`acceptance_unsupported_actions.py`与常规acceptance 23项通过；样例入库。5项旧Event=PO拒绝探针改为缺Event仍拒绝并保留原记录。 [范围](docs/UNSUPPORTED-ACTIONS.md) · [证据](docs/verification/increment-257-unsupported-actions.json) · [追加记录](docs/verification/increment-257-completion.json)

256提交`1e3f081fa16e582f1190a5dc96fa44f8e6021c55`；补齐直接宿主对象`CLICK` `URI`外部链接：只读校验（http/https/mailto/相对引用、Base限http/https；拒绝javascript/data/file/控制字符/协议相对/组合自动多动作与GotoA/Sound/Movie/PO/DO）、Reader `GetPageExternalLinks`/`ExternalObjectLinkUsage`、PDF `/A /S /URI /URI (..) /Base (..)`链接（无Dest）、SVG仍须显式`--omit-object-links`静态省略、模板/旋转/复制/裁剪/合并保留；页面不再因URI动作整体抛错。7专项、全套1829、publish 27文件两构建一致、独立`acceptance_uri_actions.py`与常规acceptance 23项通过；样例入库。不执行/不联网，交互SVG/HTML与PDF阅读器互操作仍NOT_VERIFIED。 [范围](docs/URI-ACTIONS.md) · [证据](docs/verification/increment-256-uri-actions.json) · [追加记录](docs/verification/increment-256-completion.json)

255提交`6d84d5c1c5f88b8ab0d89d98d2e326f54df01b0b`；补齐上游`AnnotType`的Stamp静态外观（分组PageBlock或单个直叶子接入既有Path/Text/Image外观管线），渲染/PDF/SVG/HTML flatten/编辑移动旋转复制合并保留`Type=Stamp`与外观身份；`Annot.Subtype`/`Parameters`有界保留（不解释）。7专项、全套1822、publish 27文件两构建一致、独立`acceptance_stamp_annotations.py`与常规acceptance 23项通过；样例入库。三项旧拒绝探针按新契约改为Link/空Subtype并保留原记录。 [范围](docs/STAMP-ANNOTATIONS.md) · [证据](docs/verification/increment-255-stamp-annotations.json)

255补齐上游注释类型缺口：Stamp静态外观读/显示/显式flatten/编辑合并；Subtype/Parameters有界保留。Link、混合外观、AddStamp与电子签章/验签仍未支持，真实带签章文档仍受签名输入整体拒绝限制。macOS/HTML/GUI/PDF-UA/厂商互操作/远端CI与旧冻结失败保持。 [范围](docs/STAMP-ANNOTATIONS.md) · [证据](docs/verification/increment-255-stamp-annotations.json) · [追加记录](docs/verification/increment-255-completion.json)

254提交`ee0ebaf26bd82612b2d9407a94fed0ecd22b947a`；Windows x64 冷启动：Release 0警告0错误、全套1815/1815、27发布文件两次非增量publish逐字节一致、空PATH发布CLI及`scripts/acceptance.py` 23项通过；首轮1811/6项平台字节失败记录保留。生成OFD/PDF/SVG/PNG/BMP/JPEG与提交Linux参考逐字节一致（重生成确定输入322/328；6份仅随机DocID）；Windows程序集/PDB/apphost/deps不作跨平台一致声明。 [Windows冷启动](docs/handoff/windows-cold-start.json) · [范围与证据](docs/verification/increment-254-windows-portability.json) · [追加记录](docs/verification/increment-254-completion.json)

254把生成文档序列化改为宿主无关：PDF内容流与SVG序列化固定LF；ZIP中央目录固定提交参考的Unix元数据（`0x0314`、文件`0x81A40000`、目录`0x41ED0000`）；`.gitattributes` 把样例SVG与Font许可证保留为字节引用。4项新测试、Windows full suite、publish、CLI与pinned FontTools/Pillow验收通过；macOS/GUI/HTML显示/PDF-UA/厂商互操作/远端CI仍NOT_VERIFIED，旧失败与阈值未改。 [范围](docs/verification/increment-254-windows-portability.json)

253验证提交`d074e5b3106c26f7d3a097acea7ae97798ba92ac`；27发布文件同提交/SDK10.0.403/Linux字节复现、35本轮Git文件回读、8份新旧PDF一致，旧77PDF仍失败。8个本轮关闭临时目录守卫回收54,706,176 B，仅/tmp实测释放，持久删除0；纠正8份交接/清单中的过时整形限制，冻结证据不改。 [追加记录](docs/verification/increment-253-completion.json)。

253接通不等计数的完整多源字符簇：Writer/Flow原子换行、原文一次及PDF搜索，支持有界多码到多/较少字形；等计数歧义和非名义定位仍拒绝。1811全套、23发布检查通过；独立5HB/19映射、77CLI/22PDF页/33同后端零差及双提取器原文一次核验通过。旧失败和未验边界保持。 [范围](docs/OVERLAP-CLUSTER-TEXT.md) · [证据](docs/verification/increment-253-overlap-cluster-text.json)

252产品提交`f56c9a5a9d9e4fef1f89b72a3e04a5e39972533b`；27发布文件同提交/SDK10.0.403/Linux字节复现，37Git文件回读及6份新旧PDF一致；旧77PDF仍字节失败。8个本轮关闭目录守卫回收94,949,376 B，仅/tmp实测释放，持久删除0。 [追加记录](docs/verification/increment-252-completion.json)。

252补齐单个Unicode标量到2–256名义横向字形的Writer/Flow输出、原文查询和PDF可搜索性，原文只保留一次；252当时多字符重叠簇仍拒绝，253已支持不等计数子集；等计数歧义及非名义定位仍拒绝。6专项、8批量回归、1806全套、23发布检查通过；独立66CLI/20PDF页/30同后端零差与双提取器原文一次核对，旧簇23HB/42零差回归通过。旧严格失败及未验边界保持。 [范围](docs/EXPANDED-SCALAR-TEXT.md) · [证据](docs/verification/increment-252-expanded-scalar-text.json)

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

245产品提交 `f18ebce04f17d631ac2991f3a2f424ff727807db`；27发布文件同提交/SDK/Linux字节复现、15产品文件Git回读，4份PDF及新显式模式PNG字节一致，旧77 PDF仍失败。13个已关闭临时目录守卫回收95,096,832 B，仅/tmp毛释放，默认6项视觉失败未变。[追加交付记录](docs/verification/increment-245-completion.json)。

245定位原生圆端帽/连接的14边采样相位差，新增显式四象限模式（CLI --round-strokes quadrants），13组原生零差；为保留137冻结画笔，默认6项失败不改。精确扫描逐轮廓缓冲保持原4MiB限制。7专项、1771全套及23发布检查通过；独立最小SVG4失败/2通过仅限定本机RSVG/Cairo，非全库视觉通过。 [原因和限制](docs/ROUND-STROKE-PHASE.md) · [证据](docs/verification/increment-245-round-stroke-phase.json)

244产品提交 `39a2e2b263cfa18bd0346a9efa6e9dcc0081e621`；27发布文件同提交/SDK/Linux字节复现、26产品文件Git回读、4份新旧样例PDF原字节一致。旧77 PDF仍字节失败，本轮6项严格视觉失败保持。10个已关闭本轮临时目录守卫回收55,189,504 B，仅/tmp毛释放，持久删除0 B。[追加交付记录](docs/verification/increment-244-completion.json)。

244多路径批注：2–64条同框实色路径保留全部笔画、顺序和逐路径透明度/隐藏状态，支持读取/绘制/PDF/SVG及移动、裁剪、精确缩放旋转、复制合并；不含混合/分组多路径或高层自由手写API。1770全套、23发布检查通过；独立70CLI、26PDF页、8路径几何和39严格比较（33通过/6失败max2）；旧批注适配回归62CLI/22PDF页/33零差通过。颜色资源重分配的探针假设已纠正并保留原失败；旧参考解码/视觉/77 PDF字节失败和未验边界不变。 [范围](docs/MULTI-PATH-ANNOTATIONS.md) · [证据](docs/verification/increment-244-multi-path-annotations.json)

243产品提交 `10ea2b3ea7cf81c7257ccffeb8684dabecaff33e`；27发布文件同提交/SDK10.0.403/Linux原字节复现、25入库文件Git回读和5份提交后PDF检查完成（4字节一致、旧77仍失败）。11个本轮关闭临时目录守卫回收52,097,024 B，仅/tmp毛释放；源码、样例和原失败输入保留。 [追加交付记录](docs/verification/increment-243-completion.json)。

243显式沿阅读方向替换文字：保留基线/字形方向，支持变长Latin/Han及16种方向组合，字体宽度或字号生成新DeltaX/Y；不是竖排整形/自动换行/脱敏。6专项、1764全套、23发布检查通过；独立16Java/FontTools字距、47CLI、8PDF页与24同后端零差通过；旧保留字位回归53CLI/9PDF页/27零差通过。原窄框越界输入仍拒绝，初始探针模板计数和CTM假设修正记录保留；旧参考解码和77 PDF字节失败不变。 [范围](docs/READING-DIRECTION-REPLACEMENT.md) · [证据](docs/verification/increment-243-reading-replacement.json) · [样例](samples/documents/reading-replacement/README.md)

242产品提交 `f1bfe79f63a4c17809c0e06554745c4a0b077b7e`；追加记录含27发布文件同提交/SDK/Linux字节复现、126产品文件Git回读及5份提交后PDF检查（4字节相等、旧77仍失败）。10个本轮关闭临时目录守卫回收49,733,632 B，仅/tmp毛释放；参考探针exit1及所有旧未验边界保持。 [追加交付记录](docs/verification/increment-242-completion.json)。

242无符号Gray16 TIFF：完整16位线性强度转sRGB8，支持大小端/条带压缩/16位水平预测/方向/显式多页，贯通中文OFD导入显示、PDF/SVG和编辑合并；非16位无损转码，signed/float/RGB16/alpha/ICC仍拒绝。6专项、1758全套、23发布检查通过；44libTIFF样本及65536灰阶公式精确，76CLI/8PDF页/12同后端零差。Pillow8解码错误及36直接RGBA严格失败、Java22预测拒绝保留，参考探针exit1；旧RGBA回归77CLI/8PDF/12零差通过。旧77 PDF字节差异及其他旧失败不变。 [范围](docs/TIFF-GRAY16.md) · [证据](docs/verification/increment-242-gray16-tiff.json) · [中文样例](samples/documents/gray16-tiff/README.md)

241产品提交 `886cb87b0fb2d9cf5a8534c140971b2586029cd0`；追加记录含27发布文件同提交/SDK/Linux字节复现、38产品文件Git回读及5次提交后PDF检查（4字节相等、旧77仍失败）。14个本轮关闭临时目录已守卫回收，临时文件分配量128,815,104 B；不是持久盘净释放或全库视觉通过。 [追加交付记录](docs/verification/increment-241-completion.json)。

241多段定位文字批注：单个Watermark TextObject支持2..32个同样式显式TextCode，贯通分组、读取显示、PDF/SVG扁平化、移动裁剪旋转缩放复制合并；总4096 UTF16单位，旧高层AddText/UpdateText仍单段，非自动排版/复杂整形。6专项、1752全套、23发布检查通过；独立33CLI/6段FontTools/12PDF页/24同后端零差，旧批注纸幅回归62CLI/22PDF页/33零差通过。新发现Cairo678/max116、RSVG2/max1源于冗余软遮罩，本输入修复并保留原失败；旧77 PDF字节差异和其他旧失败不改。 [范围](docs/MULTI-CODE-TEXT-ANNOTATIONS.md) · [证据](docs/verification/increment-241-multi-code-annotations.json) · [样例](samples/documents/multi-code-annotations/README.md)

240产品提交 `90ef5bae409a35552af76454a94d6459ef0a161b`；[追加交付记录](docs/verification/increment-240-completion.json)含27发布文件原字节复现、25产品文件Git回读及6项提交后检查（5字节相等，旧77 PDF字节不等仍失败）。7个关闭临时目录守卫回收48,578,560 B，仅属/tmp毛释放；非全部旧PDF或整体视觉通过。

240包目录子树删除：有界内存草稿可删除直接子目录及全部后代，显式空目录与推导目录均支持，保持同名前缀隔离、缓存冲突和原子拒绝；不是引用修复、磁盘删除或脱敏。6专项、1746全套、23发布检查通过；独立29CLI/12PDF页/16同后端零差，相关目录XML刷新23CLI/18PDF页/20零差重跑通过。旧239发现的77 PDF字节差异仍失败，不能称全部旧PDF/整体视觉通过。 [范围](docs/DRAFT-DIRECTORY-REMOVAL.md) · [证据](docs/verification/increment-240-directory-removal.json) · [中文样例](samples/documents/directory-removal/README.md)

239产品提交 `b3a5c05f7854b2522402cc0ff50121405f30c2a3`；[追加记录](docs/verification/increment-239-completion.json)含27发布文件字节复现、122产品文件Git回读及6项提交后检查（5字节相等、旧77 planar PDF字节不等）。首差异是早于本轮的字形透明组字段，旧新图像流一致；冻结参考及失败保留。7个关闭临时目录已守卫回收。

**当前239透明TIFF：支持RGB8＋一个非预乘alpha，覆盖已有raw/PackBits/LZW/Deflate、大小端/交错与四平面/预测/方向及显式多页导入。6专项、1740全套、23发布检查通过；44份Pillow零差、36份方向1的JDK ImageIO零差，独立77CLI/8PDF页原始RGB与SMask/12同后端零差。预乘、灰度alpha、16位TIFF、ICC等仍拒绝，非完整TIFF或模块等价。** [范围](docs/TIFF-RGBA.md) · [证据](docs/verification/increment-239-rgba-tiff.json) · [样例](samples/documents/rgba-tiff/README.md)。

238产品提交 `64a50d7f6bce1d2dcd5623d65eac4077a3d3e40a`；[追加交付记录](docs/verification/increment-238-completion.json)含27发布文件原字节复现、26产品文件Git回读及5项提交后新旧CLI字节检查。8个本轮关闭临时目录已守卫回收；非冷启动/跨平台或全库视觉验收。

**此前238单对象图片保留蒙版：显式PreserveBinary更新PNG/JPEG并保留原二值PNG蒙版；默认拒绝保持，尺寸严格相同，失败计费且不改变已接受快照。6专项、1734全套、23发布检查通过；独立31CLI、10PDF页、12同后端零差及Pillow/PDF原始RGBA流一致。旧233独立28CLI/10PDF页/12零差重跑通过。不是软蒙版、替代图编辑、脱敏或完整模块等价。** [范围](docs/MASKED-IMAGE-REPLACEMENT.md) · [证据](docs/verification/increment-238-masked-image-replacement.json) · [样例](samples/documents/masked-image-replacement/README.md)。

237产品提交 `7d042d9add7975a5196192ee16327b28c06ef5f5`；[追加交付记录](docs/verification/increment-237-completion.json)含27发布文件字节复现、29产品文件Git回读及5项提交后新旧CLI字节检查。本轮9个关闭临时目录守卫回收；不是冷启动/跨平台或全模块验收。

**此前237表格简单整形：TableTextStyle.ShapingScript显式latn/hani接入纯文字与Content文字块，按整簇换行并逐行重算字距，覆盖整行/合并行组及两种跨页模式；富文本启用整形明确拒绝。6专项、1728全套、23发布检查通过；独立23行、24CLI、8PDF页原始文字流及12同后端零差。旧整形段落38CLI/15PDF页/18零差、旧图文表格40CLI/17PDF页/21零差重跑通过。非复杂整形/Java完整等价。** [范围](docs/SHAPED-TABLES.md) · [证据](docs/verification/increment-237-shaped-table.json) · [中文样例](samples/documents/shaped-table/README.md)。

236产品提交 `22d3e7d105a3fcd5f5adc36195869871331f897b`；[追加交付记录](docs/verification/increment-236-completion.json)含27发布文件字节复现、27产品文件Git回读及5项提交后新旧CLI字节检查。本轮7个关闭临时目录已守卫回收，持久源码与样例保留；不是冷启动或跨平台验收。

**此前236图文单元格跨页：显式SplitOversizedContent按完整文字行和整图分页，保留块间距、重复表头、ColumnSpan及来源索引；不拆图片、不支持RowSpan/MinimumHeight拆分。6专项、1722全套、23发布检查通过；独立40CLI、17PDF页、21同后端零差，受影响232旧表格45CLI/23PDF页/27同后端零差重跑通过。非完整Java布局等价。** [范围](docs/SPLIT-CONTENT-TABLES.md) · [证据](docs/verification/increment-236-split-content-table.json) · [中文样例](samples/documents/split-content-table/README.md)。

235产品提交 `cba262839e1e651772d5fcea0d00961a087ab800`；[追加记录](docs/verification/increment-235-completion.json)含27发布文件同提交/SDK10.0.403/Linux原字节复现、34文件Git回读和5次新旧CLI字节检查；6个本轮已结束临时目录回收46,882,816B，无完整恢复副本。非冷启动/全库视觉验收。

**当前：235显式图片替代资源：PDF/SVG/原生预览可选择Primary或PreferSubstitution，正文/模板/Composite及编辑合并正确保留引用；默认拒绝、损坏不fallback、蒙版不缩放。6专项、1716全套、23发布检查通过；独立60CLI、16PDF页、24同后端零差。非完整印刷/Java等价。** [范围](docs/IMAGE-SUBSTITUTION.md) · [证据](docs/verification/increment-235-image-substitution.json) · [中文样例](samples/documents/image-substitution/README.md)。

本文件是新会话、新机器、Plus 或其他 AI 的首读入口，优先于 README 中的历史批次摘要及旧恢复操作说明。项目不依赖 Dot、旧聊天记录或某个模型。用户目标是：**把固定上游 OFDRW 完整移植为纯 C#/.NET，并做到实际能读、生成、显示、转换和编辑文档**。目前远未达到全模块等价，不能因测试数增加就宣布完成。

仓库：私有 `https://github.com/729827930/OFDRW.NET`，工作分支 `main`。每轮完成并检查后正常快进推送，重新 fetch 核对；禁止强推、部署、发布 Release/NuGet、擅改权限或绕过拒绝。没有访问私仓的权限时，需要仓库所有者使用平台正常授权；本文不提供也不需要令牌。

## 从哪里开始

1. 阅读 [AGENTS.md](AGENTS.md) 和 [构建、测试与可移植环境](docs/handoff/SETUP.md)。先核对 `git status`，保护未提交内容，不重置、不另建重复项目。
2. 阅读 [当前能力与14模块缺口](docs/handoff/STATUS.md)、[失败和未验证边界](docs/handoff/KNOWN-ISSUES.md)。`Partial` 不是完成；`NOT_VERIFIED` 不是验签。
3. 查看 [下一位 AI 的执行说明](docs/handoff/NEXT-AI.md) 和 [Git、证据、恢复及容量](docs/handoff/RECOVERY.md)。只选一项有真实用户价值、能验收的工作。
4. 当前235图片替代资源见上方；此前234 PNG ICC见[范围](docs/PNG-ICC.md)和[完成记录](docs/verification/increment-234-completion.json)；此前233单对象图片替换见[范围](docs/OBJECT-IMAGE-REPLACEMENT.md)和[完成记录](docs/verification/increment-233-completion.json)；此前232表格行分段见[范围](docs/SPLIT-TEXT-TABLES.md)和[完成记录](docs/verification/increment-232-completion.json)；此前231共享图片替换见[范围](docs/IMAGE-RESOURCE-REPLACEMENT.md)和[完成记录](docs/verification/increment-231-completion.json)；此前230简单整形段落见[范围](docs/SHAPED-PARAGRAPHS.md)和[完成记录](docs/verification/increment-230-completion.json)；此前229目录XML刷新，[范围](docs/DIRECTORY-XML-FLUSH.md)、[验证](docs/verification/increment-229-directory-flush.json)。此前228批注纸幅适配，[范围](docs/ANNOTATION-PAGE-FIT.md)、[验证](docs/verification/increment-228-annotation-fit.json)。产品提交`4a532a7bc219374e71647b1e3674e14a07842f5b`；[228追加记录](docs/verification/increment-228-completion.json)含27发布文件字节复现、37文件Git回读、4次新旧CLI字节检查及临时回收。此前227静态SVG对象链接省略，[范围](docs/SVG-OBJECT-LINK-OMISSION.md)、[验证](docs/verification/increment-227-svg-object-links.json)。产品提交`f642850cc3c80f5dd39a39a15765761a11ed2d5f`；[追加交付记录](docs/verification/increment-227-completion.json)含27发布文件字节复现、27文件Git回读和4次新旧样例CLI字节检查。此前226等完成记录为继承证据，冷启动仍见[cold-start.json](docs/handoff/cold-start.json)。

## 已保存的成果和当前判定

- 继承230简单整形段落（独立参考本轮未重跑）：6专项、16行独立字形/坐标度量、38CLI、15PDF页和18同后端零差；两处初始测试预期错误保留，预算审查修正后全套重跑。
- 继承231共享图片替换（独立参考本轮未重跑）：29CLI、10PDF页、12同后端零差；独立Pillow像素及JPEG/PDF原流验证通过，旧视觉失败保持。
- 继承232长文本表格（独立参考本轮未重跑）：45CLI、23PDF页、27同后端零差；FontTools独立行/片段/网格核对通过，旧视觉失败保持。
- 继承233单对象图片替换（独立参考本轮未重跑）：28CLI、10PDF页、12同后端零差、Pillow像素及JPEG/PDF原流检查通过。
- 继承234 PNG ICC（独立参考本轮未重跑）：23例LittleCMS严格比较13通过/10失败max1，23例独立线性sRGB公式一致；20PDF页原始RGB/alpha和30同后端控制通过，未证明所有色彩差异原因。
- 本轮图片替代资源：60CLI、16PDF页原始RGB/alpha及中文文字、24同后端零差通过；普通默认无替代声明文件行为保持。
- Linux/.NET SDK **10.0.403**：最新产品全套独立测试程序 **1764通过、0失败**；本轮6项专项、23项普通发布检查通过。
- 继承229目录XML刷新（独立参考本轮未重跑）：6专项、23独立CLI、18PDF页及20同后端零差通过。首轮3个测试辅助代码失败已修复并保留日志；未改变产品拒绝语义或阈值。
- 继承228批注纸幅适配（独立参考本轮未重跑）：62CLI、22PDF页、10份注释几何独立检查及33同后端零差；初始12项差异及修复证据保留。路径不精确缩放明确拒绝。
- 继承227静态SVG对象链接省略（独立参考本轮未重跑）：58CLI、10SVG页和20PDF页；30同后端零差，普通PDF仍保留原链接。[范围](docs/SVG-OBJECT-LINK-OMISSION.md)。226的RSVG145/max2等旧失败保持。
- 继承225GPOS单字形定位（独立参考本轮未重跑）：补齐SinglePos格式1/2、扩展封装、末字形/单字符及与成对定位组合；原4项失败已修复。30组FontTools/HarfBuzz一致、80CLI、20PDF页及30同后端零差通过。[中文样例](samples/documents/single-position/README.md)。非复杂整形或完整OpenType。
- 继承224画布方向（独立参考本轮未重跑）：16种阅读/字形方向组合、阅读轴对齐及相邻字距；80组固定Java测量一致、32中文对象FontTools/Java位置一致、9PDF页及14同后端零差通过。[样例](samples/documents/canvas-directions/README.md)。非竖排GSUB、BiDi或复杂整形，旧水平样例字节保留。
- 继承223多文档PDF导航（独立参考本轮未重跑）：同名书签显式按源文档命名，目录标题及来源跳转保留，默认冲突仍拒绝。6专项、18真实CLI、35PDF页和19同Cairo后端零差通过。[范围](docs/PDF-SCOPED-NAVIGATION.md)、[证据](docs/verification/increment-223-pdf-scoped-navigation.json)、[中文样例](samples/documents/pdf-scoped-navigation/README.md)。不是完整Java/PDF交互等价。
- 继承222活XML缓存（独立参考本轮未重跑）：同路径对象身份、未变部件原字节保留、单部件/整批刷新、源替换冲突和Dispose丢弃待提交变更。6专项、25真实CLI、14PDF页及16同后端零差通过。[范围](docs/LIVE-XML-CACHE.md)、[证据](docs/verification/increment-222-xml-cache.json)、[中文样例](samples/documents/xml-cache/README.md)。只刷新草稿内存，不自动修复OFD引用或排版。
- 继承221书签命名空间合并（独立参考本轮未重跑）：同名书签/目录/页内链接按来源保持跳转，可显式与附件命名空间组合。5专项、23真实CLI、16PDF页导航及12同后端零差通过。[范围](docs/BOOKMARK-MERGE.md)、[证据](docs/verification/increment-221-bookmark-merge.json)、[中文样例](samples/documents/bookmark-merge/README.md)。
- 继承220异体字富文本（独立参考本轮未重跑）：显式 `FlowSpan.UnicodeVariations` 覆盖普通/盒式/定位富文本及表格 spans/content，保留字形、原文、样式、字距和分页。6专项、97CLI调用、FontTools5行/2页独立布局、150对象236簇、42PDF页及63同后端零差通过。[范围](docs/RICH-VARIATIONS.md)、[验证](docs/verification/increment-220-rich-variations.json)、[中文样例](samples/documents/rich-variations/README.md)。不支持跨span选择符、GSUB/GPOS或复杂整形。
- 继承219附件合并（独立参考本轮未重跑）：独立文档的重复附件 ID 可显式分配命名空间，原字节和元数据保留，返回可追溯映射；默认冲突拒绝不变。5专项、24CLI调用、9页PDF正文与附件原流、14组同后端零差通过。[范围](docs/ATTACHMENT-MERGE.md)、[验证](docs/verification/increment-219-attachment-merge.json)、[中文样例](samples/documents/attachment-merge/README.md)。载荷内部引用不重写，不扩大为任意图引用或完整Java合并等价。
- 继承218多页TIFF（独立参考本轮未重跑）：显式导入完整页链，坏尾页整份拒绝，原PNG／JPEG等输入可混合；独立Pillow12页、78次CLI、40页PDF实际RGB流及42组同后端零差对照通过。[范围](docs/MULTIPAGE-TIFF.md)、[验证](docs/verification/increment-218-tiff-documents.json)、[中文扫描样例](samples/documents/tiff-documents/README.md)已入库。不是完整TIFF/OCR/Java模块等价。
- 继承217段落UVS（独立参考本轮未重跑）：FontTools独立核对8行两页的簇边界/度量/位置；49次CLI、16页PDF原文和24组同后端零差对照通过。[范围](docs/VARIATION-FLOW.md)、[验证](docs/verification/increment-217-variation-flow.json)、[中文样例](samples/documents/variation-flow/README.md)已入库。普通段落显式启用，非复杂整形或通用表格UVS。
- 225同提交/SDK/Linux两次非增量构建27发布文件字节一致，25产品文件Git回读、当前/旧legacy PDF字节回归通过；[追加记录](docs/verification/increment-225-completion.json)。不替代冷启动和跨平台验收。
- 继承224同提交/SDK/Linux两次非增量构建27发布文件原字节一致，22文件Git回读及发布样例复现通过；[224追加记录](docs/verification/increment-224-completion.json)包含守卫清理及净空间。非冷启动/跨平台验收。
- 继承223同提交/SDK/Linux原工作树两次非增量构建的27发布文件原字节一致；[223追加交付记录](docs/verification/increment-223-completion.json)包含Git回读、旧221默认PDF逐字节回归、本轮五个临时目录的守卫回收及净空间，不替代新克隆/跨平台验收。
- 继承216显式UVS（独立参考本轮未重跑）：8组FontTools/HarfBuzz字形与UTF16簇完全一致，50次CLI、20页PDF原文及30组同后端零差对照通过。[功能/边界](docs/UNICODE-VARIATIONS.md)、[验证记录](docs/verification/increment-216-unicode-variations.json)、[中文样例](samples/documents/unicode-variations/README.md)已入库。固定Java格式14实际忽略；此为明确.NET规范扩展，不提升模块等价状态。
- 继承RLE BMP结果（本轮未重跑独立参考）：44份自生成图像与产品/JDK21.0.12.1像素一致；Pillow12.3.0为39通过、5异常。30组 Native/RSVG/Cairo **同后端**输入对照零差，20页PDF文字和原始图像流已核验。严格独立探针仍退出1，不能写成全视觉通过。
- 继承legacy kern结果（本轮未重跑独立参考）：规范/FontTools18组一致；HarfBuzz10.2.0为14通过、4项覆盖字距不同，原失败保留。
- [215完整紧凑验证记录](docs/verification/increment-215-rle-bmp.json)、[214记录](docs/verification/increment-214-legacy-kern.json)、[中文RLE样例](samples/documents/rle-bmp/README.md)、[字距样例](samples/documents/legacy-kern/README.md)均在Git中。原始输入、生成器、测试源码和必要许可也在Git中。
- 新克隆/新CLI Home已实际尝试：SDK版本检查通过，首次构建在NuGet命名互斥锁初始化遇只读目录EROFS，已停止。**该 Linux 冷启动构建/测试/publish未完成**；使用已有发布文件的新Home应用探针通过功能检查，不能替代冷构建。详见 [启动限制和接续步骤](docs/handoff/SETUP.md)。Windows x64 后续已另行完成冷构建/全套/publish/CLI/acceptance 实测（[windows-cold-start.json](docs/handoff/windows-cold-start.json)）；上面那条 Linux 阻塞记录保持不变，二者不能互相替代。
- Actions 读取曾被平台拒绝；**远端 CI 状态未知**。本地通过和成功推送不等于 CI 通过，不能换接口绕过拒绝。
- 过去有18个独有历史载荷经明确授权删除，不能从当前克隆回放。旧 `artifacts/` 链不是本项目的构建前提，也不能承诺历史证据全部齐全。

固定上游为 `ofdrw/ofdrw` 的 **cfff87a210109080fbdf2bdf4025da5c3a70d3a3**。保留根 [LICENSE](LICENSE)、[NOTICE](NOTICE)及文件级第三方来源；字体OFL和实际Apache等许可独立适用，不能把整仓所有材料泛称MIT。[源码映射](docs/inventory/migration-status.json)和[模块清单](docs/inventory/modules.json)是追踪依据，不是功能完成率。

维护本交接：每轮更新 STATUS 的当前成果、KNOWN-ISSUES 的实际新判定和下一优先项；不改写旧冻结失败记录。只有真正重新执行才更新 cold-start 验证结果。提交时校验本入口所有本地链接仍指向被 Git 跟踪的文件。
