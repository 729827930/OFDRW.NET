# 中文固定图片表单

`form.json`、`logo.png`、`blue.png`、`photo.jpg` 与两页 `form.ofd`/`form.pdf`
均自生成，无个人资料。包括正文前后的固定图片、非等比尺寸、PNG 像素 alpha、
独立对象 alpha 127/255、覆盖顺序、页边距照片、显式分页和 alpha=0 全页图片。
也组合134轮的固定位置中文与页眉页脚。图片不推进正文，不是签章或脱敏。

在仓库根运行，输出文件须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/positioned-images-published
/tmp/positioned-images-published/Ofdrw.Cli layout-rich samples/documents/positioned-images/form.json /tmp/positioned-images-new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
/tmp/positioned-images-published/Ofdrw.Cli convert-pdf /tmp/positioned-images-new.ofd /tmp/positioned-images-new.pdf
/tmp/positioned-images-published/Ofdrw.Cli render /tmp/positioned-images-new.ofd 1 480 360 /tmp/positioned-images-new.png
```

file 相对当前工作目录，只打开指定文件；position 的四个毫米字段必需。
图片块排斥文字 style/spans/box/position。纯图片文档可以不提供字体；文字
仍必须明确指定字体，没有系统回退。只支持 PNG/JPEG 定位 asset；其他格式、
越页、极小数值舍入及无效/超预算输入会拒绝，不做隐式适配或裁剪。

[API 范围、上游依据与预算](../../../docs/POSITIONED-IMAGES.md)。这是有界布局
能力，不是全视觉或全模块验收。代码、文档和自生成图片按根
[LICENSE](../../../LICENSE)，实际来源另见 [NOTICE](../../../NOTICE)。
内嵌字体另遵守 [OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt) 和
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
