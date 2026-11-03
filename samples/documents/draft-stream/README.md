# 输入流导入中文OFD图片资源

两页中文OFD/PDF、自生成两色PNG和实际第一页预览，不含个人数据。
先创建现有容器样例，再从指定文件或stdin替换同一路径的图片，正文XML、字体、
空目录及其它part不变。示例图片路径只适用于这个固定自生成样例。
`replay.json`记录原输入字体、可重建基准和输出的字节数/SHA；不重复保存基准OFD。

仓库根运行，各目标必须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/draft-stream-published
/tmp/draft-stream-published/Ofdrw.Cli create-container-sample tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf /tmp/draft-stream-base.ofd
/tmp/draft-stream-published/Ofdrw.Cli import-part /tmp/draft-stream-base.ofd Doc_0/Res image-2.png samples/documents/draft-stream/replacement.png /tmp/draft-stream-new.ofd
/tmp/draft-stream-published/Ofdrw.Cli convert-pdf /tmp/draft-stream-new.ofd /tmp/draft-stream-new.pdf
/tmp/draft-stream-published/Ofdrw.Cli render /tmp/draft-stream-new.ofd 1 480 320 /tmp/draft-stream-new.png
cat samples/documents/draft-stream/replacement.png | /tmp/draft-stream-published/Ofdrw.Cli import-part /tmp/draft-stream-base.ofd Doc_0/Res image-2.png - /tmp/draft-stream-stdin.ofd
```

[原始包能力与限制](../../../docs/DRAFT-STREAM-IMPORT.md)。原始字节导入不检查新内容
是否是有效图片/XML，也不重写资源引用；示例是已独立读写和渲染验证的特定有效输入。
不是脱敏或验签。代码、说明及自生成图片遵守根 [LICENSE](../../../LICENSE)，实际
第三方来源见 [NOTICE](../../../NOTICE)。字体继续遵守原
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt) 和
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
