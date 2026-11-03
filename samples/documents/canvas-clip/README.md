# 中文多边形裁剪

`clipped.ofd` 与 `clipped.pdf` 是自生成三页样例：非零画布位置、捕获后变换、
非重叠裁剪区域替换、保存恢复、剪切绘制矩阵、反向轮廓孔洞及模板复用。
中文标题由固定文字 writer 生成，使用测试字体已包含的字符，不意味着画布文字
API 或任意中文字体已支持。Clip 仅直线 NonZero 多边形，OFD 1.2 显式
TransFlag=false；不是原 Java 逆矩阵/Path Boundary wire 的完全移植。

在仓库根运行，输出文件须尚不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/clipped-published
/tmp/clipped-published/Ofdrw.Cli create-clipped-canvas /tmp/clipped-new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
/tmp/clipped-published/Ofdrw.Cli convert-pdf /tmp/clipped-new.ofd /tmp/clipped-new.pdf
/tmp/clipped-published/Ofdrw.Cli render /tmp/clipped-new.ofd 1 600 480 /tmp/clipped-new.png
```

无个人资料。代码/文档按根 [LICENSE](../../../LICENSE)，实际来源另见
[NOTICE](../../../NOTICE)。内嵌字体独立许可与衍生来源见
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
支持范围、预算和原 Java 差异见[画布说明](../../../docs/VECTOR-CANVAS.md)。
