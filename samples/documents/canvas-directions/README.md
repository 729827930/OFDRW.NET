# 中文四向文字样例

`directed.ofd`两页分别为正文及模板/Composite复用。4×4矩阵行是阅读方向0/90/180/270，列是字形方向0/90/180/270；字符为中文测试AB，字号3毫米、字距0.5毫米，中心对齐。PDF为真实转换，preview为原生320×320第一页。

复现：`Ofdrw.Cli create-directed-canvas new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf`，再`convert-pdf new.ofd new.pdf`。

字体及嵌入样例使用[OFL](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)和[来源](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。代码保留根LICENSE与NOTICE。仅标量方向/字距；不是完整竖排整形、OCR、脱敏或跨后端视觉等价。
