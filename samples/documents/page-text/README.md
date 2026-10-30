# 中文自动布局页眉、页脚

自生成无个人数据样例：source.ofd/source.pdf为3页，复制并旋转后edited为4页，合并后merged为7页；preview.png是源文件第一页。正文12行自动分页，每页重复表头。页眉是“中文表单”，页脚为“页 {page}”。

input.json使用已有layout-table，增加header/footer配置。先提供有权使用且可内嵌的字体；本样例使用仓库的重命名OFL中文测试子集。字体不含所有汉字，缺字明确失败。

```sh
Ofdrw.Cli layout-table input.json source.ofd /path/to/licensed-font.otf
Ofdrw.Cli convert-pdf source.ofd source.pdf
```

完整九条命令及九个原始输出SHA256见replay.json；它使用$sample、$work和$font标记。自动复现到新目录：

```sh
python3 -B scripts/replay_page_text_sample.py --published /absolute/published --dotnet-root /absolute/dotnet --work-dir /absolute/new-page-text-sample
```

模板只支持{page}和成对转义{{/}}，不支持总页数、换行、缩小或任意回调。文字必须按真实字体度量装进已有上/下边距，不能放下就拒绝；正文版心和分页不变。生成后是普通固定文字：复制、旋转、合并保留原页码字面值，不自动重新编号。源文字区域提取不代表OCR/可见字形或脱敏。

[实现与已验范围](../../../docs/INCREMENT-70.md)。代码和自生成文件遵循根[LICENSE](../../../LICENSE)，第三方来源见[NOTICE](../../../NOTICE)。内嵌字体权利另见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权与来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)。没有发布Release/NuGet或上传其他站点。
