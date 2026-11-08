# Document Extensions / OFD Version 有界约定

## 背景与上游依据

固定上游 `ofdrw/ofdrw@cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `OFD.xml` 声明文档版本与 `Document/Extensions` 扩展容器；扩展内容属于封闭实现细节，本移植不执行、不联网、不解释。此前 Reader 只校验 `Version` 属性存在、`Document.Parse` 忽略 `Extensions`，PDF/SVG 等静态转换遇到 Document 的未知子元素会整体拒绝——真实带扩展文档因此无法转换。

本轮只读、有界地补齐声明面，保持“可保留则保留、不可保留显式拒绝”的仓库原则。

## Reader/模型（新增）

```csharp
OfdExtensions? OfdReader.GetDocumentExtensions(int documentIndex = 0);
OfdExtensions? OfdDocument.Extensions;   // 同一有界模型
```

- `OfdExtensions` 是**被动元数据**：从 `Document/Extensions` 解析直接扩展根，暴露 `Roots`（名称/命名空间/元素数/属性数/文本字符数）与总计数；`ToXml()` 返回与读者状态隔离的克隆。
- 边界（常量固定，超限拒绝、无部分结果）：元素 ≤256、属性 ≤1024、深度 ≤16、文本 ≤64Ki 字符、单根序列化 ≤256Ki 字符；容器只允许命名空间声明属性、元素子节点与空白文本；注释/处理指令/非空白直接文本拒绝；重复 `Extensions` 容器拒绝；空容器拒绝。
- **保留的是 XML infoset**（元素名/命名空间/属性/子节点顺序/文本），不是原始字节、空白或兄弟元素位置；扩展语义、外部引用、URL 等从不读取或访问。
- `Version`：构造/读取时校验 1..16 个 ASCII 数字与点、首尾不得为点、不得有空段（如 `1.0`/`1.1`/`1.2`/`2.0`/`1.0.0`）；`DocType` 限定 1..32 可打印 ASCII。原有编辑/合并入口仍限定 `OFD` 与可编辑版本集合。

## 转换与编辑边界

- 静态转换**显式同意后才丢弃**被动扩展：`PdfExportOptions.OmitDocumentExtensions`、`SvgPageOptions.OmitDocumentExtensions`、`HtmlExportOptions.OmitDocumentExtensions`；缺省拒绝，不静默丢弃业务 XML。CLI 对应 `--omit-document-extensions`（`convert-pdf`/`export-svg`/`export-html`）。
- 文档 XML 重写型编辑/合并（`OfdEditor`、`OfdMerger`、导航/附件/CustomTags 等既有 allowlist）继续**显式拒绝** `Extensions`，不静默丢弃。
- 仅读取/渲染/转换不解释扩展；PDF/SVG/HTML 输出不包含扩展 XML 或其中的文本。

## 未覆盖

扩展语义、外部目标访问、schema 校验、签名/验签、逐字节/空白/兄弟顺序保留、向新文档写入扩展、完整 OFD-A 一致性均未实现；通过本有界面不代表任何扩展标准或互操作结论，仍为 `NOT_VERIFIED`。

## 验证

- `tests/Ofdrw.Tests/ExtensionsVersionsTests.cs`（6 专项）
- `samples/documents/extensions-versions/`（带扩展与 `1.1` 版本的样例）
- `scripts/acceptance_extensions_versions.py`
- `docs/verification/increment-261-extensions-versions.json`
