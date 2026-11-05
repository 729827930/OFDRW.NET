# 中文表单批注随纸幅缩放

`source.ofd`含两页中文表单及矩形、图片/文字Watermark、曲线路径、透明PageBlock包装Highlight。`control.ofd`将完全相同外观明确写为正文对象，供独立对照。`fitted.ofd`两页均放大2倍且第二页顺时针90°；`fitted.pdf`显式压平注释，`fitted.svg`是第一页静态外观，`preview.png`由librsvg独立渲染。

`initial-*`保留修复前同输入的OFD/PDF/SVG及第一页Cairo失败像素，不将旧失败文件覆盖为成功。`isolated-no-text-mask.pdf`由pypdf仅移除原PDF两处冗余Clip3调用，作为定位证据；不是产品生成的正式交付PDF。最终修复保留真正较小的裁剪。

[测试生成器](../../../tests/Ofdrw.Tests/AnnotationFitTests.cs)、[独立脚本](../../../scripts/acceptance_annotation_fit.py)、[功能范围](../../../docs/ANNOTATION-PAGE-FIT.md)、[证据](../../../docs/verification/increment-228-annotation-fit.json)均跟踪在Git中。脚本生成最终样例；最初失败文件不可据此声称仍为当前输出。

自有图形遵循仓库MIT，嵌入中文字体保留[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)和[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。根LICENSE/NOTICE不变。不是OCR、脱敏或密码学签章。
