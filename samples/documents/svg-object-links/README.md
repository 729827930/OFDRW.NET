# 中文表单内部链接静态SVG

`source.ofd`含两页、正文PageBlock文字/图片/矩形链接、重复模板链接、显式矩形Region和文档书签。`control.ofd`只移除Actions供独立外观比较。`links-only.ofd`与其`links-only-control.ofd`没有文档书签，用于核对两种省略选项彼此独立。

`page-1.svg`和`page-2.svg`由真实发布CLI显式省略文档导航与对象链接生成；`preview.png`是独立librsvg渲染，`source.pdf`仍保留原链接。不是可点击SVG、OCR或脱敏文件。

[测试生成器](../../../tests/Ofdrw.Tests/SvgObjectLinkTests.cs)、[独立验收脚本](../../../scripts/acceptance_svg_object_links.py)、[范围](../../../docs/SVG-OBJECT-LINK-OMISSION.md)、[证据](../../../docs/verification/increment-227-svg-object-links.json)均在Git中，不依赖旧云盘。

自有图形按仓库MIT；嵌入中文字体保留[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)及[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。根LICENSE/NOTICE不变。
