# PDF源圆点几何选项

输入复用原[两页圆点线OFD](../round-dots/dots.ofd)，不另存恢复副本。
`source-first-page.pdf`仅显式选择原第一页，使用`--round-dots source`；
`cairo.png`、`splash.png`为该PDF的实际渲染预览。

```sh
Ofdrw.Cli convert-pdf ../round-dots/dots.ofd new.pdf --pages 1 --round-dots source
```

原第二页含本选项不支持的零虚线文字笔，整份source模式转换会拒绝，不是忽略第二页。
省略选项仍使用原PDF虚线表示。新模式为圆点输出四段cubic近似，不能声称解析圆。
同原161选定位置，Cairo差异为0，Splash四行仍差93/99/81/150通道、max4/4/3/2；
严格视觉仍未通过。完整范围见[PDF-SOURCE-DOTS](../../../docs/PDF-SOURCE-DOTS.md)。

自生成样例无业务资料。嵌入OFL字体的许可/来源：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)及根
[NOTICE](../../../NOTICE)。源码/自生成数据MIT；未推送、未部署。
