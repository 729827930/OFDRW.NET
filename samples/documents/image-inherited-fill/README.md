# 渐变图层中的图片

自生成两页中文样例：`source.ofd`的图片与路径共用轴向渐变画笔，通过图层、
模板和嵌套Composite继承。图片仍使用原像素/alpha和自身Alpha，不受填充颜色
染色。`control.ofd`仅为图片显式指定透明的basic画笔覆盖，路径渐变保持不变。
含RGBA透明像素、裁剪及剪切变换；`source.pdf`两页，`native-1.png`为实际预览。

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

输出须不存在。第一页Native/Cairo源文档与对照零差，两页SVG和PDF字节一致；
这不是全库视觉通过。继承的渐变仍校验结构和stop引用，坏图片不会因填充Alpha0
而跳过。图片渐变着色、文字渐变等仍未实现，详见
[IMAGE-INHERITED-FILL](../../../docs/IMAGE-INHERITED-FILL.md)。

数据自生成，无业务资料；源码/自生成数据MIT。嵌入字体另适用OFL：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及根[NOTICE](../../../NOTICE)。未推送、未部署。
