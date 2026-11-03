# 图片透明背景与中文 OFD

`source.png` 是自生成 6×2 RGBA 图片；`cleared.png` 使用上游兼容的去白阈值 50。
`images.ofd`、`images.pdf` 展示蓝底上的处理前后，以及同一处理图在模板中复用。
所有图像均无个人资料。中文标题使用随仓库许可测试字体已有字符。

上游的去白算法实际按 B/G/R 次序取灰度，阈值 50 保留红色、清除蓝色；不是
一般 RGB 灰度。蒙版方法忽略蒙版 alpha。支持范围和独立对照见
[说明](../../../docs/IMAGE-MASKS.md)。这不是电子签章或脱敏示例，OFD 中保留原图。

在仓库根运行，输出文件须尚不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/image-mask-published
/tmp/image-mask-published/Ofdrw.Cli image-clear-white samples/documents/image-mask/source.png /tmp/image-mask-cleared.png 50
/tmp/image-mask-published/Ofdrw.Cli create-image-mask-sample tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf /tmp/image-mask-new.ofd samples/documents/image-mask/source.png /tmp/image-mask-cleared.png
/tmp/image-mask-published/Ofdrw.Cli convert-pdf /tmp/image-mask-new.ofd /tmp/image-mask-new.pdf
/tmp/image-mask-published/Ofdrw.Cli render /tmp/image-mask-new.ofd 1 600 480 /tmp/image-mask-new.png
```

代码/文档及自生成图片按根 [LICENSE](../../../LICENSE)，实际来源另见
[NOTICE](../../../NOTICE)。内嵌字体独立许可与来源见
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
