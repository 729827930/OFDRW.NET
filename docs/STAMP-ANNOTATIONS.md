# Stamp 签章注释静态外观

上游固定提交：`ofdrw/ofdrw@cfff87a210109080fbdf2bdf4025da5c3a70d3a3`。

## 上游依据

- `ofdrw-core/src/main/java/org/ofdrw/core/annotation/pageannot/AnnotType.java`：注释类型枚举只有 `Link/Path/Highlight/Stamp/Watermark` 五项；此前本移植已支持 Path/Highlight/Watermark，Stamp 与 Link 未支持。
- `ofdrw-core/src/main/java/org/ofdrw/core/annotation/pageannot/Annot.java`：`Subtype` 为可选属性；`Parameters` 为可选子元素，内含 `Parameter Name="..."`，均为元数据。
- `ofdrw-core/src/main/java/org/ofdrw/core/annotation/pageannot/Appearance.java`：静态外观使用页面块结构描述（`Appearance Boundary` + `PageBlock`/图元叶子）。
- `ofdrw-converter/src/main/java/org/ofdrw/converter/ItextMaker.java` 的 `writeAnnoAppearance`：除 `Link` 外按 `Appearance` 的 PageBlock 静态绘制所有注释类型，对 Stamp 无特殊分支。因此 Stamp 的“静态外观”可以复用既有 Path/Highlight/Text/Image 外观管线。

## 本移植支持范围

- 读取 `Type="Stamp"`（大小写不敏感、保留原始拼写）：
  - `Appearance` 内 1..64 层透明 `PageBlock` + 单个已支持叶子（Path 矩形/Path 外观/TextObject/ImageObject）；或多个实色 PathObject（复用现有具名 Path 集合子集）；
  - 或 `Appearance` 直接包含一个已支持叶子（上游页面块定义允许直接图元子节点）。
- `Subtype`（≤256 UTF16，合法 XML 字符）与 `Parameters`（≤64 条；每条 `Name` 1..256 且唯一，值 ≤4096 UTF16；名称/值总预算 8192/32768）按原文保留，不解释、不绘制、不参与命中。
- 原生显示、`convert-pdf --flatten-annotations`、`export-svg --flatten-annotations`、`export-html --flatten-annotations` 按既有外观绘制管线输出；PDF 仍是显式 flatten 的静态内容。
- `OfdAnnotationEditor` 的移动/删除/复制/合并、`OfdEditor` 的旋转/复制/裁剪及页面组合的整页变换保留 `Type=Stamp`、`Subtype`、`Parameters` 与外观身份；`WrapInPageBlocks`/`UnwrapPageBlocks` 只对真实 PageBlock 包装生效。
- 4 项新测试 + 1 项样例用例；独立 Python 校验脚本 `scripts/acceptance_stamp_annotations.py` 核对 OFD ZIP/XML 结构、PDF/SVG 重生成字节、拒绝路径与 PNG 像素。

## 明确拒绝

- 混合叶子外观（Path+Text/Image 同分组）、`CompositeObject`、未知图元、超过 64 层/64 叶子、非法/重复/超长 `Subtype`/`Parameters`。
- 隐藏记录同样校验；`Print=false`、`NoZoom`、`NoRotate`、外观内非法 CTM/笔属性/裁剪按既有解析器拒绝。
- Link 类型仍不支持（PDF 跳过 Link、AWT 绘制 Link 的上游行为不一致，需要独立设计）。
- **不提供** `AddStamp` 高层创建、不做电子签章/证书/验签/时间戳；输出始终 `NOT_VERIFIED` 签章语义。真实带电子签章文档的阻塞项是签名输入整体拒绝（`PdfExporter`/`SvgPageExporter`/`CanvasPageRaster`/编辑器），属于独立的大增量，不能用本外观子集冒充。

## 历史断言更新

`PathAppearanceTests` 中“Type 改为 Stamp 必须拒绝”的探针改为 `Type=Link`（仍拒绝）；`HighlightAnnotationTests` 的 `type` 探针同样改为 `Link`；`EighteenthTests` 中“Subtype 属性必须拒绝”的探针改为空 `Subtype`（仍拒绝）。旧失败/旧断言原文保留在各自测试历史与提交记录中，本轮证据 JSON 记录这次协议变更。

## 证据

- `docs/verification/increment-255-stamp-annotations.json`
- `tests/Ofdrw.Tests/StampAnnotationTests.cs`
- `samples/documents/stamp-annotations/`
- `scripts/acceptance_stamp_annotations.py`
