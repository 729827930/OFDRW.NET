# 静态 SVG 页面样例

自生成的一页中文／透明图片 OFD，另含复制、旋转及合并输出（1→2→3页）。源文字为“中文测试”，图片为自制2×2 RGBA像素，无个人数据。SVG 为真实路径、内嵌字形轮廓及 PNG；Unicode 仅为元数据，不是可选择的 SVG 文字。无需 Java、系统字体或网络。

代码与自制内容沿仓库 MIT；内嵌字形来自 [OFL 字体与来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)，[字体许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)。SVG 内保留字体许可。PDF 中的 Type3 轮廓／Unicode 不是原字体嵌入承诺。全部第三方来源见仓库许可清单。

从仓库根目录，用 .NET SDK10（本轮实际10.0.403/Linux）发布到新目录：

```sh
DOTNET_GENERATE_ASPNET_CERTIFICATE=false dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/ofdrw-svg-published
python3 scripts/replay_svg_sample.py --published /tmp/ofdrw-svg-published --dotnet-root /path/to/dotnet --work-dir /tmp/ofdrw-svg-replay
```

第二条需要已审核的测试工具 Pillow12.3.0、FontTools4.61.1 和 librsvg2.60.0/Cairo1.18.4；它们是独立验证工具，不是 .NET 成品依赖。工作目录必须不存在。六条 CLI 操作在 [commands.json](commands.json)，八个输出 SHA-256 在 [expected-outputs.json](expected-outputs.json)。可单独执行：

```sh
/tmp/ofdrw-svg-published/Ofdrw.Cli export-svg samples/documents/svg-pages/source.ofd 1 2 /tmp/ofdrw-page.svg
```

页码和 CLI 文档号从1开始，API文档索引从0开始。输出不能覆盖已有文件。支持固色路径／描边、已支持的内嵌字形与图片、填充路径裁剪及现有场景分组。渐变／Pattern、隐式多字定位、动作／导航／附件／业务标引／签名等明确拒绝；已支持注释只有显式 `--flatten-annotations` 静态展平。完整 SVG、复杂整形和全库移植尚未完成。

实际独立 FontTools 几何参考的原页和旋转页各24,000像素零差。但 librsvg“先渲染后旋转像素”与“旋转几何后渲染”的原零差门槛失败（382通道、最大16）；保留原失败，不等于所有视觉验收通过。Windows/macOS、GUI和PDFUA未验。签章状态始终 `NOT_VERIFIED`，不是验签。参见 [本轮范围与恢复整理](../../../docs/INCREMENT-93.md)。

增量95另支持有界内嵌字形描边，参见[实际范围](../../../docs/INCREMENT-95.md)；本目录既有样例与哈希不变。
