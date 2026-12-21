# OFDRW.NET v0.3.0

> **致敬上游**：本项目基于 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw)（MIT License，`Copyright (c) 2020 Quan guanyu`）独立移植与扩展，保持 100% 纯 .NET 托管、零第三方运行时依赖。
>
> **Upstream Tribute**: Built with deep respect on the foundations of [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) (MIT License, `Copyright (c) 2020 Quan guanyu`), 100% pure managed .NET with zero external runtime dependencies.

---

## 简体中文

### 里程碑总览：`M01`–`M10` 全部 10 个补齐模块完成

`v0.3.0` 完整落地了 [docs/ROADMAP.md](ROADMAP.md) 规划的全部 10 个纯托管零依赖增强模块，全面对齐 Java `ofdrw/ofdrw`（`2.5.0`）核心能力并深化 **GB/T 48666—2026（OFD-H）** 电子病历后端支持（16 个库项目，`net8.0;net10.0`，**0 第三方运行时依赖**）。

| 编号 | 模块 | 关键入口与亮点 |
| --- | --- | --- |
| `M01` | 医疗文书关键词自动定位与防重叠签章 | `OfdKeywordStampSigner` / `OfdToolkit` 门面：支持 5 种方向偏移、多命中选择、页码过滤、边缘换行与骑缝裁剪防撞，支持首次签章与 `ContinueSign` 追签 |
| `M02` | OFD-H 音视频字节级深检与可插拔医疗 Schema | `OfdHMediaInspector`（真实核验 MP4 `avc1/hvc1/mp4a`、WAV、MP3、FLAC、OGG，拒绝 `vp09/av01` 与伪装后缀）+ `IOfdHMachineReadableValidator`（内置医嘱单/病程记录/入院记录/出院小结 XML/JSON 与 WS/T 500 钩子） |
| `M03` | 国际算法签章扩展（RSA / ECDSA CMS） | `OfdInternationalSigning`：RSA PKCS#1 v1.5 / PSS（SHA-256/384/512）、ECDSA P-256/384/521、PKCS#12/PEM（含加密）、HSM 外部回调及 SM2 + RSA-PSS + ECDSA 混合链式追签 |
| `M04` | PDF → OFD 宽容度升级 | `PdfOfdConversionOptions` 按需启用畸形 `xref`/流长度恢复、AcroForm 扁平化（`/AP /N` 与 `/Tx`/`/Btn` 回退）、Type3 矢量字形 + 不可见检索文字、`ExtGState`/`SMask`/`BlendMode` 诊断与降级 |
| `M05` | 流式排版进阶与 Markdown / HTML → OFD | `LeftIndent`/`RightIndent`、圆角框、`RowSpan` 多行表头、`FlowAdvancedLayout`（多栏/浮动/`ClearFloats`/双遍目录回填）、`MarkdownOfdConverter`、`SimpleHtmlOfdConverter`、`OfdToolkit.FromMarkdown*` / `FromHtml*`（屏蔽外链与脚本） |
| `M06` | 高级图形、群组透明、Gouraud 与扩展批注 | `PageBlock`/`CompositeObject` 离屏群组透明、逐色标 Alpha 与非同心焦点径向渐变、`Gouraud`/`LaGouraud` 网格渐变、多对象与位图平铺 `Pattern`、`Ink`/`PolyLine`/`Polygon` 批注及可选交互式 PDF `/Annots` 导出 |
| `M07` | 可变安全 DOM 与多文档编辑 | `OfdMutableDom` / `OfdMutablePackageSession`（保留深度/实体/DTD/已签章拒绝守卫与脏标记最小序列化）、`OfdMultiDocumentTool`（`Doc_0`/`Doc_1` 合并、追加、读取、拆分，保留 `OFDH_SINGLE_DOC` 严格拒绝） |
| `M08` | 流式 ZIP64 大文件容器读写 | `StreamingZip64Writer` / `StreamingZip64Reader`（支持 >4GB、>65,535 条目、`SHA-256`、Deflate、GBK、防穿越/防炸弹，与 BCL `ZipArchive` 双向互通）及 `OfdHPackager.PackageLargeArchiveStreaming`（含 §7.4.c 大媒体提示） |
| `M09` | 纯托管 JPEG2000（JP2 / J2K）解码器 | 共享 47 状态 MQ 算术编解码、`Jpeg2000Decoder`（5/3 无损 RCT 零误差、9/7 有损 ICT、JP2 盒与裸 J2K）、接入 `PageRasterizer` / `PdfExporter` / PDF `/JPXDecode` |
| `M10` | 纯托管 JBIG2（ITU-T T.88）解码器 | `Jbig2Decoder`（顺序/随机组织、`Globals` 注入、MMR 复用 `CcittGroup4Decoder`、通用算术 T0–T3 + `TPGDON`、符号字典 + 文本区域、Refinement + `TPGRON`、图案字典 + 半色调 Gray 码）、接入 `PageRasterizer` / `PdfExporter` / PDF `/JBIG2Decode` |

### 兼容性与安全默认

- 严格安全默认值全部保持不变：Classic ZIP 默认拒绝 ZIP64、PDF 默认严格解析、OFD-H 默认强制单文档 `OFDH_SINGLE_DOC`、可变 DOM 默认拒绝修改已签章包、PDF 批注默认静态扁平化、外部脚本/外链/路径穿越/炸弹尺寸与循环引用默认拦截。所有宽容与增强模式均通过显式选项或独立入口按需开启。

### 验证摘要

- `OFDRW.NET.sln -c Release`（`net8.0;net10.0`）：**0 警告 / 0 错误**
- 独立测试套件：`net10.0` 与 `net8.0` 均为 **`2,253 / 2,253` 通过**
- 本地打包：`scripts/pack-local.ps1` 成功产出全部 **16 个 `0.3.0` `.nupkg`**（随 GitHub Release 附带离线压缩包 `OFDRW.NET-0.3.0-nupkgs.zip`）
- 离线消费冒烟：`samples/ConsumerSmokeTest`（`net10.0`）通过（`trust=VERIFIED`）
- 历史真实医院病历回归：`M01` 在《长期医嘱单》《临时医嘱单》上保持 **`18 Pass / 0 Warning / 0 Fail`**（2 项 `NotApplicable`）

### 当前明确边界

- **OFD-H §9.2 客户端阅读器 UI**（打开自动禁编辑、弹窗提示、外部附件拉起）属于阅读器前端范畴。
- **专业医学影像与音视频转码**：不内置 DICOM 像素解码或 FFmpeg 音视频转码（大媒体建议按 §7.4.c 走外部附件）。
- **字体与表单边缘特性**：暂不支持可变字体、CFF2、彩色位图字形、BiDi/阿拉伯语等复杂整形及 XFA 表单。
- **商密资质与第三方认证（§8.a / §9.2.e）**：生产环境请通过 `OfdExternalSm2SignContainerOptions` / `TimestampTokenProvider` 对接合规 CA/HSM/TSA 服务。

---

## English

### Overview: All 10 Roadmap Modules (`M01`–`M10`) Complete

`v0.3.0` completes every module planned in [docs/ROADMAP.md](ROADMAP.md) (`M01`–`M10`), closing key parity gaps with Java `ofdrw/ofdrw` (`2.5.0`) and expanding **GB/T 48666—2026 (OFD-H)** medical-record backend support across all 16 pure managed `.NET` libraries (`net8.0;net10.0`, **zero third-party runtime dependencies**).

- **`M01` — Keyword auto-positioned & collision-free stamp signing** (`OfdKeywordStampSigner`, 5 directions, match strategies, page filters, wrapping/clamping, riding-seal bounds, `ContinueSign`).
- **`M02` — Byte-level media codec inspection & pluggable medical schema validation** (`OfdHMediaInspector` for MP4/WAV/MP3/FLAC/OGG, rejecting `vp09`/`av01`/disguised files; `IOfdHMachineReadableValidator` with 4 built-in hospital document profiles & WS/T 500 hooks).
- **`M03` — International CMS `SignedData` signing** (`OfdInternationalSigning`: RSA PKCS#1 v1.5 / PSS, ECDSA P-256/384/521, PKCS#12/PEM, HSM callback, hybrid SM2 + RSA-PSS + ECDSA `ContinueSign`).
- **`M04` — Lenient PDF → OFD** (corrupted `xref`/stream recovery, AcroForm flattening, Type3 outline + invisible searchable text, `ExtGState`/`SMask`/`BlendMode` diagnostics).
- **`M05` — Advanced layout & lightweight Markdown / HTML → OFD** (indents, rounded boxes, `RowSpan` headers, multi-column, floats/`ClearFloats`, two-pass TOC backfill, safe `FromMarkdown*`/`FromHtml*`).
- **`M06` — Advanced graphics & extended annotations** (group opacity, per-stop alpha & focal radial gradients, `Gouraud`/`LaGouraud` triangle meshes, rich multi-object/image tiling `Pattern`, `Ink`/`PolyLine`/`Polygon`, opt-in interactive PDF `/Annots`).
- **`M07` — Safe mutable DOM & multi-document packages** (`OfdMutableDom`, dirty-tracked `OfdMutablePackageSession`, `OfdMultiDocumentTool` combine/append/read/split while keeping `OFDH_SINGLE_DOC` strict).
- **`M08` — Streaming ZIP64** (`StreamingZip64Writer`/`Reader` supporting >4 GB & >65,535 entries with `SHA-256`, Deflate, GBK, bomb/traversal guards, and BCL `ZipArchive` interop; `OfdHPackager.PackageLargeArchiveStreaming`).
- **`M09` — Pure managed JPEG2000 (JP2 / J2K) decoder** (shared 47-state MQ coder, 5/3 lossless RCT & 9/7 lossy ICT, wired to `PageRasterizer`, `PdfExporter`, and PDF `/JPXDecode`).
- **`M10` — Pure managed JBIG2 (ITU-T T.88) decoder** (sequential/random-access, `Globals`, MMR reusing `CcittGroup4Decoder`, generic arithmetic T0–T3 + `TPGDON`, symbol dict + text region, refinement + `TPGRON`, pattern dict + Gray-coded halftone, wired to `PageRasterizer`, `PdfExporter`, and PDF `/JBIG2Decode`).

### Strict Defaults Preserved

All strict security and compatibility defaults remain intact (Classic ZIP rejects ZIP64, strict PDF refusal, `OFDH_SINGLE_DOC`, signed-package edit refusal, static flattened annotations, bomb/traversal/cyclic-ref guards). Every relaxed or extended behavior is opt-in.

### Verification

- `OFDRW.NET.sln -c Release` (`net8.0;net10.0`): **0 warnings / 0 errors**
- Full standalone test suite: **`2,253 / 2,253` passed** on both `net10.0` and `net8.0`
- Local pack: **16 `0.3.0` `.nupkg` packages** (attached as `OFDRW.NET-0.3.0-nupkgs.zip` on the GitHub Release) + `ConsumerSmokeTest` passed (`trust=VERIFIED`)

### Open Boundaries

- **OFD-H §9.2 viewer UI** (auto-locking edits, warning dialogs, external attachment launching) belongs in reader apps.
- **Medical/media transcoding**: no bundled DICOM pixel decoder or FFmpeg transcoding (use external attachments per §7.4.c for huge media).
- **Font/form edges**: no variable fonts, CFF2, color bitmap glyphs, complex BiDi/Arabic shaping, or XFA forms.
- **Commercial crypto compliance (§8.a / §9.2.e)**: integrate certified CA/HSM/TSA services via `OfdExternalSm2SignContainerOptions` / `TimestampTokenProvider`.
