# 轴向渐变不延伸与单向延伸

Current update209: local diagonal Extend0/1/2 is now supported; the historical
implementation scope and frozen failure results below describe increment168.
See docs/SVG-DIAGONAL-EXTENTS.md for the current bounded behavior.

自生成两页中文/英文表单，横轴/竖轴、正向/反向分别展示Extend=0/1/2/3，
含独立描边、模板、Composite、裁剪及剪切变换。`page-1.svg/png`为实际
SVG及librsvg预览，`source.pdf`保留两页源文字。

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

输出须不存在。非pad模式仅本地水平/垂直轴，允许完整对象仿射；本地斜轴
仍拒绝。严格像素对照仍有1/1/2通道、最大1差异，详见
[SVG-AXIAL-EXTENTS](../../../docs/SVG-AXIAL-EXTENTS.md)，不能当全视觉通过。

数据自生成，无业务资料；源码/自生成数据MIT。嵌入字体另适用OFL：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及根[NOTICE](../../../NOTICE)。未推送、未部署。
