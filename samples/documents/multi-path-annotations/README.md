# 中文多笔画批注

两页中文表单，每个批注含四条有序路径：红色透明填充、蓝色曲线画笔、绿色覆盖填充及一条隐藏路径。`source.ofd/pdf`为原文件，`edited.ofd`经过二倍纸幅适配及90度旋转，`merged.ofd/pdf`再合并原第一页。`control.ofd`是显式正文路径控制，独立Python探针另外直接从ZIP/XML构造控制。

```sh
Ofdrw.Cli inspect-annots source.ofd
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf --flatten-annotations
```

生成器：`PathCollectionAnnotationTests.Samples`。内容自生成，嵌入字体遵守[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)及[NOTICE](../../../NOTICE)。[能力和复现](../../../docs/MULTI-PATH-ANNOTATIONS.md)。不是任意批注、签章或完整Java外观等价。
