# OFD-A 引用闭包预检（有界）

## 背景与上游依据

预检已有 23 条有界规则（类型、单文档、资源声明、字体文件存在性、图片魔数、权限/扩展、动作、签名索引、物理页声明等），但**包内 XML 部件引用闭包**未检查：声明指向不存在的部件、`Page`/`Template`/`PageRes`/载荷悬空、孤立 XML 部件、重复页/模板声明、模板 ID 未声明等都不会被单独报告。

固定上游 `ofdrw/ofdrw@cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-archive` 预检规则提供参考；本移植新增一条**有界、只读**的 .NET 规则，不执行任何引用目标、不访问外部、不修复。

## 新增规则 `REFERENCE_CLOSURE`

从 `OFD.xml` 默认 `DocBody/DocRoot` 出发，按声明图做有界广度优先可达性：

- `Document`：`CommonData` 的 `PublicRes`/`DocumentRes`/`TemplatePage(BaseLoc,ID)`、`Pages` 的 `Page(BaseLoc,ID)`、`Annotations`/`Attachments`/`CustomTags` 指针；`Extensions` 为内联元数据不打开；导航/权限/视图无部件引用。
- `Page`（页与模板部件）：`Template/@TemplateID` 必须指向已声明模板；`PageRes` 指向 `Res` 部件；内联 Content/图形不展开。
- `Res`：`BaseLoc` 基准下的 `FontFile`/`MediaFile` 载荷、`ColorSpace/@Profile` ICC 路径；目标必须存在。
- `Annotations`：`Page/@PageID` 必须在已声明页中、`FileLoc` 指向 `PageAnnot` 部件。
- `Attachments`：每个 `Attachment/MediaFile` 载荷目标必须存在；缺失只报错，不读取内容。
- `Signatures`：仅索引部件可达性；签名输入仍只允许显式 `SIGNATURE` 选择（既有契约不变，闭包规则不打开任何签名载荷）。
- `CustomTags`：部件存在/可解析即可。

结果：

- 悬空部件/载荷、重复页或模板 ID、未声明模板引用、注解页 ID 不匹配 → **ERROR（Violated）**。
- 包内 XML 部件不可达 → **WARN（Warning，不影响 SelectedRulesPassed）**。
- 深度超过 `ArchiveCheckLimits.MaxReferenceDepth`（默认 16，1..64）→ ERROR；引用/XML 部件/节点/字节预算超限 → 拒绝（`LimitException`），不返回部分成功。
- 每次检查报告 Usage.References 等计数；输出只在内存中，不修改源包、不执行任何动作、不联网。

## 明确不覆盖

不是 GB/T 42133 全量一致性、schema 校验、资源 ID 解析（ImageObject/TextObject 对资源 ID 的交叉引用仍按既有读取管线校验）、内联内容语义、载荷内容/CRC/字体子集、PDF 转换、修复或签名验证/验签结论；通过 `REFERENCE_CLOSURE` 不代表整体预检通过。

## 验证

- `tests/Ofdrw.Tests/ReferenceClosureTests.cs`（7 专项）
- `samples/documents/reference-closure/`（clean/broken/orphan 包与预检报告）
- `scripts/acceptance_reference_closure.py`
- `docs/verification/increment-260-reference-closure.json`

规则总数由 23 增至 24；既有 23 规则实现与语义未改动。仍为 `NOT_VERIFIED` 的完整性/签名/互操作边界保持不变。
