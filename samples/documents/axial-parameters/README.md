# 可复用的轴向渐变参数

自生成两页中文/英文表单。`source.ofd`使用DrawParam/Relative、图层和Composite
继承轴向渐变，含显式stop颜色空间、独立透明度/描边、覆盖、模板与裁剪。
`control.ofd`使用既有内联Path颜色表达相同内容。实际PDF、两页SVG逐字节一致；
第一页native/Cairo源文档与对照零差，不代表全项目视觉通过。

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

输出须不存在。资源渐变仅Direct轴向RGB8填充；渐变描边、文字/图片渐变消费者
及资源径向/底纹仍明确拒绝。完整范围和旧失败见
[AXIAL-PARAMETERS](../../../docs/AXIAL-PARAMETERS.md)。

数据自生成，无业务资料；源码/自生成数据MIT。嵌入字体另适用OFL：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及根[NOTICE](../../../NOTICE)。未推送、未部署。
