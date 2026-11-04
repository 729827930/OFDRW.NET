# 中文可复用画布

source.png是自生成2×2 RGBA图。canvas.ofd/pdf为真实三页输出：正文中的嵌套
PageBlock、模板中的两级Composite资源、同一资源的两个实例。preview.png为
第一页原生预览；没有宣称所有后端全页视觉等价。

在仓库根目录执行，输出须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/canvas-reuse-published
dotnet /tmp/canvas-reuse-published/Ofdrw.Cli.dll create-reusable-canvas /tmp/canvas-reuse-new.ofd samples/documents/canvas-reuse/source.png tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
dotnet /tmp/canvas-reuse-published/Ofdrw.Cli.dll convert-pdf /tmp/canvas-reuse-new.ofd /tmp/canvas-reuse-new.pdf
```

API及限制见[画布复用](../../../docs/CANVAS-REUSE.md)。画布Boundary、CTM和裁剪
保持字面值，不自动按资源名义尺寸缩放，不提供组透明度或live XML编辑。
重复放置同一资源共享定义；另一次写入或跨document调用不承诺全局去重。
本轮不推送部署。Java透明裁剪和四项原全页失败仍保留，不因这份样例控制通过
而宣称解决。签名NOT_VERIFIED不是验签，GUI/HTML和跨平台等未验范围不变。

代码、自生成像素及说明沿根[LICENSE](../../../LICENSE)、实际来源
[NOTICE](../../../NOTICE)。嵌入的精简测试字体另按
[OFL](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)和
[provenance](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
replay.json保存输入、字体和OFD/PDF/PNG实际SHA，不复制额外字体。

第149批仅完全不透明可见字形的PDF表示兼容修复后，当前转换原字节参照为canvas-149.pdf；原canvas.pdf及OFD/PNG保持原字节，原失败记录未改。replay.json分别记录两版。非不透明文字、描边和搜索层不改；不是全视觉通过。

第150批当前转换参照为canvas-150.pdf，仅省略已严格证明几何冗余的矩形clip软蒙版使用；所有验证、蒙版对象、原Boundary及绘制几何保持。前两版PDF和原OFD/PNG保留。该样例四个角度的表示比较仍须按本轮实跑报告判断，不能推断全视觉或全部格式等价。
