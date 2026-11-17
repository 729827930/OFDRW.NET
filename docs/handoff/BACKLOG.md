# 全量迁移执行队列（自管理）

维护方式：每个自动轮次只做一个条目，按 P0→P2 顺序；开工前先做最小复现与上游语义核对，完成后更新交接/证据并推送。`Pending 358` 不是未实现计数（部分已由现有通用模型覆盖），禁止按文件数虚报进度；模块状态保持 `Partial/Pending` 直到真实行为与独立验收等价。

## P0（下一批，真实文档高影响）

| 编号 | 内容 | 状态 | 证据/入口 |
|---|---|---|---|
| C2 | Stamp 注释静态外观 + `Annot.Subtype/Parameters` 有界保留 | **完成（255）** | `docs/STAMP-ANNOTATIONS.md`、`docs/verification/increment-255-stamp-annotations.json` |
| C1 | 直接宿主对象单个 CLICK `URI` 外部动作：读取/检查/PDF `/URI` 链接输出；GotoA/Sound/Movie/PO/DO/多动作仍拒绝；不执行不联网 | **完成（256）** | `src/Ofdrw.Core/ObjectLinks.cs`、`docs/INCREMENT-27.md` |
| C7 | 非 Goto 动作只读容错：GotoA/Sound/Movie/页面 PO/DO 只读报告不因页面加载整体抛错，不执行不导出 | **完成（257）** | `src/Ofdrw.Core/ObjectLinks.cs`、`src/Ofdrw.Reader/ObjectLinks.cs`、`tests/Ofdrw.Tests/UnsupportedActionTests.cs`、`docs/verification/increment-257-unsupported-actions.json` |
| C3 | 表格表头 RowSpan + split 模式正文 RowSpan/MinimumHeight（整组迁移，保持 Whole 字节） | **完成（258/308）** | `src/Ofdrw.Layout/FlowDocument.cs`、`docs/SPLIT-ROWSPAN-AND-VERSIONS.md`、`docs/verification/increment-308-split-rowspan-versions.json` |
| C4 | 253 多源簇的 region/逐字符坐标保守子集 | **完成（259）** | `src/Ofdrw.Reader/ClusterTextRegions.cs`、`tests/Ofdrw.Tests/ClusterRegionTests.cs`、`docs/verification/increment-259-cluster-regions.json` |
| C5 | OFD-A 预检引用闭包/自包含深度 | **完成（260，24规则）** | `src/Ofdrw.Tool/OfdArchivePreflight.cs`、`docs/INCREMENT-105.md` |
| C8 | `Extensions`/`Versions` 有界读取与保留（不解释扩展业务） | **完成（308）** | `src/Ofdrw.Core/DocumentModels.cs`、`docs/SPLIT-ROWSPAN-AND-VERSIONS.md`、`docs/verification/increment-308-split-rowspan-versions.json` |

## P1（核心能力缺口与已交付现状）

- `gm` & `crypto` & `sign`：**305-307 已交付**：SM2/SM3/SM4、SM2 Key Exchange（GB/T 32918.3-2016 + HMAC-SM3，306）、SES v1/v4/v5 读写与签章（307/303）、纯托管 SM2 PKCS#12 导入/导出与加密 PEM/PKCS#8（307，zero OS cert store）、`OfdDocumentCrypto`/`OfdIntegrityProtection`/`OfdCertificateTrust`/`OfdDocumentSigning`，均经 OpenSSL 3.5.9 双向交叉验签。（在线 OCSP 属联网能力明确不做）
- 视觉签章外观（C6 静态外观叠加）：**310 已交付** `SignatureStampOverlay`（PNG/JPEG/BMP/PDF/SVG/HTML 导出 `--flatten-signatures` 显式启用，解码 SES v1/v4/v5 印章图与 `StampAnnot` 叠加并保留默认严格拒绝），见 `docs/SIGNATURE-VISUAL-OVERLAY.md`、`docs/verification/increment-310-signature-visual-overlay.json`。
- `reader` 关键词坐标模型：**309 已交付** `KeywordsExtractor.GetKeyWordPositionList` / `OfdReader.ExtractKeywordPositions` 与 CLI `find-keyword-positions`，见 `docs/KEYWORD-POSITIONS.md`、`docs/verification/increment-309-keyword-positions.json`。
- `archive` 修复与 `converter` PDF 输入扩展：**311/313 已交付** `OfdArchiveNormalizer` / `normalize-archive` 与 `PdfOfdConverter` 显式矢量路径（含 `v`/`y`/`f*`/`B*`/`b*` `EvenOdd`）、Form XObject（`/Subtype /Form` 深度 ≤ 8）及 Flate RGB/Gray（含 8-bit `DeviceGray` `/SMask` 软透明混合）/DCT Image XObject 转换（`--include-graphics`/`--include-images`），见 `docs/ARCHIVE-NORMALIZATION-AND-PDF-GRAPHICS.md`、`docs/verification/increment-311-archive-normalization-and-pdf-graphics.json`、`docs/verification/increment-313-pdf-smask-form-and-n1.json`。
- 剩余有界边界说明：系统字体静默 fallback 仍故意禁止（须调用方显式传已授权字体）；JBIG2/JPEG2000 等未引入三方专利编解码器；C7 非 `Goto` 动作已按 257 只读记录于 `GetPageUnsupportedActions`（不抛整体页错，但在合并/编辑/执行端仍安全拒绝）。

## P2（决策/环境）
| N1 | 跨目录发布二进制位级可复现性调查（`Directory.Build.props` `<Deterministic>true</Deterministic>` + `<EnableSourceLink>false</EnableSourceLink>` + `<PathMap>`） | **已验证解决（313）** | 两独立克隆 `artifacts/n1-clone-a` vs `n1-clone-b` 发布 **27/27 文件完全逐字节一致**（`DIFF: 0`） |



`pkg` Java 父子容器 API；`layout` 完整引擎策略；`graphics2d`/`gv`/`full` 聚合模块决策；`tool` 低层合并 API；平台与历史视觉失败（依赖 Linux 渲染器，`BLOCKED-BY-ENV`，不得无新假设重跑）；迁移清单/backlog 维护。

## 每轮固定流程

1. `git status`/`git log`/交接文档核对，保护未提交内容；
2. 选一项，写最小复现并保留原始输入/失败判定（失败不许抹除或改阈值）；
3. 实现真实行为 + 上限/原子拒绝；新测试（专项 4–8 项）+ 受影响回归；
4. 全套独立测试程序 + `dotnet publish` + 空 PATH CLI + `scripts/acceptance.py`；必要时新增独立 Python 验收脚本；
5. 更新 `HANDOFF.md`、`STATUS.md`、`KNOWN-ISSUES.md`、`NEXT-AI.md`、范围文档与验证 JSON；
6. 提交、正常快进推送 `origin/main`，fetch/API 核对；失败保留本地提交并如实报告。

## 约束

- 不虚称完成、不改冻结失败/阈值、不强推、不部署/发包、不读真实私钥与无关业务数据；
- Windows 本机可用的独立工具：Python 3.12 + FontTools 4.61.1 + Pillow 12.3.0、Java 21、PowerShell；Linux 专属渲染器（Poppler/RSVG/Cairo/HarfBuzz）本轮未验；
- 生成文档跨平台字节约定见 `docs/handoff/windows-cold-start.json`，不要回改。
