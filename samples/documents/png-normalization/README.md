# 显式 PNG 规范化样例

`source-gray2-adam7.png`是原2位灰度tRNS失败输入，未修改。`normalized-gray2.png`是明确选择RGBA8的新资源，透明像素RGB也保留；不是改参考图或原失败已通过。
`normalized.ofd/pdf`为21个原始样本加第2个重复，共22页；`canvas.ofd/pdf`及`preview.png`为新资源与中文文字、模板、嵌套Composite组合的3页实用文档。

```sh
Ofdrw.Cli convert-images new.ofd source-gray2-adam7.png --normalize-png
Ofdrw.Cli convert-pdf new.ofd new.pdf
```

完整实际重放：`python -B tests/reference/png_normalization_probe.py --published <已发布CLI目录> --output <尚不存在的输出目录>`。
样例源及生成脚本MIT；中文字体来源/许可证见仓库`NOTICE`和`tests/Ofdrw.Tests/Fixtures/LicensedFonts`的OFL，不能泛化全部来源为单一许可。
本地测试不等于任意OFD查看器、所有Java/Pillow版本或全视觉通过。默认导入仍保留原PNG，原五项对比失败保留。
