# 中文矢量画布

`canvas.ofd` 与 `canvas.pdf` 是自生成两页样例：非零位置画布、路径保存/恢复、
独立矩形、二次/三次曲线、固定视口裁切、127 对象 Alpha、非均匀/剪切描边与
90° 旋转。中文标题由固定文字 writer 生成，不意味着画布文字 API 已实现。

在仓库根运行，输出文件须尚不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/canvas-published
/tmp/canvas-published/Ofdrw.Cli create-vector-canvas /tmp/canvas-new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
/tmp/canvas-published/Ofdrw.Cli convert-pdf /tmp/canvas-new.ofd /tmp/canvas-new.pdf
/tmp/canvas-published/Ofdrw.Cli render /tmp/canvas-new.ofd 1 600 480 /tmp/canvas-new.png
```

无个人资料。文档/代码按根 [LICENSE](../../../LICENSE)，实际来源另见
[NOTICE](../../../NOTICE)。内嵌字体的独立许可与衍生来源见
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
可用 API、预算、裁切和上游差异见[画布说明](../../../docs/VECTOR-CANVAS.md)。
