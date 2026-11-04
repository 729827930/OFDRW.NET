# 中文表单水平对齐样例

`canvas.ofd`为正文和模板/Composite两页；`canvas.pdf`为显式转换，`preview.png`是第一页原生400×360输出。包括Start/Left/Center/End/Right、保存恢复、CTM及捕获clip；可打印Latin/Han，按前进宽度对齐，不是墨迹框或复杂整形。

使用仓库已有LayoutFont字体；许可与来源分别见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[provenance](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。原始示例代码适用根[LICENSE](../../../LICENSE)，实际第三方来源见根[NOTICE](../../../NOTICE)，不把字体OFL或Apache泛化成整仓许可。

运行已发布CLI：`Ofdrw.Cli create-aligned-canvas new.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`，再`convert-pdf new.ofd new.pdf`。`--position-control`用手工起点作原字节对照；文件路径必须是新的。replay.json绑定真实输出和字体SHA256。

同后端正文/复用表示零差不是全页跨后端或全视觉通过；旧失败保留。源文字不是OCR/可见字形/脱敏，签名未验。GUI/HTML及跨平台未验，不推送部署。
