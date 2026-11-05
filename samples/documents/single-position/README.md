# 中文表单单字形定位

两页包含中文模板页头、显式GPOS单字形+成对定位的AVA及0/90度字形。`source.ofd`为实际整形，`control.ofd`为独立手算的相同基线；PDF和原生预览由真实CLI输出。旋转、复制、合并验证见[范围](../../../docs/GPOS-SINGLE-POSITION.md)。

英文诊断字体由仓库MIT自有矩形字形生成，[生成器](../../../tests/reference/generate_single_position_fonts.py)可精确复现；不是外部字体数据。中文页头使用LayoutFont，保留[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)和[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。根LICENSE和NOTICE保持。

运行独立测试程序即可生成这两个OFD；然后运行验收脚本。原始测试输入和生成源都已入Git，不需要旧云盘。复杂脚本、上下文/marks/BiDi和全视觉等价未实现/未验。
