# 中文双行重复表头报表

两列表格，前两行是表头，后十二行是正文；70×55mm页面，首尾各5mm边距。源文件共四页，每页重复双行表头并放置三行正文。flow.json保留逐行/分页/坐标追踪；source.ofd/pdf为源，edited.ofd旋转第一页，merged.ofd/pdf合并编辑文档与原第一页。

生成器MultiHeaderTableTests.Samples在Git中，文字自生成；字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)及[NOTICE](../../../NOTICE)。[范围与复现](../../../docs/MULTI-ROW-HEADERS.md)。固定OFD没有可恢复表格树，不是完整JavaTable等价。

```sh
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf
```
