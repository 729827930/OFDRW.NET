# 双色标轴向渐变

实际自生成文件：`source.ofd/pdf` 两页中文、四种延伸方向、共享模板/Composite渐变、非均匀CTM与带孔裁剪；`edited.ofd/pdf` 三页复制、90度旋转及裁剪；`object-edited.ofd/pdf` 移动一个渐变对象并改变透明度；`preview.png` 为原生第一页；`simple.ofd/pdf` 无字体版本。无个人数据。样例/代码MIT，内嵌字体为已核OFL子集，许可位于 `tests/Ofdrw.Tests/Fixtures/LayoutFont`。

只支持 Path 内联 FillColor：Direct、恰好两个不透明的直接RGB8色标、起止位置缺省或0/1、Extend0–3。色标各自使用 own ColorSpace 或文档DefaultCS；不继承外层颜色空间。支持现有可逆CTM、模板、透明PageBlock、单层Composite及既有裁剪/页编辑/合并。Repeat/Reflect/MapUnit、多色标/可变色标Alpha、渐变DrawParam/Text/Stroke/注释、ICC、组透明度和嵌套Composite明确拒绝。

在仓库根目录运行，输出路径必须不存在：

```bash
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/user-cli
artifacts/user-cli/Ofdrw.Cli create-axial-sample artifacts/axial-simple.ofd
artifacts/user-cli/Ofdrw.Cli inspect-paints samples/documents/axial/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf samples/documents/axial/source.ofd artifacts/axial-source.pdf
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/axial/page-plan.json artifacts/axial-edited.ofd samples/documents/axial/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/axial-edited.ofd artifacts/axial-edited.pdf
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/axial/object-plan.json artifacts/axial-object-edited.ofd samples/documents/axial/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/axial-object-edited.ofd artifacts/axial-object-edited.pdf
artifacts/user-cli/Ofdrw.Cli render samples/documents/axial/source.ofd 1 400 320 artifacts/axial-preview.png
```

生成命令可以追加自行获权且包含所需汉字的字体路径。`inspect-paints` 返回实际画笔种类；旧 `inspect-styles` 是纯色查询，对渐变明确失败，避免把首色当成渐变。

本轮471项测试、23项干净发布检查通过。75次CLI调用达到预期退出状态，功能流程完成；**整体视觉验收仍失败**。48个零容差色心中，原生16/16通过，Cairo与Splash各有8项失败（最大通道差1和3）。独立手写、无OFD的PDF也复现差异；没有移动坐标、改色或降低容差。`centre-checks.json` 保留失败。本轮Java14项结构getter检查通过，未把它当作渐变显示验收。

```bash
python3 scripts/acceptance_axial.py --published artifacts/user-cli --dotnet-root /path/to/dotnet --test-assets artifacts/acceptance/assets --work-dir artifacts/axial-check
python3 scripts/diagnose_axial.py --work-dir artifacts/raw-axial-check
```

先按项目README运行发布验收生成测试资产。上述功能及独立PDF/分数/附件验证在Debian13linux-x64/.NET10.0.14实际运行；严格像素门槛失败时脚本返回1。Windows/macOS、真实OFD GUI、PDF/UA和通用渐变兼容未验。签名输入拒绝，裁剪/删页/移除引用不是脱敏。详情见[增量37](../../../docs/INCREMENT-37.md)，文件哈希见 `manifest.json`。
