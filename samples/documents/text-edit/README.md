# 可运行的文字替换样例

这组文件由本项目生成，不含个人或业务数据。原文件和结果均为两页，含真实中文、英文、路径和2×1自制图片。每页正文在同一文字对象内有四个TextCode；编辑保留省略的X/Y、空段锚点和绘制顺序，重新计算间距，并旋转第二页。字形来自已核查的、重命名的 SIL OFL 字体；OFD 自带必要字体，无须系统字体。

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
mkdir -p artifacts/multicode-demo
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-ofd samples/documents/text-edit/edit-plan.json artifacts/multicode-demo/edited.ofd samples/documents/text-edit/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect artifacts/multicode-demo/edited.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/multicode-demo/edited.ofd artifacts/multicode-demo/edited.pdf
```

输出文件默认保护已有文件；再次执行前应换新目录。上述OFD/PDF已与这里的文件逐字节核对。原文件生成代码在 [SeventeenthTests.Fixture](../../../tests/Ofdrw.Tests/SeventeenthTests.cs)，端到端验证在 [acceptance_multicode.py](../../../scripts/acceptance_multicode.py)。

图形、图片和文档内容为项目自制，适用根目录 [MIT许可](../../../LICENSE)。嵌入字体程序没有修改；版权和完整OFL许可见 [FONT-LICENSE.txt](FONT-LICENSE.txt)，来源及重命名记录见 [字体provenance](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。没有额外提交一份原始字体、运行缓存或大归档。PDF使用可见字形Form与隐藏Unicode文本，不能据此声称原SFNT嵌入或PDF/UA。

`ReplaceTextCodes`/`replace-text-codes`按原顺序替换全部普通TextCode内容，段数必须一致；保留继承坐标，可用内嵌字体和有界Latin/Han内容。单段`ReplaceText`保持原范围。缺字、复杂脚本/整形、布局越界等会明确拒绝，不会自动缩字或换行。编辑、清空文字、隐藏或裁剪不等于脱敏；签章输入拒绝。Windows/macOS/GUI未验收，样例通过不表示全库兼容；两个已知历史采样失败仍见 [当前阶段范围](../../../docs/INCREMENT-17.md)。

本次更新沿用这个小型样例目录。此前746ae4a提交中的单段样例及其永久链接仍可访问，历史样例也保留在完整恢复链。此功能不新增/删除段，不自动续排或重建段落，也不承诺GUI/PDFUA阅读顺序；OFD与PDF字面文字按原代码顺序验证。
