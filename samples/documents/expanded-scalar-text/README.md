# 单个原文字符的多字形输出

自有MIT字体将A和非BMP字符U+20000展开为VV字形，OFD原文仍只保留A或𠀀一次。source.ofd/pdf是中文标题加八行文本的两页文档；edited.ofd旋转第一页；merged.ofd/pdf合并编辑文档与源第一页。minimal及supplementary是只含扩展文字的最小输入；flow.json是分页计划。

生成器为ExpandedScalarTextTests.Samples及tests/reference/generate_composition_fonts.py。中文字体[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)，许可汇总[NOTICE](../../../NOTICE)。[支持边界与复现](../../../docs/EXPANDED-SCALAR-TEXT.md)。普通VV对照仅由独立验收脚本在临时目录生成，不作为产品源文字。

```sh
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf
```
