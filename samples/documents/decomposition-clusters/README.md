# 中文原文保留与字形分解重组

252新增[单标量名义多字形输出](../../../docs/EXPANDED-SCALAR-TEXT.md)，下文保留251样例的历史范围。

中文标题加八行Latin文本构成多页源文件。自有字体将A分解为f/i，再重组为ffi字形；源文仍是AA/AV，而不是ffi或重复的原文。source.ofd/pdf为源；edited.ofd旋转第一页；merged.ofd/pdf合并编辑文档与原第一页。只演示最终单字形簇可以输出的路径，最终多字形簇仍明确拒绝。

生成器DecompositionClusterTests.Samples与tests/reference/generate_composition_fonts.py均在Git中。矩形字体自生成MIT；中文字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)及[NOTICE](../../../NOTICE)。[真实边界及复现](../../../docs/DECOMPOSITION-CLUSTERS.md)。

```sh
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf
```
