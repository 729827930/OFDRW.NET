# 按页集搜索源文字

`OfdReader.FindSourceTextOnPages(keyword, pageNumbers, documentIndex, ...)` 在一份
指定文档的页集中搜索，返回实际页号、文字对象/Code身份、原UTF16位置及每个
完整Unicode scalar的源基线。null或空页集表示全页；其它选择是成员筛选，
按实际页号升序、去重，**不是请求顺序或重复页面输出**。

```csharp
var found = reader.FindSourceTextOnPages("测试", new[] { 3, 1, 3 });
// found.PageNumbers = [1, 3]; only successful complete-query results return
foreach (var match in found.Matches)
    Console.WriteLine($"{match.PageNumber}: {match.ObjectId}/{match.CodeIndex} @{match.Utf16Start}");
```

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-reader/.../keyword/KeywordExtractor.java` 先校验页码，再逐页检查成员，
null/空数组搜全页，重复选择只处理一次。本轮实际编译原类验证了完整包含关键字
控制的页集、顺序和数量。**没有比较或宣称其AWT字体矩形、跨Code拼接等价**。

## 精确范围

每个独立 TextCode 内采用既有 ordinal、区分大小写、非重叠匹配；不跨Code或
跨页拼接，不做归一化、字形/字体度量、词边界或模糊匹配。默认仅主页面及
PageBlock内已支持文字；可显式展开支持的模板/Composite实例，保留源路径、
实例、原对象ID和所有者/资源ID。注释不包含。

不设置假想大矩形，也不按PhysicalBox过滤源文字：隐藏、裁剪外、页外的合法
源基线仍可匹配。这些不是可见字形框、OCR、可见文字提取或脱敏结果。
源查询不是完整OFD图/格式验证，非文字或未知页级元数据不在搜索及验证范围。
已支持文字结构内不支持的属性/坐标等仍沿原拒绝规则；失败不返回部分匹配。
只读查询可读取有签名声明的源文字，但不跟随声明目标、不验签，状态始终
NOT_VERIFIED。受限Permissions沿现有提取策略拒绝，不提供DRM保证。

## 预算与失败

`SourcePageSearchLimits`：每次最多32个不同页面、128个输入选择条目、1024匹配、
2MiB匹配输出保留量和1M协调工作。超过32页的默认全页请求明确拒绝，调用方
须选择有界页集，不截断为前32页。重复页码同样计输入选择条目。

新reader级预算为64次查询、256次页访问、8192匹配、4M协调工作及8MiB匹配
输出保留量；协调工作是计费模型，不是精确CPU次数。每页仍共用既有源搜索、
区域提取、资源、展开及reader全局预算，没有提高原限制。匹配数组分配前做
聚合准入，早期已接受匹配和失败页的费用保留，不能通过故意失败绕过预算。
参数快照后完整校验所选页号，按页暂存，全部成功才返回只读结果。

`SourceTextMatch`、原区域搜索构造/签名和数据保持；原半开区域筛选未改变。
新结果的page list不是调用方列表的引用，不会修改其原顺序。

## CLI

```json
{"keyword":"测试","pages":[3,1,3],"document":0}
```

```sh
Ofdrw.Cli search-source-pages input.ofd plan.json > new-matches.json
```

plan最多64KiB，字段为keyword/pages/document/includeTemplatesAndComposites/limits；
未知/重复字段、坏Unicode、页码和预算明确拒绝。Pages可省略/null/空数组表示
全页，文档为0-based，页码为1-based。匹配保留量不是精确JSON或堆大小；CLI
另外先完整序列化，再检查2MiB实际JSON长度，成功才写stdout。失败stdout为空，
shell重定向本身仍可能先创建/截空目标文件；最终stdout I/O失败可能部分写入。

[可复现中文页集样例](../samples/documents/page-search/README.md)。实际验收包含
独立XML基线/偏移、旧区域JSON原SHA、隐藏/页外与PDF可见内容的区别、多文档别名、
模板/Composite、原Java页选择、异常/预算/后页失败、三页→四页编辑→七页合并。
原生/PDF能打开及局部功能通过不等于整体视觉通过。所有旧视觉失败/阈值、
复杂整形/密码学签章缺口、Windows/macOS、GUI、PDF/UA及广泛互操作未验保留。
本轮不推送部署。
