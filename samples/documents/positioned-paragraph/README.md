# 中文固定位置表单

`form.json` 是 `layout-rich` 输入；`form.ofd`、`form.pdf` 是自生成两页样例。
包括普通正文前后的固定位置多行富文本、页边距内文字、首行缩进、居中/靠右、
无假字符的占位、明确分页及页眉页脚。定位不改变正文后续位置，完整内容放不下
会拒绝。不是已有文档的自动表单识别或脱敏，也不是完整 CSS/Java 布局引擎。

在仓库根运行，输出文件须尚不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/positioned-published
/tmp/positioned-published/Ofdrw.Cli layout-rich samples/documents/positioned-paragraph/form.json /tmp/positioned-new.ofd tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
/tmp/positioned-published/Ofdrw.Cli convert-pdf /tmp/positioned-new.ofd /tmp/positioned-new.pdf
/tmp/positioned-published/Ofdrw.Cli render /tmp/positioned-new.ofd 1 960 720 /tmp/positioned-new.png
```

`position` 使用页面绝对毫米内容框，四字段 x/y/width/height 必需；与 `box` 互斥。
style 须 KeepTogether、零 Before/After 和默认 widow/orphan；定位下划线暂不支持。
[详细范围、精确边界和上游差异](../../../docs/POSITIONED-PARAGRAPHS.md)。

无个人资料。代码/文档按根 [LICENSE](../../../LICENSE)，实际来源另见
[NOTICE](../../../NOTICE)。内嵌字体独立许可及来源见
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
