# 圆端帽零长线点标记

自生成两页中文/英文OFD，包含显式零长L线段、重复/重叠点、普通线段、
模板、Composite及剪切变换。`native-1.png`为真实原生预览，`page-1.svg`
和`source.pdf`为真实导出，PDF保留源文字。

```sh
Ofdrw.Cli render source.ofd 1 400 320 new.png
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli export-svg source.ofd 1 4 new.svg
```

输出须不存在。新原生能力仅正宽、实线、Round端帽、显式开放M/S+L同点
子路径；裸M、闭合、虚线、退化曲线等仍拒绝。含A的Path保守禁止此新点标记。
[范围及严格像素失败](../../../docs/POINT-MARKERS.md)：理想8x圆参考仍有
96通道/max8差异，不能把内部区域通过当成全视觉通过。

数据自生成，无业务资料；源码/自生成数据MIT。嵌入字体独立适用OFL：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及根[NOTICE](../../../NOTICE)。未推送、未部署。
