# 中文分组多笔画批注

两页中文表单，每个批注有四笔：透明填充、曲线、覆盖填充和隐藏路径。四个透明PageBlock构成分支/两层嵌套并含空页块；绘制按XML深度优先顺序。source.ofd/pdf为原文件；edited.ofd为二倍纸幅适配后90度旋转；merged.ofd/pdf再合并原第一页。

生成器：`GroupedPathCollectionTests.Samples`，基于已跟踪244中文源样例。嵌入字体遵守[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)及[NOTICE](../../../NOTICE)。全部内容自生成，不含用户业务资料。

```sh
Ofdrw.Cli inspect-annots source.ofd
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf --flatten-annotations
```

[范围与复现](../../../docs/GROUPED-PATH-ANNOTATIONS.md)。透明分组对照通过不代表244正文CTM原六项失败已解决，更不是完整批注或签章支持。
