# 中文圆点线表单

`dots.ofd`为自生成的两页中文样例。第一页展示圆点线的零/正/负相位及半透明
重叠；第二页包含模板、Composite、分组剪切裁剪和圆点描边文字。
`native-1.png`、`native-2.png`为本轮原生渲染结果；`dots.pdf`是同一源的PDF输出。

**PDF严格视觉未通过**：已测Cairo25.03.0首行多出末端圆点，180通道/max255；
Splash25.03.0四行仍差111/93/102/141通道、max4/4/3/2，原因未全部定位。
原生端选定圆点核心/外部像素与独立几何及Java形状查询一致，不能据此称
整页边缘或所有PDF阅读器一致。完整边界见
[ROUND-DOTS](../../../docs/ROUND-DOTS.md)。

生成命令（输出须不存在）：

```sh
Ofdrw.Cli create-round-dots new.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
Ofdrw.Cli render new.ofd 1 400 320 new.png
Ofdrw.Cli convert-pdf new.ofd new.pdf
```

嵌入的是已重命名OFL字体，许可/来源保留在
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)；
根[NOTICE](../../../NOTICE)保留实际来源。自生成源码/数据MIT，无业务资料。
本轮仅本地保存，未推送、未部署。
