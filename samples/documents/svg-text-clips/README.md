# SVG 填充文字裁剪

`source.ofd` 两页中文文档使用字形作为图片、路径和文字的裁剪区域，组合模板、
嵌套 Composite、剪切、非零页原点、两种 TransFlag 和透明度。

`source.pdf`、`page-1.svg`、`native-1.png` 为实际输出。两页 SVG 与独立
FontTools/raw OFD 控制逐像素零差；原生/PDF 对独立 SVG 的四组零差检查仍失败，
最大通道差63，原门槛保留，不能称整体视觉通过。描边文字和 Boundary 文字
裁剪继续拒绝。

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

SVG 文字为轮廓，不是可选择文字；裁剪字形不加入可见源文字 metadata，
不代表 OCR、脱敏或可访问性标记。[详细合同与失败记录](../../../docs/SVG-TEXT-CLIPS.md)。

采用仓库原有 CJK OFL 字体子集，其[完整许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[版权声明](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[来源及派生记录](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)均保留。
字体不适用代码 MIT 许可。无浏览器/GUI 验收，未推送、未部署。
