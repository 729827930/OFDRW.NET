# 中文定位下划线

`form.json/ofd/pdf`是真实2页固定栏位示例，含顶部/底部margin、混合字体大小/颜色、placeholder、负offset、自动/显式线宽及多行。两个native PNG为原生渲染。源文字不是OCR。
`retained-four-mm-multiline.json`是仍应拒绝的原4mm控制；没有改成通过。主样例中的5mm多行是另一个具有可表示行高的控制。

```sh
Ofdrw.Cli layout-rich form.json new.ofd <明确许可的OfdrwTestCJK-Regular.otf>
Ofdrw.Cli convert-pdf new.ofd new.pdf
```

实际重放：`python -B tests/reference/positioned_underline_probe.py --published <发布CLI目录> --output <尚不存在目录>`。
MIT源与生成样例；字体来源/许可见仓库`NOTICE`与`tests/Ofdrw.Tests/Fixtures/LicensedFonts`内OFL。原Java仅测试参考。
5个跨后端实心内部点零差不是全图验收；0.001mm仅几何核验。旧视觉失败、NOT_VERIFIED和平台/GUI未验保持。未推送部署。
