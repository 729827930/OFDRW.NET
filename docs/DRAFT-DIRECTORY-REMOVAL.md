# 从包草稿删除目录子树

`OfdPackageBuilder.MutableDirectory.RemoveDirectory(name)` 删除一个已存在的直接子目录及全部后代文件、显式空目录。适用于调用者已经确认不再需要的临时或废弃资源子树。仅修改有界包草稿内存，不删除操作系统目录。

```csharp
using var reader = OfdReader.Open("source.ofd");
var draft = reader.CreatePackageDraft(); // 现有带签/权限声明拒绝规则保持
var removed = draft.GetMutableDirectory().RemoveDirectory("废弃资源");
draft.Flush("new.ofd"); // 新输出；原输入保持
```

CLI：

```bash
Ofdrw.Cli remove-draft-directory source.ofd "" 废弃资源 new.ofd
```

- 名称必须是直接子目录，不接受根、路径、`.`/`..`、分隔符、非法 ZIP 名称或文件名。不存在则抛异常，不静默成功。路径区分大小写，`资源` 不匹配 `资源2`。
- 同时支持推导目录和显式目录；显式父目录保留，无剩余部件的推导祖先可以消失。所有原草稿的预算/结构校验在删除前完成；不能用此 API 修复一个已经超过预算或存在碰撞的草稿。
- 报告给出 ordinal 排序的删除文件、删除显式目录，以及未压缩文件字节总量。推导目录没有独立 ZIP 条目，不重复计数；字节数不是磁盘/内存实际回收量。
- 返回集合只读、不会随后续草稿更改。既有目录句柄是借用的路径地址；删除后访问失败，同路径重新创建后可重新使用该地址，不是有世代身份的容器缓存。
- 不触发任何 XML 自动刷新。缓存的删除/替换来源会保持冲突，整批刷新失败前不提交其他修改；其他目录可显式单独刷新。即使同路径写入相同字节，旧缓存也不能复活，须 `Discard` 后重新读取。
- 所有校验、筛选和报告分配在删除前完成；保持原单线程要求及流输入回调禁止修改的守卫。不提供并发事务或异常进程中止恢复保证。
- **不修复 OFD 引用。** 删除正文引用的 Pages/Res 等目录可能产生无效文档；CLI 明确输出 `arbitraryOFDGraphValidated=false`、`referencesRepaired=false`。这是低级包 API，不是页删除、资源垃圾收集、脱敏或安全擦除。旧输入、Git、缓存或其他引用仍可能持有字节。
- 原16MiB/部件、64MiB/草稿、10000条目及名称/节点/前缀预算不变，仍是内存草稿。`Flush(Stream)` I/O错误仍可能留下部分输出；不是流事务或完整Java容器等价。

## 上游依据和明确差别

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-pkg/src/main/java/org/ofdrw/pkg/container/VirtualContainer.java:675`，`clean()` 删除该容器的整个磁盘目录，随后清空本容器文件/目录缓存，异常打印并吞掉。

本实现把有用的“整个子树移除”能力适配为直接子目录、有预算的纯 .NET 内存操作，显式报告失败；不执行磁盘删除，不吞异常，也不自动改变独立 XML 会话。以上差异刻意公开，不能将名称/行为映射提升为完整等价。

## 验证与复现

- `DraftDirectoryRemovalTests`：目录范围、空/推导目录、原子拒绝、缓存来源冲突、预算及回调守卫，中文两页OFD读写、PDF、原生预览、编辑/合并。
- `scripts/acceptance_directory_removal.py`：Python标准库ZIP独立子树过滤，逐部件检查剩余原字节；全新发布CLI复现，坏路径/带签声明/已有输出拒绝，删除必需目录不冒称有效；pypdf文字及同后端Native/Cairo零差控制。
- [紧凑结果](verification/increment-240-directory-removal.json)、[中文样例](../samples/documents/directory-removal/README.md)。独立工具对照与主会话源码审查，不是第二AI审查。
- 原239发现的旧77 planar PDF字节不等继续保留，未改变冻结参考，不能据此宣称全部旧PDF或整体视觉通过。其他旧失败、冷启动/Windows/macOS/GUI/PDFUA/广泛互操作未验仍见 [KNOWN-ISSUES](handoff/KNOWN-ISSUES.md)。
