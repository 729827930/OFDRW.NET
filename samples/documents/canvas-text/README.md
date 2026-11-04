# 显式字体中文画布

两页真实文档包含Path、PNG、中文和`A<&>B`，固定非零视口、矩阵/透明度/clip；
页1正文、页2模板内同一矢量定义。preview.png是原生第一页。source.png自生成。

在仓库根目录，输出须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/canvas-text-published
dotnet /tmp/canvas-text-published/Ofdrw.Cli.dll create-text-canvas /tmp/canvas-text-new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf samples/documents/canvas-text/source.png
dotnet /tmp/canvas-text-published/Ofdrw.Cli.dll convert-pdf /tmp/canvas-text-new.ofd /tmp/canvas-text-new.pdf
```

[API与拒绝边界](../../../docs/CANVAS-TEXT.md)：显式独立字体、水平左对齐字源基线，
不是复杂整形、OCR、可见字形提取或脱敏。原生/Splash正文与模板像素零差；
Cairo原门槛仍失败2234通道/max148，根因未定，不宣称全视觉验收。
`tests/reference/canvas_text_probe.py --strict-visual`完整写报告后因此退出1。
该OFD/PDF也保留了失败原输入，无参考改写。不推送、不部署。

代码/自生成数据沿根[LICENSE](../../../LICENSE)与实际来源[NOTICE](../../../NOTICE)。
内嵌精简字体独立沿[OFL](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)和
[provenance](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
replay.json记录全部原始产物/字体SHA，不额外复制字体。
