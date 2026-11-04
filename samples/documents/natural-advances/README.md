# 缺省文字步进的显式兼容样例

`source.ofd`的四段中文字没有DeltaX；`control.ofd`写入独立核对过的字体度量步进。
原文件不重写：默认`declared`按模型保留零位移，只有显式选择`font`才按字体推进。
两页包含模板、Composite、分组及中英文数字；不是自动排版或复杂整形。

`font-metrics.pdf`、`font-1.png`来自显式兼容模式；`declared.pdf`、`declared-1.png`
展示保留的原默认。不同模式本来就会显示不同，不能把默认对照称为已经修成相同。

```sh
Ofdrw.Cli render source.ofd 1 400 320 new.png --missing-deltax font
Ofdrw.Cli convert-pdf source.ofd new.pdf --missing-deltax font
Ofdrw.Cli export-svg source.ofd 1 4 new.svg --missing-deltax font
```

输出须不存在。支持范围及尚未解决的问题见
[TEXT-ADVANCE-MODES](../../../docs/TEXT-ADVANCE-MODES.md)。
嵌入重命名OFL字体，许可/来源：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)及根
[NOTICE](../../../NOTICE)。自生成源码/数据MIT，无业务资料；仅本地保存，未推送部署。
