# 中文页眉与CCMP字形组合

源OFD是中文标题和八行显式整形Latin文本构成的多页文件；自有矩形字体先将A替换为V，再将VV连为ffi字形，原文AA/AV仍可搜索。edited.ofd旋转第一页；merged.ofd/pdf合并编辑文档和原第一页；source.pdf为源文件。生成器CompositionShapingTests.Samples及tests/reference/generate_composition_fonts.py均在Git中。

内容/矩形字形自生成MIT许可，中文字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)及[NOTICE](../../../NOTICE)。不是生产字体的复杂整形验收。[范围及复现](../../../docs/CCMP-SHAPING.md)。

```sh
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf
```
