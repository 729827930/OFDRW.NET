# XYZ 缺省坐标内部跳转

两页中文 OFD 使用世界页框(-10,-20,100,80)，分别演示两轴缺省、只声明Top、
只声明Left、缩放保留及显式缩放、目录、书签、正文内部链接和模板。
`source.ofd` 保留坐标省略；`explicit-zero-control.ofd` 显式填写0；
`body-control.ofd` 无导航，用于检查正文不变。`source.pdf`、两页原生 PNG 为实测输出。

缺省轴按 OFD 世界坐标0处理，PDF 两轴输出数值；它不代表保留 PDF 当前坐标。
缺省点不在目标页物理/应用区域时拒绝，不钳位。页面编辑/合并后先映射有效点，
再显式写出坐标。不执行动作，不访问外链。

```sh
Ofdrw.Cli inspect-navigation source.ofd
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli convert-pdf source.ofd selected.pdf --pages 2,1,2
```

源/显式0的PDF字节一致。原生及Cairo正文对照两页共4项像素零差；
真实CLI另外验证模板复用、旋转/复制/合并与指定页序，独立pypdf核对75个目标。
这不是 GUI 点击、跨后端或完整视觉验收；旧视觉失败原门槛保留。

[详细范围](../../../docs/XYZ-DEFAULT-AXES.md)。采用现有 CJK OFL 子集，
[许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)保留，字体不适用代码 MIT。
未推送、未部署。
