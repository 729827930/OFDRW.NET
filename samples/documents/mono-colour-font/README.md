# 普通字形与彩色字体声明

`source.ofd` 是两页中文样例：带 COLR0/CPAL0 的内嵌 CFF1 字体，仅使用普通字形。
包含模板、可复用矢量、裁剪、水平缩放及旋转文字。`control.ofd` 使用同名字体，
只移除两个彩色表；两者普通轮廓和度量相同。

`source.pdf`、`page-1.svg` 和 `native-1.png` 是实际转换结果。原生及 Cairo 两页
各自与控制文档比较，容差0，均零差；不是所有渲染器互相零差或整体视觉验收。
真实彩色字形 中 仍拒绝，不替换为黑白，不做彩色绘制。

字体来自仓库中已许可的 CJK 子集并重命名为 OfdrwMonoMetadata，
遵循 [OFL](../../../tests/Ofdrw.Tests/Fixtures/MonoColourMetadata/OFL.txt) 与
[版权声明](../../../tests/Ofdrw.Tests/Fixtures/MonoColourMetadata/COPYRIGHT.txt)。
[派生记录及哈希](../../../tests/Ofdrw.Tests/Fixtures/MonoColourMetadata/provenance.json)
和 [生成脚本](../../../tests/reference/make_mono_colour_metadata.py) 随源码保留。
文档/测试脚本为项目原创；字体不适用代码的 MIT 许可。

在已发布 CLI 目录执行：

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 new.png
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
```

[实现边界与验证](../../../docs/MONOCHROME-COLOR-METADATA.md)。无浏览器/GUI 验收，
旧视觉失败继续保留，未推送、未部署。
