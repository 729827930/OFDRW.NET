# 中文多页BMP导出

复用[原中文图文OFD](../positioned-images/form.ofd)及相邻许可证，不复制字体或源文档。
selected.zip为真实导出，包含清单和按2/1/2页序的三个BMP，90度旋转、1.5pixels/mm、
背景111F2F。replay.json绑定输入、选项和输出的SHA256/长度。

仓库根目录执行（使用新输出文件名）：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/bmp-published
dotnet /tmp/bmp-published/Ofdrw.Cli.dll export-bmp samples/documents/positioned-images/form.ofd /tmp/selected-bmp.zip --pages 2,1,2 --index-base sequence --ppm 1.5 --rotation 90 --background 111F2F
```

已有目标拒绝；BMP是图片，没有可搜索文字或签名认证，不是脱敏。
[完整支持边界](../../../docs/BMP-EXPORT.md)。新代码和说明沿根[LICENSE](../../../LICENSE)
及实际来源[NOTICE](../../../NOTICE)。原OFD字体继续按测试夹具的
[OFL](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)和
[provenance](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)保留；
没有引入系统字体、第三方运行时或新增字体文件。
