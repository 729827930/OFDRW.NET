# 中文16位灰度TIFF样例

`source.ofd` 两页中文正文及两种16位灰度TIFF（大端MinIsWhite/水平预测、方向6），保留原TIFF资源；`edited.ofd` 旋转第一页，`merged.ofd` 组合旋转页和原第二页。PDF显示输出是sRGB8，不是16位无损输出。

生成入口 `Gray16TiffTests.Samples`，设置 `OFDRW_TEST_ASSET_DIR` 并运行独立测试程序；[功能与复现](../../../docs/TIFF-GRAY16.md)。独立libTIFF原样本、公式、pypdf和同后端显示控制验证，不依赖产品解码器生成预期。

内嵌字体来自 [OFL许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)；见 [NOTICE](../../../NOTICE)。自生成中文测试内容，无用户数据。

Pillow8份解码错误、36份直接RGBA零差失败及Java22份Predictor2拒绝均保留，参考探针exit1。不是全部参考/全视觉/完整TIFF通过。
