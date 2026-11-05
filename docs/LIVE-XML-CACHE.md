# 显式活 XML 缓存与局部刷新

`OfdPackageBuilder.OpenXmlCache()` 为现有有界包草稿提供活 XML 编辑会话。同一路径的 `GetXml` 返回同一 `XDocument`，修改后可以刷新一个部件、指定目录子树或整批提交到草稿内存。已有 `ReadXml`/`PutXml` 继续使用独立快照，不会因新增缓存而暗中改变行为。

```csharp
using var reader = OfdReader.Open("unsigned-unrestricted.ofd");
var draft = reader.CreatePackageDraft(); // 仍拒绝签名、保护声明和受限权限
using (var cache = draft.OpenXmlCache())
{
    var document = cache.GetXml("OFD.xml");
    document.Descendants(OfdXml.Namespace + "Title").Single().Value = "修订标题";
    var result = cache.FlushPart("OFD.xml");
    // result.ChangedParts / BytesCommitted 只计实际提交的 XML。
}
draft.Flush("new.ofd"); // 单独输出完整包；缓存刷新本身不做文件I/O
```

## 行为和失败边界

- 只打开已有部件，路径必须是大小写敏感的规范包路径，最多4096字符；不接受绝对路径、上溯、URI或无效UTF-16，不提取到文件系统。
- 缓存按受限序列化结果比较变化。只读打开、改动后恢复原值等未产生序列化变化的操作，保留原部件**完整字节**，包括原声明、引号、空白和换行；变化部件才用安全UTF-8序列化写回。
- `FlushPart(path)` 只刷新已经缓存的指定部件；其他待修改对象保持待提交。`Flush()` 先序列化和校验全部选中对象以及候选草稿，全部成功后才提交。非法XML、预算或冲突失败不部分修改草稿，也不推进缓存基线；调用方仍可修正待提交对象。
- 源部件被 `PutPart`/`PutXml`、其他缓存或删除再添加操作替换后，即使内容碰巧相同也报告冲突，不静默覆盖。`Discard(path)` 只忘记该缓存；重新 `GetXml` 才明确读取当前草稿。旧返回对象不再参与此会话。
- `Dispose()` 丢弃待提交变化，不自动刷新。草稿 `Write/Flush` 也不会自动包含尚未刷新缓存的内容。缓存与草稿是单线程API，不提供并发编辑或锁；调用方不得在刷新时并行修改对象。
- 最多128个缓存部件，缓存序列化总额16MiB，累计准入解析的输入64MiB。`InputBytesRead` 是准入部件长度计费（包括失败解析/序列化），不是精确底层流实际读取量；命中缓存不重复计费，Discard不重置累计预算。
- 既有每XML4MiB字符、100000节点/属性计数、256深度、禁止DTD/外部解析规则，以及草稿16MiB/部件、64MiB/总额、路径/条目等上限继续生效。整批刷新临时保存有界XML候选，其他二进制仅共享私有不可变数组；不是恒定内存或磁盘增量ZIP写入。
- 原始包 API 不验证完整OFD图，不修复ID/资源引用、文档身份、业务语义或签章。OFD调用方先用受保护的 `CreatePackageDraft`，再对修改后的语义做实际验证。SHA256只比较缓存模型，不是验签、认证或文档安全检查。文件写出需要可信父目录，目标流I/O失败仍可能部分输出。

## CLI与复现

已有自生成示例命令新增 `--cached-xml`；它演示活缓存更新标题、只读打开页面和丢弃未刷新的后续变化，输出应与原快照示例逐字节一致。这是示例入口，不是通用不受限的XML编辑CLI。

```sh
Ofdrw.Cli create-container-sample caller-licensed-cjk.otf cached.ofd --cached-xml
Ofdrw.Cli create-container-sample caller-licensed-cjk.otf snapshot.ofd
```

[中文样例](../samples/documents/xml-cache/README.md)另外实际修改标题、正文和字号，再做PDF/原生/旋转/合并。独立脚本从原包用Python XML构造预期修改，逐部件检查未变字节，用pypdf检查正文，以Native/Cairo分别比较控制页，像素容差0。独立工具核验和主会话源码审查不等于第二位AI审核；不重分类旧视觉失败。

```sh
# 按SETUP禁用证书生成；原环境使用env42及既有CLI Home。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-cache-check
# DOTNET_ROOT须是实际安装根；env42配置PATH不保证设置该变量。
python3 scripts/acceptance_xml_cache.py \
  --published /tmp/ofdrw-cache-check/published \
  --assets /tmp/ofdrw-cache-check/assets \
  --work-dir /tmp/ofdrw-cache-independent --dotnet-root "$DOTNET_ROOT" \
  --font tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
```

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-pkg/.../container/VirtualContainer.java`：`getObj`缓存同一对象，`fileSrcHash/fileChanged`避免只读加载导致格式改写，`flushFileByName`和`flush`刷新单文件/全部缓存。这里实现的是内存草稿上的显式有界适配：整批校验后提交、源替换冲突检测、Dispose不写入为明确.NET策略；不是Java文件系统容器、父子对象身份或完整缓存/API等价。

229新增 `FlushDirectory(location)`：递归选中现有目录的缓存条目，目录外待编辑模型隔离，整批校验后提交；完整语义及复现见[目录刷新](DIRECTORY-XML-FLUSH.md)。
