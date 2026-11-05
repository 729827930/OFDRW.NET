# 多文档PDF的显式书签命名空间

多文档OFD包中的各个Document可以分别使用“首页”“明细”等名字。PDF只有一个文档级目的地名字树；原导出器把名字合到一起时明确拒绝冲突。现在可显式选择按**源文档序号**命名，让整包直接导出，同时保留每个目录和页内链接的原来源作用域。

```csharp
using var reader = OfdReader.Open("dossier.ofd");
PdfExporter.WriteWithOptions(reader, "dossier.pdf",
    new PdfExportOptions { NamespaceBookmarks = true });
// 只选择第二个源文档，按指定顺序并保留重复页：
PdfExporter.WriteWithOptions(reader, "selected.pdf",
    new PdfExportOptions { NamespaceBookmarks = true, PageIndexes = [1, 0, 1] },
    documentIndex: 1);
```

```sh
Ofdrw.Cli convert-pdf dossier.ofd new.pdf --namespace-bookmarks
Ofdrw.Cli convert-pdf dossier.ofd selected.pdf --document 2 --pages 2,1,2 --namespace-bookmarks
```

- `NamespaceBookmarks` 默认false；原重载、默认冲突拒绝和无选项的输出字节保持。不是隐式修正所有文档。
- 启用时**每个**命名目的地都变为 `doc{源文档1起始序号}/{原Name}`，包括无冲突、单文档和只选择一个文档的情况。例如只导出第二文档仍是 `doc2/首页`，不是 `doc1/首页`。原Name完整保留，不截断、不按文化排序、不把斜线解释为路径；所有名字统一加前缀防止原名字碰巧与生成名字冲突。
- API的documentIndex/PageIndexes仍0起始，CLI仍1起始。已导出重复页面的目的地指向第一个出现位置，缺失目标页继续拒绝，不丢弃书签/目录/链接。
- 源OFD不改写；目录显示标题、展开状态保持。目录和页面链接先在各自源Document解析，再转成PDF直接目标，不会误连另一个Document的同名书签。
- 支持已有Fit/XYZ/FitH/FitV/FitR范围；未知动作、签名声明、不同初始视图、受限权限及其他已有拒绝不被本选项绕过。不是完整交互、PDF/UA或签名能力。
- 汇总上限保持256书签、512目录节点、64Ki UTF-16元数据字符；新命名前缀计入预算。原单文档名称256字符和目录深度16等限制保持。完整PDF仍先内存构建再写；语义失败不触碰输出，目标流I/O失败可能部分输出，文件目标存在仍拒绝。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 中 `ofdrw-converter/.../export/PDFExporterPDFBox.java:export` 从阅读器页列表制作PDF；它没有提供本选项的多文档命名空间策略。本轮是对现有.NET多文档/导航导出的明确兼容扩展，不把它说成Java新增功能的逐字移植，也不提升模块等价状态。

[中文多文档样例](../samples/documents/pdf-scoped-navigation/README.md)与[紧凑证据](verification/increment-223-pdf-scoped-navigation.json)在Git中。独立脚本用Python ZIP/XML逐Document解析预期，pypdf核对名字树排序/唯一性、全部目的地、嵌套目录、页内链接及原文；Cairo比较前后同页面像素。独立工具核验及主会话代码审查不等于第二位AI审核，也不证明跨后端零差。

```sh
# 先按交接SETUP配置禁证书生成；原环境继续env42及既有Home。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-scoped-pdf-check
python3 scripts/acceptance_pdf_scoped_navigation.py \
  --published /tmp/ofdrw-scoped-pdf-check/published \
  --assets /tmp/ofdrw-scoped-pdf-check/assets \
  --work-dir /tmp/ofdrw-scoped-pdf-independent --dotnet-root "$DOTNET_ROOT"
```

DOTNET_ROOT须是实际SDK安装根；env42仅配置PATH时需显式指定。旧严格视觉失败、冷启动EROFS、受限HTML显示、平台/互操作与远端CI未知边界不变。
