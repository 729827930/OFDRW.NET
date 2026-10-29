# 图层绘制参数、颜色与可复用矢量

`source.ofd/pdf` 为两页自生成中文、PNG、分组矢量与矩形注释，带两个附件和内部导航。同一矢量在正文、模板与第二页使用不同 Layer DrawParam；颜色包括 GRAY4、RGB16 调色板、RGB2、颜色 Alpha 与图元 Alpha。`edited.ofd/pdf` 是复制、90度旋转及裁剪后的三页版本，`preview.png` 是原生预览。

范围是文档级、无资源遮蔽的 Composite Layer DrawParam。优先级按每个字段：图元自身 → 自身 DrawParam/Relative 链 → Layer DrawParam/Relative 链 → 默认值。一个颜色字段整体替换；空 DashPattern 明确清除父虚线。Fill/Stroke 开关和图元 Alpha 不从父层继承，图片不被画笔染色。包装 Composite 自身 DrawParam/样式、半透明组及 PageRes-only/遮蔽组合仍拒绝。

在仓库根目录执行，输出路径必须尚不存在：

```bash
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/user-cli
artifacts/user-cli/Ofdrw.Cli inspect-styles samples/documents/styles/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf samples/documents/styles/source.ofd artifacts/styles-source.pdf --flatten-annotations --embed-attachments
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/styles/page-plan.json artifacts/styles-edited.ofd samples/documents/styles/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/styles-edited.ofd artifacts/styles-edited.pdf --flatten-annotations --embed-attachments
artifacts/user-cli/Ofdrw.Cli render samples/documents/styles/source.ofd 1 420 390 artifacts/styles-preview.png
artifacts/user-cli/Ofdrw.Cli create-style-sample artifacts/styles-simple.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/styles-simple.ofd artifacts/styles-simple.pdf
```

`simple.ofd/pdf` 是该生成命令的无字体版本。`create-style-sample` 最后可追加自己有使用权、含所需汉字的字体文件。本文命令在 Debian13 linux-x64/.NET10.0.14 的独立发布目录执行；Windows/macOS 未验。Windows 对应 `.exe` 未实测。

87项功能流程完成，449项测试及23项发布检查通过。精确颜色门槛仍失败：RGBA(20,160,80,100)在白底的独立整数参考为(163,218,186)，Cairo得到(162,217,186)，原容差0保留。`colour-control.pdf` 不含 OFD、字体、调色板、组或软蒙版，也在 Cairo/Splash 直接合成时复现差1；内部量化算法未证。这里的alpha100来自既有8位预量化策略；精确输入乘积是25600/65025，其另行计算的RGB参考为(162,218,186)。原RGBA(alpha100)参考与失败门槛不改；高精度透明度仍是渲染限制。原生及产品 PDF 的 Splash 对原策略参考精确一致，不代表规范精确乘积或所有渲染器视觉通过。

可复现实验（需要已核版本的 pypdf/Pillow、Poppler；原门槛失败时返回1）：

```bash
python3 scripts/diagnose_style_colours.py --source-pdf samples/documents/styles/source.pdf --work-dir artifacts/styles-colour-check
```

旧109差异已单独定位到 JDK 双线性采样；225被拆为图片位置/变换、AWT叠画和 PDFBox 子透明度等问题，原总体门槛仍失败。没有为了对齐参考缺陷调整产品坐标、颜色或透明度。详情见[增量35](../../../docs/INCREMENT-35.md)。

样例与代码为 MIT，嵌入字体为已核 OFL 测试子集；许可与来源在 `tests/Ofdrw.Tests/Fixtures/LayoutFont`，不被 MIT 替代。无个人数据。SHA-256见 `manifest.json`。编辑、裁剪或移除引用不构成脱敏；签章、通用样式、ICC/打印转换、复杂整形、GUI和 PDF/UA仍不在验收范围。
