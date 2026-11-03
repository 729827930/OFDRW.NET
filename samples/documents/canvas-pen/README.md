# 中文矢量画笔样例

自生成两页 `canvas.ofd` / `canvas.pdf`，无个人资料。包括 Butt/Round/Square、
Miter/Round/Bevel、斜接截断、负相位、奇数虚线、保存/恢复和剪切下的源空间笔。

在仓库根运行，输出文件须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/canvas-pen-published
/tmp/canvas-pen-published/Ofdrw.Cli create-stroked-canvas /tmp/canvas-pen-new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
/tmp/canvas-pen-published/Ofdrw.Cli convert-pdf /tmp/canvas-pen-new.ofd /tmp/canvas-pen-new.pdf
/tmp/canvas-pen-published/Ofdrw.Cli render /tmp/canvas-pen-new.ofd 1 900 720 /tmp/canvas-pen-new.png
```

可编程入口和精确范围见 [CANVAS-PENS.md](../../../docs/CANVAS-PENS.md)。独立
PDF笔状态/几何、函数/结构与实际文件流程通过，不代表所有视觉门槛通过：
Round外白3×3窗口的Splash2像素/max4仍为零容差false。原136完整90°旋转
75像素差异经137修复后，当前默认对冻结参考仍差40像素，自身旋转差36像素。
138明确可选的源坐标模式自身旋转可为0，但冻结参考仍差4像素，且有表示依赖，
见 [STROKE-BOUNDARIES.md](../../../docs/STROKE-BOUNDARIES.md)。原Java丢失保存的笔状态也
保持不等价，不将本实现的完整保存冒称Java兼容。GUI和未验平台保持未验。

代码、文档按根 [LICENSE](../../../LICENSE)，来源见 [NOTICE](../../../NOTICE)。
字体独立许可为 [OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt) 和
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
