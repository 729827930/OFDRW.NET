# 可运行的文字替换样例

这组文件由本项目生成，不含个人或业务数据。原文件和结果均为两页，含真实中文、英文、路径和2×1自制图片。结果将第一页“中文测试”替换为“测试中文”，第二页英文改为“NET”、中文改为“中文”，并旋转第二页。字形来自已核查的、重命名的 SIL OFL 字体；OFD 自带必要字体，无须系统字体。

| 文件 | 用途 |
| --- | --- |
| [source.ofd](source.ofd) | 自生成原文件 |
| [edit-plan.json](edit-plan.json) | 固定日期、按输入对象ID执行的编辑计划 |
| [edited.ofd](edited.ofd) | 实际重新生成的两页OFD |
| [edited.pdf](edited.pdf) | 可搜索的两页矢量PDF |
| [preview.png](preview.png) | PDF第一页的独立Cairo渲染预览 |
| [manifest.json](manifest.json) | 文件哈希、字体验证和预期文字 |

在仓库根目录使用 .NET10 SDK，选择一个尚未存在的输出目录。以下命令已在 Debian13/linux-x64 独立运行验证；不需要 Java、数据库或新字体下载：

```sh
mkdir -p artifacts/text-edit-demo
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-ofd samples/documents/text-edit/edit-plan.json artifacts/text-edit-demo/edited.ofd samples/documents/text-edit/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect artifacts/text-edit-demo/edited.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/text-edit-demo/edited.ofd artifacts/text-edit-demo/edited.pdf
```

输出文件默认保护已有文件；再次执行前应换新目录。上述OFD/PDF已与这里的文件逐字节核对。原文件生成代码在 [SixteenthTests.Fixture](../../../tests/Ofdrw.Tests/SixteenthTests.cs)，端到端验证在 [acceptance_text_edit.py](../../../scripts/acceptance_text_edit.py)。

图形、图片和文档内容为项目自制，适用根目录 [MIT许可](../../../LICENSE)。嵌入字体程序没有修改；版权和完整OFL许可见 [FONT-LICENSE.txt](FONT-LICENSE.txt)，来源及重命名记录见 [字体provenance](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。没有额外提交一份原始字体、运行缓存或大归档。PDF使用可见字形Form与隐藏Unicode文本，不能据此声称原SFNT嵌入或PDF/UA。

文字替换只支持明确的单个普通TextCode、可用内嵌字体和有界Latin/Han内容。缺字、复杂脚本/整形、布局越界等会明确拒绝，不会自动缩字或换行。编辑、清空文字、隐藏或裁剪不等于脱敏；签章输入拒绝。Windows/macOS/GUI未验收，样例通过不表示全库兼容；两个已知历史采样失败仍见 [当前阶段范围](../../../docs/INCREMENT-16.md)。
