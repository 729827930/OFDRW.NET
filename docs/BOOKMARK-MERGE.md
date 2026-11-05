# 成套文档的书签命名空间合并

不同表单常有同名“首页／明细”书签。默认 `OfdMerger.Build` 继续拒绝跨来源冲突；显式 `BuildWithIdentityNamespaces` 允许完整保留各来源导航而不用删除目录。该政策不会自动用于普通 `merge-ofd` 或编辑器。

```csharp
var result = OfdMerger.BuildWithIdentityNamespaces(
    [new MergeSource(first), new MergeSource(second)],
    namespaceBookmarks: true, namespaceAttachments: true);
result.Package.Write("merged.ofd");
// result.Bookmarks / result.Attachments 为只读来源身份映射。
```

`namespaceBookmarks` 默认 true，`namespaceAttachments` 默认 false，各自独立；两个 false 与默认 Build 语义相同。已有 `BuildWithAttachmentNamespaces` 不变。可选 `metadata` 为明确输出快照；扩展源元数据仍要求调用方选择，不能静默混合。

CLI 使用已有 `merge-pages`，只新增严格 Boolean 属性 `namespaceBookmarks`：

```json
{"namespaceBookmarks":true,"namespaceAttachments":true,"selections":[{"source":2,"pages":[2,1]},{"source":1},{"source":2}]}
```

```sh
Ofdrw.Cli merge-pages plan.json merged.ofd first.ofd second.ofd
Ofdrw.Cli convert-pdf merged.ofd merged.pdf --embed-attachments
```

- 每个启用的书签都会改名为 `bookmark-{首次贡献的选择序号}-{声明序号}`，均从1开始，包括原来不冲突的名字，避免与随后输入或看似生成的原名碰撞。书签显示名因此会改变，原名在返回映射保留；目录显示标题、层次、Expanded 和 Count 保持。
- 同一 reader 对象与 document index 是同一作用域；重复选择只复制一次导航，目标绑定首个保留的页面实例。两个独立打开的 reader 即使字节相同，也属于不同来源。C# 空 Pages 表示不贡献页面；CLI 的空数组沿用“全部页”的原约定。
- 嵌套目录的 Bookmark 引用在原来源内改名；直接 Dest 仍走现有映射。页面及既有受支持模板链接先在来源解析，再重绑定为直接目的地，不能跨来源错误命中同名书签。名字映射中的 SourceIndex/DocumentIndex 为0起始；CLI 显示 Selection/Source/Document 为1起始。
- 不丢失导航来完成合并。未选中的目标页、源内重复名、悬空引用、签名/受限权限、未知动作/外部目标等仍拒绝。不执行 URI，不访问外部资源，不重写附件载荷里的业务引用，不恢复签章效力，也不是脱敏。
- 原上限不变：输出256书签、512目录节点、深度16、64KiB导航文字；Reader/merge 页、资源、节点、部件、链接和字节预算继续生效。返回前完成全包及链接验证。返回映射为脱离 reader 的只读集合；流写入遇I/O故障仍可能部分输出。

## 依据与验收

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：
`ofdrw-core/.../doc/bookmark/Bookmark.java` 声明名字和目的地；
`ofdrw-core/.../action/actionType/actionGoto/Bookmark.java` 明确引用文档书签名字。
`ofdrw-tool/.../merge/OFDMerger.java` 的 doMerge 迁移页、模板、资源和注释，没有这套命名空间政策。这里是明确的 .NET 组合能力，不宣称 Java 全模块等价。

[样例](../samples/documents/bookmark-merge/README.md)与[紧凑证据](verification/increment-221-bookmark-merge.json)均入库。独立脚本用标准 ZIP/XML 解析构造来源到输出页的预期映射、显式90度坐标公式，再用 pypdf 检查名字树、目录和链接的 PDF 页引用及坐标；原页/合并页分别在 Native 和 Cairo 作零差比较。PDF坐标按既有六位小数序列化检查，像素容差始终0。该验证不是跨后端像素相等或第二位AI审查；主会话另做源码/预算/异常路径复核。

```sh
# 按 SETUP 配置环境；源工程中须先 source /tmp/ofdrw-env42.sh
# DOTNET_ROOT 须显式设为实际安装根；env42只配置PATH，不保证设置该变量。
# 当前原环境为 /workspace/.toolchains/dotnet；其他机器使用自己的真实安装目录。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-bookmarks-check
python3 scripts/acceptance_bookmark_merge.py \
  --published /tmp/ofdrw-bookmarks-check/published \
  --assets /tmp/ofdrw-bookmarks-check/assets \
  --work-dir /tmp/ofdrw-bookmarks-independent \
  --dotnet-root "$DOTNET_ROOT"
```

完整纯.NET移植、复杂字体、密码学验签、完整OFD-A以及平台/互操作验收仍未完成。历史严格视觉失败不因本轮同后端控制通过而消失。
