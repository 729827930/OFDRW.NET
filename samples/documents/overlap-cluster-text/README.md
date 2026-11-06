# 重叠源簇的多字形输出

自有字体将A分解为f/i/i/i，再把最后i与后续V重组为ffi；四个输出字形共同对应完整源文AV。source为中文标题加八行AV AV的两页文件；edited旋转第一页；merged合并编辑文档和源第一页。minimal含AV，supplementary含𠀀V；compressed是独立声明六个源字符AVAVAV映射为四个字形，不是字体整形生成的压缩结果。

OFD与PDF源文字只保留原文一次，不能按各输出字形重复源文。生成器OverlapClusterTextTests.Samples及tests/reference/generate_composition_fonts.py已跟踪。矩形字体自有MIT；中文字体[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)和[NOTICE](../../../NOTICE)。[支持边界与复现](../../../docs/OVERLAP-CLUSTER-TEXT.md)。

```sh
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf
```
