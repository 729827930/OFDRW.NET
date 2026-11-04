# 双向延伸轴向渐变

自生成两页中英文OFD，含3/16颜色节点、模板、嵌套Composite、剪切变换、
带孔裁剪和独立填充/描边透明度。`page-1.svg/png`为实际SVG及librsvg预览，
`source.pdf`仍保留可搜索的源文字。

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

输出须不存在。仅支持Direct RGB8、2..16不透明颜色节点及Extend=3，
其他延伸方式仍拒绝，不自动补色。详见[SVG-AXIAL](../../../docs/SVG-AXIAL.md)。
整体旧视觉失败和平台未验保留，未推送、未部署。

源数据自生成、无业务信息；源码/自生成数据MIT。嵌入字体独立适用OFL：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及根[NOTICE](../../../NOTICE)。
