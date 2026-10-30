# 中文表格中的静态 GIF

自生成单帧透明图标，无个人数据。source 是自动分页的4页中文图文表格；edited 复制并旋转一页后5页；merged 合并后9页。图片原始GIF字节留在OFD，PDF使用真实RGB图像和透明遮罩，文字继续可检索。preview.png 是第一页原生显示。

从仓库根目录，按根README构建、测试并发布CLI后，在新目录复现：

```sh
python3 scripts/replay_gif_sample.py --published /absolute/published --dotnet-root /absolute/dotnet-runtime-root --work-dir /absolute/new-work
```

脚本运行 replay.json 的9条真实CLI命令并核对9个输出的原始SHA256。包含 decode-gif、既有 layout-table --image、PDF、原生显示、页编辑、合并和区域源文字读取。logo.gif、input.json、edit.json 均随样例提供。图标是手写像素/LZW的MIT测试资产；CJK字体使用 tests/Ofdrw.Tests/Fixtures/LayoutFont 中已核实的Adobe来源OFL1.1派生字体，无系统字体替代。

仅支持完整画布的一个调色板图像，含透明度/局部调色板/交错与有界LZW；动画、局部画布、非方形像素、交互控制、应用及纯文本扩展明确拒绝，不取首帧伪成功。GIF注释仍不支持。部分合法小尺寸交错GIF在JDK ImageIO中与手算/Pillow/.NET不同，原失败保留；不承诺全GIF/上游/查看器兼容，GUI点击、Windows/macOS未验。源文字读取不是OCR或脱敏。

许可：[项目MIT](../../../LICENSE)、[实际NOTICE](../../../NOTICE)、[字体OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[字体版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)。Graphics Interchange Format及GIF服务标记归CompuServe Incorporated所有。范围及保留失败见 [INCREMENT-68](../../../docs/INCREMENT-68.md)。
