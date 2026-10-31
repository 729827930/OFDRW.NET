# 中文整块段落框示例

自生成、无个人数据的中文表单块。宽版自动布局3页，窄版6页；编辑复制旋转后4页，合并7页。[source.ofd](source.ofd)、[source.pdf](source.pdf)、[第一页预览](source.png)。PDF保留可检索矢量文字，不是整页截图。

需要 .NET10；从仓库根目录构建发布，然后在全新目录执行十二条命令并核对十二个原始文件SHA256：

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-boxes-published
python3 scripts/replay_paragraph_boxes_sample.py --published /tmp/ofdrw-boxes-published --dotnet-root /path/to/dotnet --work-dir /tmp/ofdrw-boxes-replay
```

`--dotnet-root`是实际运行时目录，`--work-dir`必须尚不存在。[commands.json](commands.json)中`@FONT@`由脚本替换为仓库中已审许可的显式字体路径，不扫描系统字体。运行生成、OFD→PDF、PNG、复制/旋转/合并及源关键词检索。[input.json](input.json)和[narrow-input.json](narrow-input.json)只改变纸宽，展示真实换行分页；[edit.json](edit.json)是明确的页编辑计划。

新增`layout-rich`段落可带`box`，如四边`padding`、等宽`borderWidth`、不透明`background`/`borderColor`。`width`若提供，是内容宽度；`keepTogether`必须显式为true。高度自动测量，超过新页明确失败。当前是有限的段落框，不是完整Java Div、分栏/浮动、复杂整形或任意裁剪；旧视觉失败没有宣称修好。删除/裁剪不是脱敏，检索不是OCR或验签。

本目录生成脚本、JSON、文字和文档按仓库MIT许可。OFD内嵌的字体来自仓库测试资产的OFL子集，保留字库版权，详见[字体说明](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)和[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)。Apache来源字体集合代码的[NOTICE](../../../src/Ofdrw.Font/Licenses/Collection-NOTICE.txt)保持独立，不将第三方许可泛化为整仓许可。
