# 同心径向渐变

自生成两页中英文OFD，包含零/非零内圆半径、3/16颜色节点、模板、嵌套
Composite、剪切变换、带孔裁剪及独立描边/填充透明度。`page-1.svg/png`
为实际SVG及librsvg预览；`source.pdf`保留源文字。

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

输出须不存在。仅Direct、同心圆、Extend=3、2..16不透明RGB8节点；
归一化后色节点间距小于1e-6时明确拒绝，不隐式合并或补色。
详见[SVG-RADIAL](../../../docs/SVG-RADIAL.md)。原PDF等视觉失败及未验平台保留。

数据自生成，无业务资料；源码/自生成数据MIT。嵌入字体另适用OFL：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及根[NOTICE](../../../NOTICE)。未推送、未部署。
