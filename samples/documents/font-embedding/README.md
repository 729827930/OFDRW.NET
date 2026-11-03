# 缺失内嵌字体的中文样例

`source.ofd` 是自生成两页文件，包含模板和正文中文、图片、矩形注释、内部链接、
书签、附件和被动业务 XML。其两个字体声明刻意没有 FontFile，原生/PDF 渲染会拒绝。
`embedded.ofd` 仅为这两个声明补入同一精确字体文件；`embedded.pdf` 用显式注释
展平与附件/业务 XML 嵌入生成。不是自动寻找原字体或外观修复。

在仓库根目录运行，输出名称须尚不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/font-published
/tmp/font-published/Ofdrw.Cli inspect-font-bindings samples/documents/font-embedding/source.ofd
/tmp/font-published/Ofdrw.Cli embed-fonts samples/documents/font-embedding/bind.json /tmp/font-bound.ofd samples/documents/font-embedding/source.ofd
/tmp/font-published/Ofdrw.Cli convert-pdf /tmp/font-bound.ofd /tmp/font-bound.pdf --flatten-annotations --embed-attachments --embed-custom-tags
/tmp/font-published/Ofdrw.Cli render /tmp/font-bound.ofd 1 480 360 /tmp/font-bound.png
```

计划中的相对字体路径以计划所在目录为基准。字体为已重命名的 Noto Sans CJK
测试衍生字库，精确字节及许可来源见
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)、
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)。
自生成文档/源代码按根 [LICENSE](../../../LICENSE)，实际第三方代码另见
[NOTICE](../../../NOTICE)。PDF 使用向量字形与 Unicode 搜索层，不宣称原字体
二进制嵌入 PDF 或 PDF/UA。完整边界见 [字体嵌入说明](../../../docs/FONT-EMBEDDING.md)。
