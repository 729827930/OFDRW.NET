# 一簇多字形：字体层与安全输出边界

253更新：[不等计数多源簇输出](OVERLAP-CLUSTER-TEXT.md)已贯通；等计数歧义及非名义定位守卫保持。下文保留原阶段范围。

252更新：[单标量多字形输出](EXPANDED-SCALAR-TEXT.md)已接通Writer/Flow/PDF及保守源查询；下文是原阶段历史范围，不能覆盖最新支持。

`ShapeSimpleHorizontal`现在接受选中ccmp/liga特性中的GSUB MultipleSubst类型2格式1及类型7扩展封装，单次替换1–256个字形。插入的字形不会在同一查找中被递归重套规则。类型2零字形删除仍拒绝，整体输出最多16384字形；扩展、数组复制、列表移位、重组和簇范围归并均计算查找工作量，原默认/调用者上限不变。上下文、附标、BiDi和复杂脚本仍不支持。

`ShapedRun.Clusters`是只读的有序原文簇列表，每项含Utf16Start/Utf16Length、GlyphStart/GlyphCount和Advance。`Glyphs`保留逐字形信息，多个字形可以共享同一个完整原文范围，不能按每个字形重复拼接源文。部分重组时，所有相交的源范围会归并并传播给剩余同簇字形；完全重组回单字形时，源范围按并集保留，不再把同一源字的长度重复相加。非BMP原文以UTF16索引保留，格式错误和拆分代理项拒绝。

**这一步没有宣称完整一对多OFD输出。** 最终仍有多个字形的簇可由字体API及CLI `font-probe --shape`返回，但Writer在发布图形ID之前、Flow在生成轮廓/行对象之前明确拒绝。现有`TextGlyphMappings`仅接受受限的一对一批量映射或多码单字形映射，未放宽其拒绝。分解后重新组合为单字形的结果已贯通固定文字、段落、PDF、原生/SVG和编辑合并，原文只写一次。这是簇模型的基础推进，后续还需设计和验证count-changing多字形的坐标、ActualText及源搜索表示。

旧249针对类型2的“不支持”断言改为验证两个输出字形共享一个完整源簇；原记录不改写。新增Writer/Flow明确拒绝和失败后源状态/ID保持检查，未用重复原文换取渲染通过。旧默认视觉、HarfBuzz kern、LittleCMS、参考解码及77PDF字节失败继续继承。

固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的字体/布局模块依赖Java字体设施，本轮补齐的是显式纯.NET简单整形后端，不称Java完整等价。GSUB类型2依据[OpenType MultipleSubst定义](https://learn.microsoft.com/en-us/typography/opentype/spec/gsub#lookup-type-2-multiple-substitution-subtable)；参考检查用HarfBuzz字形/簇/advance/offset、FontTools度量和自生成MIT字体。Unicode归一化、字体回退、系统发现与完整OpenType仍未实现。

```sh
# SDK环境按HANDOFF；原工作区env42、已有Home、禁证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-cluster-acceptance
python3 scripts/acceptance_decomposition_clusters.py --published /tmp/ofdrw-cluster-acceptance/published \
 --assets /tmp/ofdrw-cluster-acceptance/assets --work-dir /tmp/ofdrw-cluster-reference \
 --dotnet-root /absolute/path/to/dotnet-sdk
```

独立探针核对重复输出、部分/完整重组及非BMP源簇；实际中文多页样例只验证最终单字形簇的可输出路径，不能把它扩大为所有分解均可渲染。没有第二AI审查；主执行者源码审查加独立外部引擎核验。平台/冷启动/受限HTML/CI/PDFUA/广泛互操作未验，NOT_VERIFIED不是验签。

[中文样例](../samples/documents/decomposition-clusters/README.md) · [验证](verification/increment-251-decomposition-clusters.json)

## 下一步核心链路

先设计TextGlyphMappings中count-changing簇的类型和坐标含义，保留旧Read的一对一/多码单字形契约及原拒绝；再贯通PdfText、PageRasterizer与SvgPageExporter三个消费者，确保多字形原文仅计一次。随后改Writer输出和Flow原子簇换行，验证ActualText/PDF复制搜索与Reader源文字搜索。不能仅取消本轮两个guard便宣称多字形可输出。
