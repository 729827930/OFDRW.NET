# 只改文档信息的中文样例

`before.ofd` 与 `edited.ofd` 的所有正文、模板、字体、图片、注释、内部链接、书签、
附件和业务 XML 部件字节相同，只有原 OFD.xml 的选定 DocInfo 字段改变。
DocID、非补零日期原文和重复名字的 CustomData 保留。`edited.pdf` 展平矩形注释，
显式嵌入附件/业务 XML，展示修改后的标准 PDF 标题、作者、主题及完整元数据 XML。

在仓库根目录运行，输出名称须尚不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/info-published
/tmp/info-published/Ofdrw.Cli edit-document-info samples/documents/document-info/edit.json /tmp/info-new.ofd samples/documents/document-info/before.ofd
/tmp/info-published/Ofdrw.Cli convert-pdf /tmp/info-new.ofd /tmp/info-new.pdf --flatten-annotations --embed-attachments --embed-custom-tags
/tmp/info-published/Ofdrw.Cli render /tmp/info-new.ofd 1 480 360 /tmp/info-new.png
```

全部内容自生成，无个人资料。文档/源码按根 [LICENSE](../../../LICENSE)，实际第三方
来源见 [NOTICE](../../../NOTICE)。内嵌测试字库的独立 OFL、版权及重命名衍生来源见
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。
完整范围、拒绝条件和测试口径见[文档信息编辑说明](../../../docs/DOCUMENT-INFO-EDITING.md)。
