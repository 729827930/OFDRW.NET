# 带内部链接的页面导出静态SVG

`SvgPageOptions.OmitObjectLinks` / CLI `--omit-object-links` 允许把带有**已验证内部CLICK/Goto链接**的页面导出为静态外观。它默认关闭，并独立于已有的 `OmitNavigation`（文档书签/目录）、`OmitAttachments` 和 `FlattenAnnotations`。链接省略不会修改源OFD，也不会执行跳转；生成SVG没有可点击链接或区域。

```csharp
using var source = OfdReader.Open("source.ofd");
SvgPageExporter.Write(source, 1, "page.svg", new(PixelsPerMillimeter: 2) {
    OmitNavigation = true,
    OmitObjectLinks = true
});
```

```sh
Ofdrw.Cli export-svg source.ofd 1 2 page.svg --omit-navigation --omit-object-links
```

只有对象链接、没有文档导航时只需 `--omit-object-links`。书签/目录、附件、注释仍需各自的明确选择；不能用一个选项默默丢弃所有文档上下文。旧构造器、解构、默认JSON和无链接页面的输出字节保持。

## 验证后省略

先用Reader验证当前页面的正文及一层模板引用实例：仅已实现的单个内部CLICK/Goto，支持默认Boundary和受限矩形Region。检查目标页面/书签、命名空间、位置、歧义、重复定义及预算；坏目标、未知/自动/外部动作、隐藏或不支持裁剪的链接保持拒绝。**不是忽略任意Actions的开关。**

输出时按“物理源路径 + 模板引用序号 + 对象ID”匹配验证结果。PageBlock叶子与重复模板分别计数，Composite或注释展开不能冒充已验证正文对象；重复消费或无法匹配的链接拒绝。处理只使用输出副本，源读者及部件不变。

SVG JSON metadata 新增 `OmittedObjectLinks`，仅记录 `Count`、`HostCount`、`TemplateInstanceCount`、`ExplicitRegionCount`。没有链接时不增加字段；不写入省略链接的目的地址、ID或书签名称。源文字/DocInfo原本可能包含相同字样，因此这**不是脱敏**或敏感信息清除承诺。

## 实测

[紧凑证据](verification/increment-227-svg-object-links.json)和[中文样例](../samples/documents/svg-object-links/README.md)：

- 1668项完整测试、7项专项及23项常规发布检查通过。
- 58次真实CLI，10个SVG页面及20个PDF页面经独立XML/pypdf检查；正常PDF仍保留源内部链接，文字不变。
- 原文档、旋转/纸幅适配/复制及合并文档，对照仅移除Actions的同正文输入：RSVG、原生、Cairo各10项，**30项同后端零差**。绘制XML除源metadata外也完全一致；不代表跨后端或全库视觉通过。
- 坏输入和重复CLI选项无输出；工作/输出预算失败保留调用方流位置与原字节，已有输出文件不覆盖。
- 主会话源码审查加独立工具核验，不声称另一个AI审查。226原RSVG裁剪145通道/max2等旧失败不重分类；本轮没有重复该隔离实验。

复现需按[环境说明](handoff/SETUP.md)禁用证书生成。原管理环境继续env42和已有CLI Home：

```sh
OFDRW_TEST_ASSET_DIR=/tmp/svg-link-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/svg-link-tests.xml --class SvgObjectLinkTests
python3 scripts/acceptance.py --work-dir /tmp/svg-link-published
python3 scripts/acceptance_svg_object_links.py --published /tmp/svg-link-published/published --assets /tmp/svg-link-assets --work-dir /tmp/svg-link-reference --dotnet-root "$DOTNET_ROOT"
```

脚本要求全新work-dir；Pillow/pypdf/librsvg/Cairo/Poppler仅为已有独立测试工具，不是产品依赖。没有浏览器或外部资源访问，不替代被阻止的HTML显示验收。

## 上游和未完成范围

固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的 `ofdrw-converter/.../export/SVGExporter.java` 与 `SVGMaker.makePage` 选择PageInfo、设置Batik画布并调用AWT绘制。此为静态外观范围的源码依据；显式省略和审计metadata是.NET适配，不宣称完整Batik、Java动作或交互转换等价。

任意外部/自动动作、复杂命中区域、可交互SVG、复杂脚本、签章和完整模块等价仍未支持；`NOT_VERIFIED`不等于密码学验签。冷启动EROFS、HTML管理员限制、远端CI未知及跨平台/GUI/PDFUA/广泛互操作未验保持。
