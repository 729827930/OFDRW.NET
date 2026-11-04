# 可复用径向渐变样例

`source.ofd` 是两页中文文档，径向填充来自图层、Relative 和 Composite 参数；
`control.ofd` 将同一填充写在原先已支持的内联 Path 中。包含模板、嵌套矢量、
仿射变换、裁剪、独立透明度及显式纯色覆盖。

`source.pdf`、`page-1.svg`、`native-1.png` 是实际转换结果。源定义仅支持有界
Direct 同心圆渐变；对象变换可使其显示成椭圆。文字、图片、描边的径向填充
和非同心、偏心、Repeat 定义仍拒绝。不是全部渐变或全库视觉验收。

在已发布 CLI 目录执行：

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 new.png
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
```

字体使用原有 CJK OFL 子集，完整[OFL许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)和
[派生记录](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)随源码保留，
不适用代码的 MIT 许可。样例文档与测试为项目原创。

[实现及验收边界](../../../docs/RADIAL-PARAMETERS.md)。未推送、未部署；旧视觉失败
及 GUI/HTML 等未验证范围继续保留。
