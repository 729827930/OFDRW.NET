# 中文流式图片表单

两页自生成 OFD/PDF，正文、页眉页脚与显式尺寸居中/靠右图片组合。
图片块推进正文，第二张图片按手动分页到第二页；不是签章、OCR或脱敏。
复用现有 `positioned-images` 的 logo/photo，不重复保存字体或大归档。
`preview.png` 为实际原生第一页预览，`replay.json` 保存固定产物校验。

在仓库根运行，输出文件须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/flow-images-published
/tmp/flow-images-published/Ofdrw.Cli layout-rich samples/documents/flow-images/form.json /tmp/flow-images-new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
/tmp/flow-images-published/Ofdrw.Cli convert-pdf /tmp/flow-images-new.ofd /tmp/flow-images-new.pdf
/tmp/flow-images-published/Ofdrw.Cli render /tmp/flow-images-new.ofd 1 480 360 /tmp/flow-images-new.png
```

file 相对当前工作目录。需原样保留已有 logo/photo；纯图片不需要字体。
[API/上游/限制](../../../docs/FLOW-IMAGES.md)。源码、说明及自生成图片遵守根
[LICENSE](../../../LICENSE)；实际第三方来源见 [NOTICE](../../../NOTICE)。
内嵌字体遵守实际 [OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt) 和
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
