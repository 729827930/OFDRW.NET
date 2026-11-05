# 中文原图／替代图表单

自生成2页文档：低分辨率红色原图和2×2透明彩色替代图，分别用于正文、模板和Composite。`source.ofd`保留两个资源引用；`primary.ofd`和`alternate.ofd`是明确选图后移除替代声明的控制，另附对应PDF。edited复制/旋转页面，merged保留两个来源页面；`edit.json`可由CLI重建。没有真实业务资料，不是脱敏。

独立探针从source原始XML自行构造控制，不依赖这两份产品控制包。比较实际PDF图片RGB/透明蒙版、中文原文以及原生/RSVG/Cairo同后端图像。[功能与命令](../../../docs/IMAGE-SUBSTITUTION.md)、[证据](../../../docs/verification/increment-235-image-substitution.json)。

样例代码和图片为本项目MIT；内嵌中文字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)及[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。
