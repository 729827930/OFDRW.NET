# 中文/英文显式字形映射

`batch.ofd/pdf`为两页自生成样例，包含直接文本、模板、Composite、PageBlock、
裁剪及90°字符方向。源文字为`ABC`等英文，实际选取字体中的“中文A”等字形。
`native-1.png`为原生第一页。PDF可见字形与源Unicode故意不同；搜索提取保留英文。

```sh
Ofdrw.Cli create-glyph-batch tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf new.ofd
Ofdrw.Cli convert-pdf new.ofd new.pdf
```

加`--nominal-control`生成相同位置的普通中文字形对照。
五组Glyph ID用FontTools独立核对；原生四组及同PDF后端四组对照零差。
这不代表原生和PDF后端之间零差，也不替代旧全库视觉失败。

仅支持有明确DeltaX、同一TextCode内BMP等数量批量映射，复杂整形/增减字形/
跨TextCode/批量补充平面字符明确拒绝。坐标由调用方提供，不自动估算。
源文字不是OCR、可见字形识别或脱敏；编辑合并后仍保留原始Unicode与映射。
完整范围见[GLYPH-BATCHES](../../../docs/GLYPH-BATCHES.md)。

样例嵌入字体来自`tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`，
许可及来源见该目录`OFL.txt`、`COPYRIGHT.txt`、`provenance.json`以及根`NOTICE`。
源码与自生成样例数据MIT，无业务资料。未验GUI/Windows/macOS；未推送、未部署。
