# 完整两页的源圆点字形转换

输入复用原[两页OFD](../round-dots/dots.ofd)。`whole.pdf`保留两页及可搜索的
`中文表单`、`中文测试A`；`page2.png`为实际Cairo预览。
`filled-source.ofd/pdf`是自生成红描边/蓝填充控制，验证透明度及状态恢复。

```sh
Ofdrw.Cli convert-pdf ../round-dots/dots.ofd new.pdf --round-dots source --round-dot-flatness .001
```

输出须不存在。平坦度为物体变换前本地毫米，不是精确弧长或全局像素误差保证。
不指定平坦度仍拒绝原“A”的曲线；默认PDF表示不变，原Splash严格失败保留。
支持和未验范围见[PDF-CURVE-DOTS](../../../docs/PDF-CURVE-DOTS.md)。

自生成数据无业务资料。字体许可/来源：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)及根
[NOTICE](../../../NOTICE)。源码/自生成数据MIT；未推送、未部署。
