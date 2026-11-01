# 中文轮廓描边样例

自生成、无个人数据：正文“中A”描边后填充，模板中的 Composite 绘制空心“中文”，
含非零页面原点、剪切变换、裁剪、笔宽和透明度。真实 OFD、可搜索 PDF、
静态轮廓 SVG 和原生 PNG 在同目录，原始哈希见 expected-outputs.json。

内容与代码采用仓库 MIT。内嵌字形的[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及 [OFL许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt) 保持；第三方 Apache 来源
另见仓库 NOTICE。样例不依赖 Java、系统字体或网络。

从仓库根目录发布到新的目录，再运行已有真实 CLI：

```sh
DOTNET_GENERATE_ASPNET_CERTIFICATE=false dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/ofdrw-stroke-published
/tmp/ofdrw-stroke-published/Ofdrw.Cli convert-pdf samples/documents/stroked-text/source.ofd /tmp/stroked.pdf
/tmp/ofdrw-stroke-published/Ofdrw.Cli export-svg samples/documents/stroked-text/source.ofd 1 2 /tmp/stroked.svg
/tmp/ofdrw-stroke-published/Ofdrw.Cli render samples/documents/stroked-text/source.ofd 1 120 80 /tmp/stroked.png
```

输出路径必须不存在。测试需要重新生成独立证据时：

```sh
python3 tests/reference/text_paint_probe.py --published /tmp/ofdrw-stroke-published --source samples/documents/stroked-text/source.ofd --output /tmp/stroked-check
```

独立测试工具已列于项目依赖许可审计，它们不是 .NET 成品依赖。当前验收平台为
Debian13/Linuxx64、SDK10.0.403；Windows/macOS/GUI/PDFUA未验。SVG不是可选择文字，
PDF不是原二进制字体嵌入或PDFUA。跨渲染器仍有原零差失败，完整迁移尚未完成。
[支持与失败范围](../../../docs/INCREMENT-95.md)。不支持的输入会明确拒绝，签名为 NOT_VERIFIED。

新增 C# 用法（现有 AddText 签名保持）：

```csharp
page.AddPaintedText("中文", new Box(5, 5, 40, 12), font, 6,
    stroke: true, fill: false, y: 8, style: new GraphicStyle(LineWidth: .4));
```
