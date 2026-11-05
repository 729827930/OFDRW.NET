# 按目录原子刷新活 XML 缓存

`OfdPackageBuilder.XmlCache.FlushDirectory(location)` 刷新指定目录及其全部后代中**已经打开的缓存 XML**。多文档包可以先提交一个文档的页面或资源，其他文档和包根元数据的待编辑内容继续保留在缓存中。

```csharp
using var reader = OfdReader.Open("unsigned-unrestricted.ofd");
var draft = reader.CreatePackageDraft();
using var cache = draft.OpenXmlCache();
var page = cache.GetXml("Doc_0/Pages/Page_0/Content.xml");
// 按实际文档语义修改 page；原始 XML 编辑不会自动修复布局或引用。
var changed = cache.FlushDirectory("Doc_0/Pages");
draft.Flush("new.ofd");
```

- 目录是大小写敏感的规范包相对路径，`Doc` 不匹配 `Doc2` 或 `doc`。不接受绝对路径、尾斜杠、上溯、URI、无效 UTF-16。空字符串表示根目录，行为与 `Flush()` 的选择范围一致。
- 目录必须实际存在（含显式空目录）。不存在、已移除目录或文件路径抛异常。存在但没有缓存条目的目录返回空结果；不会扫描、解析或加载未缓存 XML。
- 选中目录内的源替换/删除冲突、DTD、非法 XML 或预算失败，使整个本次提交失败；草稿和缓存基线不部分推进。修正或显式 Discard 后可以重试。
- 目录外缓存的非法 XML、源冲突和待编辑内容不参与这次序列化/冲突检查，但**整个草稿的合法性和预算**仍必须满足。目录外缓存已提交的序列化占用仍计入全局 16 MiB 上限，不能用反复分目录刷新绕过限额。
- 返回值只列实际变化部件及提交字节。未变化 XML 保留原始词法字节；同路径 `XDocument` 身份保留。不会自动 Discard、Flush 到文件或在 Dispose 时提交。
- 128 缓存部件、64 MiB 累计输入、4 MiB XML 字符、深度/节点及既有草稿预算不变。单线程 API；不是线程安全事务、恒定内存、磁盘局部 ZIP 写入、自动资源图修复或签名保留。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-pkg/src/main/java/org/ofdrw/pkg/container/VirtualContainer.java` 中，`flushContainerByName` 调用选中缓存容器的递归 `flush`。本功能移植其**选中子树刷新**语义；上游刷新到文件系统并清空相关缓存，这里显式保留现有内存草稿、活对象身份和先整批验证后提交策略。不存在目录的异常策略也不同，不能宣称完整 Java 容器等价。

## 验证与复现

[中文双文档样例](../samples/documents/directory-flush/README.md)含两份各两页文档。第一份两页字号与 DeltaX 同步修改；第二份故意留有未完成 DTD 模型，根标题也待提交。仅刷新 `First` 后原始根和第二文档全部字节不变，整批刷新仍拒绝。实际输出继续做 PDF、原生图像、旋转编辑和合并。

```sh
# 原环境 source /tmp/ofdrw-env42.sh；其他环境按交接 SETUP。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
OFDRW_TEST_ASSET_DIR=/tmp/ofdrw-directory-assets dotnet run \
  --project tests/Ofdrw.Tests -c Release -- /tmp/ofdrw-directory-tests.xml \
  --class XmlDirectoryFlushTests
# 普通完整验收生成发布程序及上述资产，work-dir 必须不存在。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-directory-acceptance
python3 scripts/acceptance_xml_directory_flush.py \
  --published /tmp/ofdrw-directory-acceptance/published \
  --assets /tmp/ofdrw-directory-acceptance/assets \
  --work-dir /tmp/ofdrw-directory-independent \
  --dotnet-root /absolute/path/to/installed/dotnet
```

独立脚本用 Python ZIP/XML 从原包生成预期，核对变更范围和全部未变部件；pypdf 检查实际 PDF 页数与中文正文；Pillow 比较 Native/Cairo **各自同后端**的零差控制。不是跨后端全视觉相等，也不是另一位 AI 审核。真实结果与工具版本见[紧凑证据](verification/increment-229-directory-flush.json)。旧失败、NOT_VERIFIED、冷启动、平台、HTML 与 CI 未验边界保持。
