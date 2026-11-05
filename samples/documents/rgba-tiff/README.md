# 中文透明TIFF表单

两页虚构中文表单，包含RGBA TIFF分平面Deflate预测及方向6图片。透明值包含0、1、64、128、180、254、255，保留零alpha的RGB码值。`source.pdf`可直接检查；`edited.ofd`旋转第一页，`merged.ofd/pdf`合并旋转第一页和原第二页。

`RgbaTiffTests.Samples`从入库的[TIFF夹具](../../../tests/Ofdrw.Tests/Fixtures/RgbaTiff/README.md)重建这些文件。可用 `Ofdrw.Cli convert-pdf source.ofd rebuilt.pdf` 重建PDF，输出必须不存在。普通图片导入用 `convert-images output.ofd rgba.tif`；多页明确加 `--expand-tiff-pages`。

合成图案和文本为本项目MIT；中文内嵌字体另适用[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。没有真实业务数据。

[支持范围](../../../docs/TIFF-RGBA.md)、[独立验证](../../../docs/verification/increment-239-rgba-tiff.json)。不是预乘alpha、任意TIFF或跨后端全视觉通过。
