# 中文单对象图片替换

两页虚构中文表单，同页两张图片、模板及另一页共用原图。`source.ofd` 是输入，`replacement.png` 为自生成2×2透明图。`plan.json` 通过 `edit-ofd plan.json new.ofd source.ofd` 仅替换第一页第一个 host 图片；`updated.ofd/pdf` 保存结果，其他图片仍为原图。

`edited.ofd` 将更新后的第一页旋转90度；`merged.ofd/pdf` 合并旋转第一页与原第二页，`preview.png` 是更新第一页原生预览。由 `ObjectImageTests.Documents` 重建，无真实业务信息，不是脱敏。

测试代码和自生成图片为本项目MIT；内嵌中文字体独立适用 [OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。[功能与复现](../../../docs/OBJECT-IMAGE-REPLACEMENT.md)、[证据](../../../docs/verification/increment-233-object-image.json)。
