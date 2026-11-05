# 合并独立文档的附件 ID

两个独立 OFD 常把第一个附件都编号为 `1`。原 `OfdMerger.Build` 为避免歧义会拒绝整个合并。现在提供显式命名空间模式，既保留正文，也保留各份文件的附件；原 API 的冲突拒绝保持。

```csharp
using var first = OfdReader.Open("first.ofd");
using var second = OfdReader.Open("second.ofd");
var result = OfdMerger.BuildWithAttachmentNamespaces(
    [new(first), new(second), new(first)]);
result.Package.Write("merged.ofd");
foreach (var row in result.Attachments)
    Console.WriteLine($"{row.SourceIndex}:{row.DocumentIndex} {row.OriginalId} -> {row.OutputId}");
```

API 的 `SourceIndex` 为输入 `MergeSource` 序列中**首次贡献页面**的一项，零起始；`DocumentIndex` 也是零起始。同一个 reader 实例和文档索引无论选多少次页面，附件只复制一次。另一个 reader 即便打开相同文件，也属于独立来源。空页面选集不贡献附件。

所有选中附件 ID 都改为 `attachment-{首次来源项+1}-{附件序号+1}`，而非只改当前已知冲突项。这避免后来的原 ID 与先生成的 ID 再冲突，不需无界预读来源。映射是分离的只读列表，**不会写成额外 OFD 扩展**；调用方需保留返回值/CLI JSON，后续使用新 ID。顺序变化可以改变 ID，不是跨不同计划的永久标识。

## CLI 与实际样例

```json
{
  "namespaceAttachments": true,
  "selections": [{"source":1},{"source":2},{"source":1}]
}
```

```sh
Ofdrw.Cli merge-pages plan.json merged.ofd first.ofd second.ofd
Ofdrw.Cli inspect-attachments merged.ofd
Ofdrw.Cli extract-attachment merged.ofd attachment-1-1 payload.bin
Ofdrw.Cli convert-pdf merged.ofd merged.pdf --embed-attachments
```

CLI 的 `Selection`、`Source`、`Document` 都是一起始，分别表示首次计划项、显式输入文件和文档体；同时返回 `OriginalId`、`OutputId`。省略或设 `false` 维持原行为；其他类型/重复键拒绝。扩展文档元数据仍需显式 `metadataSource`。没有附件时，显式启用模式和原 Build 产生相同包字节。

[中文样例](../samples/documents/attachment-merge/README.md)含两份冲突原始文件、重复选页计划、合并/编辑 OFD、嵌附件 PDF 和预览。重现独立核验：

```sh
# 先按 HANDOFF.md 配置 SDK 和禁证书生成；原工作区使用 env42。
OFDRW_TEST_ASSET_DIR=/tmp/ofdrw-attachment-test-assets \
  dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/attachment-tests.xml --class AttachmentMergeTests
# published 是已发布的 CLI 目录，独立目录必须未存在。
python3 scripts/acceptance_attachment_merge.py --published /path/to/published \
  --assets /tmp/ofdrw-attachment-test-assets --work-dir /tmp/ofdrw-attachment-independent \
  --dotnet-root /path/to/dotnet
```

## 支持与拒绝边界

- 按文档复制全部附件（包括隐藏及无 FileLoc 的纯元数据项），不是按页面可见性筛选。显示名可重名，永远不会作为提取文件系统路径。
- 除 ID 和输出 FileLoc 外，名字、格式、日期、Size、Visible、Usage 保持；载荷原字节不解读、不执行、不下载、不重写。相同载荷可共享包内文件，但仍保留分别的附件记录。
- **载荷内部的 ID 引用不会重写。** 本模式不能修复任意外部链接或附件内部业务引用；需要原 ID 稳定时不要启用。
- 原合并白名单保持，GotoA/执行/URI 等不支持动作、签名声明、受限权限、CustomTags 等未知语义仍拒绝；不保证签章有效，也不是脱敏。
- 最多128个输出附件、单文件16 MiB、输出不同载荷32 MiB、累计附件输入工作128 MiB；原合并页数/来源/节点/部件/资源等预算不变。所有输出构建完并验证后才返回；目标 Stream I/O 仍可能部分输出，不是事务流。
- 元数据-only 附件可以合并；PDF 嵌附件仍拒绝无字节附件，不能凭空造空文件。PDF需显式嵌入许可，名字树采用安全显示名而原元数据保存在 Filespec 中。
- 显式新方法仅开放给 `OfdMerger`/`merge-pages`，普通 `merge-ofd` 和编辑器插页等未自动切换此政策。书签同名可另用[显式书签命名空间](BOOKMARK-MERGE.md)；本附件专用API仍拒绝书签冲突，一般图引用及全部 Java merger 行为尚未等价。

## 上游和验证口径

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：`ofdrw-core/.../attachment/CT_Attachment.java` 的 ID 是 String；`ofdrw-tool/.../merge/OFDMerger.java` 的 `doMerge` 迁移页面、模板、资源和注释，未实现本命名空间政策。此为明确的 .NET 业务合并能力，不能称 Java 完整等价。

独立脚本使用 Python zipfile/ElementTree 读取实际输出索引与载荷，pypdf 读取 PDF 正文、Filespec 元数据及嵌入原流，Pillow/Poppler 比较原页与合并页的**同后端**零差。它不等于所有后端之间互相零差，也不是第二位 AI 的审查。主会话另做源码/预算/异常路径复核。结果见 [紧凑记录](verification/increment-219-attachment-merge.json)；旧失败和未验平台保持。
