# SVG 直线描边裁剪

两页中文表单包含模板、嵌套 Composite、端帽/接头、斜线和闭合环、透明渐变，
第二页增加反射/剪切和 TransFlag=false。`source.ofd` 使用纯描边裁剪，
`analytic-control.ofd` 使用独立解析填充多边形。`source.pdf`、两页 SVG 和
原生 PNG 是真实输出。

支持 M/S/L/C、Butt/Square、Miter/Bevel、正宽无虚线；同一 Clip 混合
描边与填充/文字、圆端帽、曲线、零宽或退化轮廓明确拒绝。

原生源/解析控制两页像素零差；独立原始 OFD/FontTools 控制 SVG 两页也零差。
但产品 SVG 对独立解析控制仍有148/118通道、max7的严格零差失败，
PDF 源对解析控制145/125通道、max7。原生/PDF 与独立 SVG 的跨后端比较
另有失败，不能称整体视觉通过。40万点独立几何命中采样一致只覆盖采样点，
不能替代连续几何证明或像素验收。原输入/原失败保留，门槛不变。

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

[详细范围及失败证据](../../../docs/SVG-STROKE-CLIPS.md)。采用仓库现有 CJK
OFL 字体子集，[完整许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)和
[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)保留，字体不适用代码 MIT。
无浏览器/GUI、跨平台或广泛互操作验收；未推送、未部署。
