# 逐页交付源文字

`OfdReader.TraversePageContent(receiver, documentIndex, filter, limits)` 对指定文档
按1-based实际页序遍历，每个非空文字列表调用一次同步receiver；没有代码的页
跳过，含一个空字符串的列表仍交付。返回小型计数摘要，不额外积累全篇字符串。

```csharp
var result = reader.TraversePageContent(page =>
{
    foreach (var text in page.Items)
        Console.WriteLine($"{page.PageNumber}: {text}");
});
```

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-reader/.../ContentExtractor.java` 的 traverse/Receiver 先抽取一整页，
再在列表非空且receiver非null时调用。null receiver仍扫描；filter沿既有
ExtractorFilter：null返回值或全部UTF16单元<=U+0020的值跳过，其它原样保留。
本轮实际编译原类核对正常/过滤/空页/空代码回调的页号与原始UTF8内容。

范围为主页面及PageBlock内已支持的TextCode顺序；不展开模板、Composite、
注释，不重建视觉阅读顺序、字形、OCR或脱敏。编辑物化模板后，原模板文字
可能已成为主页面文字，随后遍历按**当前**页XML处理，不按历史来源排除。
这是有限文字投影，不是完整OFD图/未知元数据验证或全Java API等价。

## 生命周期、预算与错误

每页给出只读Items快照；receiver/filter是调用方信任的应用代码，不是沙箱。
整页准备成功才调用receiver，但其外部副作用不能回滚；后页、filter或receiver
抛错会终止，不返回完整摘要，之前已交付的页仍有效。receiver抛异常也计调用
次数；回调自行做一半工作再抛错的副作用不能撤回。回调Dispose reader同样终止。
同reader的遍历/带预算提取不能从这些回调重入，异常后守卫会复位；不提供线程安全。

TextTraversalLimits.MaxPages最多128；Extraction沿现有TextExtractionLimits，
其对象/代码/输出/工作限制作用于**整个遍历**，不是每页重置。页数和剩余128次
提取查询额度在首个receiver前准入；另限每reader64次遍历。既有reader全局对象、
代码、16MiB输出和16Mi工作等预算不提高，失败页已经消耗的费用仍计入。
精确耗尽工作后仍可处理不耗工作的空页，内部零剩余额度不扩大旧公开提取接口
MaxWork=0的拒绝范围。计费模型不等于任意调用方代码的执行时限或精确CPU次数。

此接口不额外保留全篇文本，但reader仍缓存ZIP、页面及资源模型，调用方还可能
保存Items，**不宣称恒定内存或全程无缓存**。旧ExtractPageContent构造/返回形状
及正常语义保留。只读签名声明不跟随目标，始终NOT_VERIFIED；受限权限沿现有
提取策略拒绝，不提供DRM或密码学验签。

## 渐进式CLI

```json
{"document":0,"limits":{"maxPages":128},"maxJsonBytes":8388608}
```

```sh
Ofdrw.Cli traverse-text input.ofd plan.json > pages.ndjson
```

plan最多64KiB，严格拒绝未知/重复字段。每个数据行kind=page，包含PageNumber、
DocumentIndex和Items；成功后额外kind=summary，含完整统计和NOT_VERIFIED。
每条JSON先完整序列化、检查累计MaxJsonBytes（最多8MiB），再输出一行LF；
字符串内部换行被JSON编码，不切断行边界。

**必须同时检查进程退出码和最终summary。** 失败可能保留先前完整page行，
不会输出成功summary；不能把这些前缀当作完整文档结果。底层stdout I/O失败
仍可能留下半行；shell重定向也可能在程序开始前创建/截空文件。这与旧
export-text的先整篇构建再写出语义不同，不改变旧命令。

## 保留的原Java前缀差异

本轮原始ns0控制失败记录保留。独立XML规范化证明ofd与alt前缀文档等价，
managed交付完全相同；明确编译的原PageBlockType.getInstance按getQualifiedName
仅识别`ofd:TextObject`/`TextObject`等分支，实测alt:TextObject返回null，该页
文字被漏读。**原Java替代前缀等价门槛仍为false**。这限于固定原类及已测控制，
不泛称所有Java/所有OFD，也不把前缀限制移入产品来凑过；原Cairo/Splash/TTF/
旋转等视觉失败与门槛亦不变。

[中文成功/部分失败样例](../samples/documents/text-traversal/README.md)。实际验证
还包括独立XML、旧文本导出原字节、可见模板存在而正文空页不交付、文档别名、
三页→四页编辑→七页合并、全部预算和异常路径、全新恢复及同环境发布字节复现。
Windows/macOS、GUI/HTML显示、PDF/UA、复杂整形和广泛互操作等未验/未完保留。
本轮不推送部署。
