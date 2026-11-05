# 中文表单与简单整形段落分页

虚构四页文档：中文页眉，居中缩进的 Latin liga/GPOS 段落，右对齐中文正文。`source.ofd/pdf` 是原始输出；`edited.ofd` 将第一页旋转90度；`merged.ofd/pdf` 合并旋转页与原始第一页。`flow.json` 保留行级源区间、度量和位置，两个txt保存原文，preview是原生第一页。

可由 `ShapedFlowTests.Documents` 重建。[功能与复现](../../../docs/SHAPED-PARAGRAPHS.md)、[独立证据](../../../docs/verification/increment-230-shaped-flow.json)。

Latin矩形字形来自本仓库[自有MIT字体](../../../tests/Ofdrw.Tests/Fixtures/SinglePosition/README.md)，仅用于定位对照，不代表商业字体显示质量；中文字体[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。没有真实业务、个人信息或外部下载。不是复杂整形、OCR、可见文字提取或脱敏。
