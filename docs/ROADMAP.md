# OFDRW.NET 分模块补齐路线图（M01–M10）

> 本文档整理所有**纯托管 .NET 零依赖架构下可补齐**的 Java `ofdrw/ofdrw`（基线 `2.5.0`）能力差距，以及 **GB/T 48666—2026（OFD-H）** 电子病历后端增强项。按投入产出比与依赖关系拆分为 `M01`–`M10` 共 10 个独立模块，按顺序逐模块实现、验证并交付。

---

## 一、当前状态（`M01`–`M10` 全部完成）

- **当前版本**：`v0.3.0`（10 个模块全部完成并验收）
- **工程规模**：16 个纯托管项目（`net8.0;net10.0`），**零第三方运行时依赖**
- **测试状态**：`net10.0` 与 `net8.0` 独立测试套件均为 **`2,253 / 2,253` 通过**（0 警告 / 0 错误）
- **OFD-H 现状**：`Ofdrw.Medical` 已打通 GB/T 48666—2026 封装、三层资源规范化、双层 OCR、机读 XML/JSON、签后加注/续签、患者维度组合脱敏、SES 时间戳、`Versions`/`DocInfo_N`/`OFDEntries.xml` 及 **20 项条款只读合规校验**，真实医院病历《长期医嘱单》《临时医嘱单》验收 **`18 Pass / 0 Warning / 0 Fail`**（2 项 `NotApplicable`）。
- **核心原则**：
  - 始终保持零第三方运行时依赖（仅依赖 .NET BCL）；
  - 保留现有严格安全默认值（防路径穿越、防 ZIP 炸弹、防 XML 实体膨胀、常量时间国密原语、`ZeroMemory` 私钥清零）；
  - 拒绝占位 API / 假实现，所有新增能力必须带真实可测行为与边界拒绝测试。

---

## 二、单模块推进约定

每个模块独立形成一个可评审、可发布的迭代闭环：

1. **设计确认**：明确公开 API、默认严格边界、异常语义与兼容开关。
2. **纯 .NET 编码**：仅使用 BCL，编译 `OFDRW.NET.sln -c Release` 保持 **0 警告 / 0 错误**。
3. **测试验收**：补充正向用例、边界/恶意输入拒绝用例及必要的回归用例，在 `net10.0` 与 `net8.0` 全量跑通 `tests/Ofdrw.Tests`。
4. **文档同步**：勾选本文档对应交付项并更新状态、补充 [USAGE.md](USAGE.md) 调用示例（涉及规范映射时同步更新 `docs/inventory/`）。
5. **打包冒烟**：执行 `scripts/pack-local.ps1` 生成本地 16 个 `.nupkg`，跑通 `samples/ConsumerSmokeTest`。
6. **提交推送**：正常 fast-forward 推送 `origin/main`（`ofdrw-net/OFDRW.NET`）并 `fetch` 核验。

---

## 三、总进度总览表

| 编号 | 模块名称 | 来源归类 | 涉及项目 | 优先级 / 复杂度 | 状态 |
| --- | --- | --- | --- | --- | --- |
| `M01` | 医疗文书关键词自动定位与防重叠签章助手 | OFD-H 实用增强 | `Ofdrw.Medical`, `Ofdrw.Sign`, `Ofdrw.Net` | P0 / 低 | `[x] 已完成` |
| `M02` | OFD-H 音视频字节级编解码深检与可插拔医疗 Schema 校验 | OFD-H 合规深检（§7.2.e/f, §7.5） | `Ofdrw.Medical` | P0 / 中低 | `[x] 已完成` |
| `M03` | 国际算法签章扩展（RSA / ECDSA CMS SignedData） | Java `ofdrw-sign` 对齐 | `Ofdrw.Sign`, `Ofdrw.Net` | P1 / 中低 | `[x] 已完成` |
| `M04` | PDF → OFD 宽容度升级（畸形容错、AcroForm 表单、Type3 字体与软遮罩） | Java `ofdrw-converter` 对齐 | `Ofdrw.Converter` | P1 / 高 | `[x] 已完成` |
| `M05` | 流式排版进阶与轻量 Markdown / HTML → OFD | Java `ofdrw-layout` / `converter` 对齐 | `Ofdrw.Layout`, `Ofdrw.Converter`, `Ofdrw.Net` | P1 / 中高 | `[x] 已完成` |
| `M06` | 高级图形、群组透明、Gouraud 渐变与扩展批注 | Java `core` / `graphics` / `converter` 对齐 | `Ofdrw.Core`, `Ofdrw.Graphics`, `Ofdrw.Reader`, `Ofdrw.Converter` | P2 / 高 | `[x] 已完成` |
| `M07` | 可变 DOM 包装与多文档（`Doc_0`/`Doc_1`...）编辑支持 | Java `ofdrw-core` / `pkg` / `tool` 对齐 | `Ofdrw.Core`, `Ofdrw.Packaging`, `Ofdrw.Tool` | P2 / 中高 | `[x] 已完成` |
| `M08` | 流式 ZIP64 大文件容器读写 | Java `ofdrw-pkg` / OFD-H 大归档增强 | `Ofdrw.Packaging`, `Ofdrw.Medical` | P2 / 中高 | `[x] 已完成` |
| `M09` | 纯托管 JPEG2000（JP2 / J2K）静态图像解码器 | OFD-H §7.2.d / PDF `/JPXDecode` | `Ofdrw.Imaging`, `Ofdrw.Graphics`, `Ofdrw.Converter` | P3 / 高 | `[x] 已完成` |
| `M10` | 纯托管 JBIG2 二值扫描图像解码器 | OFD-H §7.2.d / PDF `/JBIG2Decode` | `Ofdrw.Imaging`, `Ofdrw.Graphics`, `Ofdrw.Converter` | P3 / 极高 | `[x] 已完成` |

---

## 四、分模块详细规格

### M01：医疗文书关键词自动定位与防重叠签章助手

- **目标与价值**：补齐 HIS/EMR 电子病历落地最急需的“找签字栏 → 智能偏移 → 避开已有印章 → 首次签章或 `ContinueSign` 追签”一键能力，避免业务方手写毫米坐标计算。
- **涉及源码路径**：
  - `src/Ofdrw.Medical/`（新增签章定位助手或扩展 `OfdHPackager.cs` / `OfdHModels.cs`）
  - `src/Ofdrw.Sign/OfdSealReader.cs`、`src/Ofdrw.Sign/OfdDocumentSigning.cs`
  - `src/Ofdrw.Net/OfdStampPosition.cs`、`src/Ofdrw.Net/OfdToolkit.cs`
- **具体交付清单**：
  - [x] 基于 `OfdToolkit.FindKeywordPositions` 支持按关键词匹配签章位置（支持多关键词、多命中索引选择及指定页码过滤）。
  - [x] 支持方向偏移策略（右侧 / 下方 / 居中）及自定义水平/垂直毫米间距与印章宽高。
  - [x] 通过 `OfdSealReader` 读取目标页既有 `Signs` 签章与印章外观包围盒（`Boundary`）。
  - [x] 实现自动防重叠避让算法（按水平/垂直步进检测碰撞，并执行页面可见边界裁剪与越界显式报错）。
  - [x] 同时支持首次签章与已签章文档 `ContinueSign` 追签（不破坏既有签名与印章）。
  - [x] 在 `OfdToolkit` 暴露高层便捷门面 API 与完整参数/结果记录类型。
- **验收标准**：
  - 单页/多页“医师签名：”“护士签名：”关键词命中定位准确，连续两次自动盖章无包围盒重叠。
  - 接近页面右/下边缘时正确触发换行/避让或页面边界钳制，无命中或空间不足时返回明确异常。
  - 追签后验签通过，旧签章与新签章均可被 `OfdSealReader` 完整识别；`net10.0` / `net8.0` 全量测试通过。
  - 使用真实医院样张副本（仓库外目录）验证定位结果清晰无遮挡。

---

### M02：OFD-H 音视频字节级编解码深检与可插拔医疗 Schema 校验

- **目标与价值**：将 GB/T 48666—2026 §7.2.e/f 音视频检查从“扩展名/声明”升级为“容器字节头真实 Codec 核验”，并为 §7.5 机读段提供可插拔行业病历文书规则框架。
- **涉及源码路径**：
  - `src/Ofdrw.Medical/OfdHValidator.cs`、`src/Ofdrw.Medical/OfdHModels.cs`
  - `src/Ofdrw.Medical/`（新增轻量媒体头探测与 Schema 校验接口/内置规则）
- **具体交付清单**：
  - [x] 实现纯托管有界字节级音视频头解析器：
    - MP4 / ISO BMFF：解析 `ftyp`、`moov` / `trak` / `mdia` / `minf` / `stbl` / `stsd`，识别允许的 `avc1` / `avc3` / `hvc1` / `hev1` / `mp4a` 等编码，明确拒绝 `vp09` / `av01` / 伪装后缀文件；
    - WAV：核验 `RIFF`/`WAVE` 及 `fmt ` 块（PCM / IEEE Float 等参数合法性）；
    - MP3：核验 ID3v2 标签跳过与合法 MPEG 音频帧同步头；
    - FLAC / OGG：核验魔数与基础流头完整性。
  - [x] 将真实编解码核验结果接入 `OfdHValidator`（条款 `OFDH_MEDIA_FORMAT_SIZE`），同时保留原有嵌入体积阈值警告。
  - [x] 定义可插拔接口 `IOfdHMachineReadableValidator`（支持外部注入医院/省市卫健委私有规则与 WS/T 500 扩展钩子）。
  - [x] 内置 4 类常见医院文书机读 Profile 规则校验（医嘱单 / 病程记录 / 入院记录 / 出院小结），保留原有 `Header / Metadata / Identity` 基础校验。
- **验收标准**：
  - 构造伪造后缀（如将非 MP4 或含 `vp09`/`av01` 轨道的容器改名为 `.mp4`）能被准确拦截并给出具体原因。
  - 合法精简 MP4（`avc1`+`mp4a`）、WAV、MP3、FLAC、OGG 样本可通过字节级深检；截断或畸形容器不会抛出未捕获异常或 OOM。
  - 内置与自定义 `IOfdHMachineReadableValidator` 均能在 `ValidateOfdH` 中输出清晰条款明细；双 TFM 全量测试通过。

---

### M03：国际算法签章扩展（RSA / ECDSA CMS SignedData）

- **目标与价值**：补齐跨国/通用企业场景下的国际算法电子签章能力，直接复用 .NET BCL 原生 `RSA` / `ECDsa` / `SignedCms`，保持零第三方依赖与国密默认主路径不变。
- **涉及源码路径**：
  - `src/Ofdrw.Sign/OfdDocumentSigning.cs`、`src/Ofdrw.Sign/OfdSealReader.cs`
  - `src/Ofdrw.Net/OfdToolkit.cs`、`src/Ofdrw.Net/OfdToolkitModels.cs`
- **具体交付清单**：
  - [x] 支持 RSA（PKCS#1 v1.5 / PSS）+ SHA-256 / SHA-384 / SHA-512 生成与验证 CMS `SignedData` OFD 签名。
  - [x] 支持 ECDSA（P-256 / P-384 / P-521）+ SHA-256 / SHA-384 / SHA-512 生成与验证 CMS `SignedData` OFD 签名。
  - [x] 支持 PKCS#12（`.pfx`）/ PEM 证书与私钥加载（私钥退出时清零/释放），以及外部签名回调抽象（兼容云 HSM / KMS）。
  - [x] 与现有信任验证体系（`OfdTrustVerificationOptions`）和 `OfdSealReader` 打通，篡改任意引用部件均能检测失败。
  - [x] 严格保留 SM2/SM3 + GB/T 35275 + SES v1/v4/v5 默认行为不变。
- **验收标准**：
  - RSA 与 ECDSA 签章/验签、篡改拒绝、证书链/过期校验、与 `ContinueSign` 混签（国密+国际）全部通过。
  - `net10.0` 与 `net8.0` 全量测试通过；无回归现有国密及 OpenSSL 交叉校验用例。

---

### M04：PDF → OFD 宽容度升级（畸形容错、AcroForm 表单、Type3 字体与软遮罩）

- **目标与价值**：显著提升真实业务来源 PDF（扫描仪生成、旧版报表引擎、带表单填写或半透明印记的 PDF）转换为 OFD 的成功率与保真度，对齐 `ofdrw-converter` 主流场景。
- **涉及源码路径**：
  - `src/Ofdrw.Converter/PdfFile.cs`、`src/Ofdrw.Converter/PdfInput.cs`
  - `src/Ofdrw.Converter/PdfTextExtractor.cs`、`src/Ofdrw.Converter/PdfGraphicsExtractor.cs`
  - `src/Ofdrw.Converter/PdfOfdConverter.cs`
- **具体交付清单**：
  - [x] **按需宽容恢复模式（opt-in）**：默认保持严格模式拒绝畸形 PDF；开启宽容模式后支持 xref 偏移重建扫描、尾随垃圾字节跳过、孤立对象恢复及截断流容错，并在报告中记录恢复诊断信息。
  - [x] **AcroForm 表单扁平化**：优先渲染字段外观流（`/AP /N`），缺失外观流时依据 `/FT`、`/V`、`/DA`、`/Rect` 回退绘制文本/复选框/单选框外观。
  - [x] **PDF Type3 字体支持**：解析 `/CharProcs`、`/FontMatrix`、`/Encoding` 与 `/Widths`，将字形绘制指令提取为可保真渲染的矢量路径（并保留 Unicode 映射用于检索）。
  - [x] **`ExtGState` 透明度与软遮罩（`SMask`）**：完整映射 `/ca` / `/CA` Alpha；支持基础灰度/Alpha `SMask` 软遮罩合成；对复杂混合模式（BlendMode）提供明确降级策略与诊断报告（拒绝静默吞掉）。
- **验收标准**：
  - 严格模式仍拒绝损坏样本；宽容模式能成功恢复并转换受测畸形 xref / 尾随字节 PDF，同时输出诊断明细。
  - 带填写值的 AcroForm PDF（文本域/复选框）、Type3 字体 PDF、含 `/ca`/`/CA` 与 `SMask` 的 PDF 转换后渲染与文本提取正确。
  - 已有 `PdfFontFidelityTests`、跨页图片去重及旋转文字矩阵用例无回归；双 TFM 全量测试通过。

---

### M05：流式排版进阶与轻量 Markdown / HTML → OFD

- **目标与价值**：补齐合同、公文、病历与报表自动生成中高频使用的排版盒模型与轻量标记语言直转能力。
- **涉及源码路径**：
  - `src/Ofdrw.Layout/FlowDocument.cs`、`src/Ofdrw.Layout/FlowTableSpans.cs`、`src/Ofdrw.Layout/SplitTextTables.cs`
  - `src/Ofdrw.Converter/`（新增轻量 `MarkdownOfdConverter` / `SimpleHtmlOfdConverter`）
  - `src/Ofdrw.Net/OfdToolkit.cs`、`src/Ofdrw.Net/OfdToolkitModels.cs`
- **具体交付清单**：
  - [x] 段落排版增强：首行缩进、左右缩进、段前/段后间距、行高倍率与孤行/寡行控制。
  - [x] 盒子与边框增强：圆角矩形边框、背景色填充与内边距（Padding）。
  - [x] 表格增强：跨页重复多行表头内支持 `RowSpan` 合并。
  - [x] 高级布局：浮动块（Float / 左浮/右浮图文环绕）、绝对/相对定位块、多栏排版（Multi-column）。
  - [x] 双遍占位回填（类似 Java `AreaHolderBlock`）：支持动态目录（TOC）页码与“第 X 页 / 共 Y 页”跨区块回填。
  - [x] 轻量纯托管转换器：Markdown → OFD（标题、段落、加粗/斜体、列表、引用、代码块、表格、图片）与受限安全 HTML 子集 → OFD（`h1`–`h6`/`p`/`ul`/`ol`/`table`/`img`/基础内联样式），并在 `OfdToolkit` 暴露高层入口。
- **验收标准**：
  - 覆盖多栏、浮动、圆角背景框、跨行表头与双遍 TOC 页码回填的布局断言测试通过。
  - Markdown 与受限 HTML 转换不引入外部解析器，不执行脚本/外部网络请求，遇超预算或不支持标签显式降级或拒绝。
  - 双 TFM 全量测试通过，并验证生成 OFD 的文本提取与导图/PDF 结果。

---

### M06：高级图形、群组透明、Gouraud 渐变与扩展批注

- **目标与价值**：补齐 `ofdrw-core` / `ofdrw-graphics2d` / `ofdrw-converter` 在复杂矢量绘制、半透明编组与批注交互导出方面的剩余差距。
- **涉及源码路径**：
  - `src/Ofdrw.Core/ExtendedModels.cs`、`src/Ofdrw.Core/TilingPattern.cs`、`src/Ofdrw.Core/AnnotationExtras.cs`
  - `src/Ofdrw.Graphics/PageRasterizer.cs`、`src/Ofdrw.Graphics/ExactPatternSampler.cs`
  - `src/Ofdrw.Reader/`、`src/Ofdrw.Converter/PdfExporter.cs`、`src/Ofdrw.Converter/SvgPageExporter.cs`
- **具体交付清单**：
  - [x] `PageBlock` / `CompositeObject` 群组透明（Group Opacity）：基于有界离屏画布完成组内合成后统一应用组 Alpha。
  - [x] 非对称径向/轴向渐变扩展：支持逐色标（Per-stop）Alpha 渐变与非同心焦点径向渐变。
  - [x] Gouraud 网格渐变（`GouraudShading` / `LaGouraudShading`）纯托管光栅化与 PDF Shading 映射。
  - [x] 复杂多对象与含位图的平铺图案（Tiling `Pattern`）采样及 SVG/PDF 导出。
  - [x] 扩展批注类型：手写墨迹（`Ink`）、折线（`Polyline`）、多边形（`Polygon`）批注读写与外观渲染。
  - [x] 可选交互式 PDF 批注导出（`/Annots` 映射），保留默认静态扁平化行为不变。
- **验收标准**：
  - 群组透明结果满足组内遮挡后统一透明语义（与逐元素乘 Alpha 可区分验证）。
  - 网格渐变、多对象 Pattern 与 `Ink` 批注完成读写往返、Native/PDF/SVG 导出及资源预算限制测试。
  - 双 TFM 全量测试通过且旧视觉基线无回归。

---

### M07：可变 DOM 包装与多文档（`Doc_0`/`Doc_1`...）编辑支持

- **目标与价值**：补齐 Java `ofdrw-core`（dom4j 风格节点修改）与多文档包（`Doc_0`、`Doc_1`...）场景下的灵活读写与拆分合并能力。
- **涉及源码路径**：
  - `src/Ofdrw.Core/XmlSnapshot.cs`、`src/Ofdrw.Core/DocumentModels.cs`
  - `src/Ofdrw.Packaging/OfdDirFacade.cs`、`src/Ofdrw.Packaging/PackageXmlCache.cs`
  - `src/Ofdrw.Tool/`
- **具体交付清单**：
  - [x] 基于现有安全 XML 解析边界封装流式/可变 DOM 包装（保留深度限制、禁止 DTD/实体膨胀与命名空间守卫），支持节点增删改查与脏标记最小序列化。
  - [x] 明确签章保护边界：默认拒绝在已签章文档上执行未授权可变编辑。
  - [x] 多文档包支持：读取多 `DocBody` 文档集合、创建追加 `Doc_1`…`Doc_N`、按 `DocIndex` 拆分导出单文档包、将多个单文档合并进同一多文档 OFD 包。
  - [x] 保证各文档 `DocID`、`ResourceID` 与相对路径相互隔离不冲突；OFD-H 单文档校验规则（`OFDH_SINGLE_DOC`）保持严格拒绝多文档。
- **验收标准**：
  - 可变 DOM 修改未知/扩展节点后往返序列化保留预期属性与命名空间；恶意深度/实体输入仍被拒绝。
  - 双文档/三文档创建、读取、按文档拆分与合并通过引用闭包检查；双 TFM 全量测试通过。

---

### M08：流式 ZIP64 大文件容器读写

- **目标与价值**：解决超大归档卷宗或内嵌大型影像时受 Classic ZIP（4GB / 65,535 条目）与全量内存缓冲限制的问题。
- **涉及源码路径**：
  - `src/Ofdrw.Packaging/OfdPackage.cs`、`src/Ofdrw.Packaging/OfdPackageBuilder.cs`、`src/Ofdrw.Packaging/PortableZip.cs`、`src/Ofdrw.Packaging/ZipDirectoryGuard.cs`
  - `src/Ofdrw.Medical/OfdHPackager.cs`
- **具体交付清单**：
  - [x] 新增按需启用的流式 ZIP64 读取器与写入器（基于文件流/可寻址流或顺序流，避免整包读入单一 `byte[]`）。
  - [x] 支持超过 4GB 单包/单条目及超过 65,535 条目数，保留条目级 `SHA-256` 校验与 Deflate 压缩支持。
  - [x] 完整复用现有路径穿越、重名碰撞、压缩比/解压总量防 ZIP 炸弹守卫与 GBK 兼容开关。
  - [x] 在 `OfdHPackager` 提供可选大归档流式封装入口（仍默认提示大音视频优先使用 §7.4.c 外部附件）。
  - [x] 保留现有有界内存 Classic ZIP API 与默认行为不变。
- **验收标准**：
  - 验证 >65,535 条目（或可复现小型模拟 ZIP64 扩展头夹具）及流式分片写入的往返读写与独立工具（如 `System.IO.Compression` / Python `zipfile`）交叉可读。
  - 构造恶意解压比/穿越路径 ZIP64 样本仍被立即拒绝；内存峰值验证不随大载荷线性倍增；双 TFM 全量测试通过。

---

### M09：纯托管 JPEG2000（JP2 / J2K）静态图像解码器

- **目标与价值**：打通 GB/T 48666—2026 §7.2.d 图像白名单与 PDF `/JPXDecode` 中的 JPEG2000 静态图像纯托管解码与渲染预览。
- **涉及源码路径**：
  - `src/Ofdrw.Imaging/`（新增 JP2 容器盒与 J2K 码流解码器）
  - `src/Ofdrw.Graphics/PageRasterizer.cs`
  - `src/Ofdrw.Converter/PdfExporter.cs`、`src/Ofdrw.Converter/PdfOfdConverter.cs`
- **具体交付清单**：
  - [x] 实现 ISO/IEC 15444-1（Part 1）JP2 容器盒解析（`jP  `/`ftyp`/`jp2h`/`ihdr`/`colr`/`jp2c`）与裸 J2K 码流（`SOC`/`SIZ`/`COD`/`QCD`/`SOT`/`SOD`/`EOC`）解析。
  - [x] 实现 MQ 算术解码器与 EBCOT Tier-1 / Tier-2 位平面解码。
  - [x] 实现 5/3 无损与 9/7 有损逆小波变换（IDWT）及逆色彩变换（RCT / ICT）。
  - [x] 接入严格像素/内存/分块（Tile）预算，接入 `Ofdrw.Imaging` 统一解码入口、`PageRasterizer`、`PdfExporter` 与 `PdfOfdConverter`（`/JPXDecode`）。
- **验收标准**：
  - 对灰度/RGB、无损 5/3 与有损 9/7 标准测试码流完成解码并与参考像素在约定容差内一致（无损模式要求零误差）。
  - 畸形/超大尺寸头信息在分配像素缓冲前即被预算守卫拒绝；OFD → PNG/PDF 与含 `/JPXDecode` 的 PDF → OFD 端到端通过；双 TFM 全量测试通过。

---

### M10：纯托管 JBIG2 二值扫描图像解码器

- **目标与价值**：打通 GB/T 48666—2026 §7.2.d 图像白名单与 PDF `/JBIG2Decode` 中高压缩比黑白扫描件的纯托管解码与渲染。
- **涉及源码路径**：
  - `src/Ofdrw.Imaging/`（新增 JBIG2 段解析与区域解码器）
  - `src/Ofdrw.Graphics/PageRasterizer.cs`
  - `src/Ofdrw.Converter/PdfExporter.cs`、`src/Ofdrw.Converter/PdfOfdConverter.cs`
- **具体交付清单**：
  - [x] 实现 ITU-T T.88 JBIG2 文件头/段头解析（支持顺序/随机组织模式及独立全局段 `Globals` 注入）。
  - [x] 实现通用区域（Generic Region）算术解码与 MMR/Group4（复用已有 `CcittGroup4Decoder`）解码。
  - [x] 实现符号字典（Symbol Dictionary）与文本区域（Text Region）解码及引用重组。
  - [x] 实现精细化区域（Generic Refinement）与半色调区域（Halftone Region）解码。
  - [x] 接入严格符号数/像素/预算上限，接入 `Ofdrw.Imaging`、`PageRasterizer`、`PdfExporter` 与 `PdfOfdConverter`（`/JBIG2Decode`）。
- **验收标准**：
  - 涵盖 MMR、通用算术、符号字典+文本区域、Refinement 及 PDF 全局段 `JBIG2Globals` 的标准测试样本解码像素零误差匹配参考输出。
  - 畸形段长度、递归引用与炸弹尺寸在解码前被安全拒绝；端到端 PDF/OFD 转换预览通过；双 TFM 全量测试通过。

---

## 五、明确不纳入核心零依赖库的边界

为保持核心 SDK 轻量、纯粹、可审计，以下内容**不计划**硬塞进纯托管核心库，均采用业内标准协作方式：

### 1. Java 生态与跨引擎边界
- **复杂 Office（Word / Excel / PPT）直接排版转换**：Java 原版 `ofdrw` 亦不原生支持，推荐使用 **LibreOffice / WPS / OnlyOffice → PDF → OFD**。
- **现代浏览器级完整 HTML/CSS/JS（Flex/Grid/WebFont）渲染**：推荐使用 **Chromium / Playwright 打印 PDF → OFD**（核心库只提供 `M05` 的轻量安全 HTML 子集转换）。
- **复杂文字全量整形与特殊字体**：阿拉伯语/希伯来语双向排版（BiDi）、印度系文字、可变字体（Variable Fonts）、CFF2 与彩色 Emoji 字体（COLR/CBDT/SVG）。如需支持，应作为**独立可选扩展包**接入 HarfBuzzSharp / SkiaSharp，不破坏核心零依赖。
- **Java 平台专属绑定与硬件私有驱动**：如 `java.awt.Graphics2D`、dom4j、BouncyCastle Java SPI 及各厂商 UKey JNI/PKCS#11 驱动（.NET 侧已通过 `VectorCanvas` 与 `OfdExternalSm2SignContainerOptions` 解耦）。
- **跨渲染引擎 100% 像素零误差**：自研光栅器与 AWT / Cairo / Splash / WPS 在亚像素抗锯齿与 Hinting 上存在天然差异，以结构、度量与合理像素容差为准。

### 2. GB/T 48666—2026 非后端 SDK 边界
- **§9.2 客户端阅读器 UI 与交互**：打开已签章病历自动禁用编辑菜单、验签失败弹窗提示、拉起外部附件播放器、前端版本对比界面等属于阅读器应用职责（SDK 已提供全部底层数据与校验结果）。
- **§8.a / §9.2.e 商密资质、合法 CA 证书、HSM 加密机与可信时间戳服务（TSA）**：需由机构采购合规密码模块与权威服务，通过已预留的 `OfdExternalSm2SignContainerOptions` 与 `TimestampTokenProvider` 接入。
- **独立 OCR 识别引擎、DICOM 影像像素解码与音视频转码（FFmpeg）**：属于独立 AI / 专业影像服务职责；SDK 负责封装识别后的文字坐标及合规媒体资产。
- **§5 医院档案管理制度与业务编排**：归档时机、签章审批流、长期保存巡检重签调度、院外共享脱敏审批等属于 HIS/EMR 业务系统职责。
