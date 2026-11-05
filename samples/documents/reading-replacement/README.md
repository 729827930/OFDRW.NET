# 中文四向字段替换

`source.ofd`有两页表单与模板表头，共16种阅读/字形方向组合。`replace.json`通过`replace-reading-text`把每个正文段从“中文”改为“Wi中A文”；`edited.ofd/pdf`保留原基线、按方向生成新字距。`merged.ofd/pdf`组合旋转后的第一页与原编辑第二页，保留中文和字体。

```sh
Ofdrw.Cli edit-ofd replace.json reproduced.ofd source.ofd
Ofdrw.Cli convert-pdf reproduced.ofd reproduced.pdf
```

生成入口`ReadingDirectionReplacementTests.Samples`；[API、边界与独立复现](../../../docs/READING-DIRECTION-REPLACEMENT.md)。固定上游Java只对照间距算法，另用FontTools、独立XML和PDF/原生/SVG严格同后端对照；不是复杂竖排整形或完整编辑器等价。

自生成内容，不含用户文件。内嵌子集字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)与[NOTICE](../../../NOTICE)。原窄单元格越界输入仍保留为拒绝，旧参考/视觉失败不变。
