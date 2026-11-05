# 中文 PNG ICC 色彩表单

自生成 RGB 矩阵/TRC 线性配置，ICC意图1；3×2透明图片用于模板、正文和批注。`source.ofd`保留嵌入配置，`control.ofd`使用预先转换的无ICC像素；edited增加复制/旋转，merged选择页面合并。测试由`PngIccTests`重建。无真实业务数据，不是脱敏功能。

`cases.json`列出23种索引/RGB/RGBA、Adam7/普通输入；bare为源样本，converted为产品转换结果。`reference/`保留10个LittleCMS2.19原零差失败的双方PNG，最大通道差1，不能称通过。其余13例通过。独立解析公式控制仅覆盖这个线性sRGB配置，不证明所有ICC。原生/RSVG/Cairo的30组同后端控制零差，非跨后端等价。

图片和配置为项目自编MIT；内嵌中文字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)及[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。[范围与命令](../../../docs/PNG-ICC.md)、[完整判定](../../../docs/verification/increment-234-png-icc.json)。
