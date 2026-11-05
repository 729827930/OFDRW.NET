# 中文多页共享图片资源替换

虚构中文表单，两页共用一个模板图片，两条图片声明原来共享同一旧PNG路径。`source.ofd` 是输入，`replacement.png` 是自生成2×2含透明像素的替换图；`updated.ofd/pdf` 只更改第一条声明，另一声明保持原图。`binding.json` 记录精确资源部件、ID、旧新路径与摘要。

`edited.ofd` 将更新后的第一页旋转90度；`merged.ofd/pdf` 合并旋转第一页与原第二页；`preview.png` 是原生第一页。没有真实个人或业务信息，不是脱敏；旧图片仍在输出包中。

可由 `ImageReplacementTests.Documents` 重建。[功能与复现](../../../docs/IMAGE-RESOURCE-REPLACEMENT.md)、[紧凑证据](../../../docs/verification/increment-231-image-replacement.json)。图片是本仓库MIT自生成测试素材；中文字体[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。
