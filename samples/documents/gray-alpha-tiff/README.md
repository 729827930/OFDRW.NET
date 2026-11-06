# 中文灰度透明TIFF

两页中文表单嵌入独立生成的7×5灰度透明TIFF，覆盖Deflate预测和方向6。source.ofd/pdf为原样例；edited.ofd旋转第一页90度；merged.ofd/pdf合并编辑第一页与原第二页。生成器GrayAlphaTiffTests.Samples及tests/reference/generate_gray_alpha_tiff.py均在仓库；数据自生成，字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)和[NOTICE](../../../NOTICE)。

```sh
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf
```

[支持范围及复现](../../../docs/TIFF-GRAY-ALPHA.md)。Pillow原始码值与线性显示转换的严格比较仍失败，未放宽阈值。
