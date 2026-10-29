# Composite 裁剪的已知 Splash 失败

这里是自生成、MIT、无字体和个人数据的四页回归文件，**不是视觉验收通过的示例**。`clip-flags.ofd` / `clip-flags.pdf` 与增量31原始失败文件字节一致；两层 `TransFlag` 的四种组合均保留。

60×60 mm 页面在120×120像素下，独立有理数几何给出的最终矩形依次为 `[26,27,28,30]`、`[26,29,34,35]`、空集、`[28,29,36,37]`（左右上下端点，mm）。原生输出和 Cairo 逐字节一致。Splash 四页最大通道误差均为29，超过原容差1；第三页的数学交集为空，Splash仍产生3个边缘像素。`geometry-page-3.png` 是几何参考，`splash-page-3.png` 是默认 Splash 实际输出，均为120×120。

在仓库根目录运行（.NET10，以及已审核的测试工具 Pillow、pypdf、Poppler）：

```bash
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/clip-published
python3 scripts/diagnose_composite_clips.py --source samples/documents/composite-clipping/clip-flags.ofd --baseline-pdf samples/documents/composite-clipping/clip-flags.pdf --published artifacts/clip-published --dotnet-root /path/to/dotnet --work-dir artifacts/clip-diagnosis
```

将 `/path/to/dotnet` 替换为包含 `dotnet` 运行时的目录。工作目录必须尚不存在。原门槛未过时，诊断脚本**返回1**，同时写出 `diagnosis.json`。产品 CLI在空PATH的新目录运行；独立纯PDF对照不调用 OFD转换器。脚本检查冻结输入哈希，不能用它验收任意文件。

透明组、软蒙版、关闭抗锯齿和更高分辨率仅作分层实验，不替代原参考或通过标准。无需软蒙版的单独透明组也复现边缘误差；关闭向量抗锯齿反而恶化到235。没有采用硬裁剪、坐标偏移、阈值放宽或其他产品回退。[第三十二批说明](../../../docs/INCREMENT-32.md) 记录公共 Composite 样例受影响页面、独立对照和仍未解决的范围。原有样例和历史失败未改写。
