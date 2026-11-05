# 中文两页表单适配纸张

`source.ofd`为带模板中文标题、描边矩形、2×2原始图片、书签/目录及第二页链接的80×60毫米非零原点样例。`fitted.ofd`等比放大居中到160×160毫米；`fitted.pdf`和`preview.png`由发布CLI生成。`plain.ofd`为测试工厂另建的无导航正文，用于当前不支持导航的SVG路径。

`cropped-source.svg`、`crop-fitted.svg`、对应`*-svg.png`原始失败像素及四个`isolated-*.svg`保留原RSVG145通道/max2失败的复现输入。后四个为独立手写SVG，仅图片与矩阵，没有OFD或导出器参与。原失败不改判通过。详见[功能范围与命令](../../../docs/PAGE-FIT.md)和[验证](../../../docs/verification/increment-226-page-fit.json)。

生成器为[PageFitTests.cs](../../../tests/Ofdrw.Tests/PageFitTests.cs)及[独立验收脚本](../../../scripts/acceptance_page_fit.py)。不依赖旧云盘。自有图形遵守仓库MIT，嵌入中文字体保留[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。不是OCR/脱敏样例。
