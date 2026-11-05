# 中文表单中保留蒙版的图片更新

两页虚构中文表单，模板和多个页面对象共享原图/二值蒙版。只更新第一页指定对象，保留原裁切、其他对象及第二页。`updated.pdf`可直接检查；`edited.ofd`旋转第一页，`merged.ofd/pdf`合并旋转页和原第二页。

```bash
Ofdrw.Cli edit-ofd plan.json rebuilt.ofd source.ofd
Ofdrw.Cli convert-pdf rebuilt.ofd rebuilt.pdf
```

输出必须不存在。`MaskedImageReplacementTests.Documents`能从跟踪的测试代码重建全部输入；`mask.png`用于独立像素验证，实际编辑保留源OFD中的蒙版资源。PNG图案和虚构文本为本项目MIT；内嵌中文字体适用[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。

[范围](../../../docs/MASKED-IMAGE-REPLACEMENT.md)、[证据](../../../docs/verification/increment-238-masked-image-replacement.json)。不是脱敏、软蒙版或任意对象编辑。
