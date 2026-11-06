# 中文多段批注编辑

两页中文表单，源文件通过AddTextCodes创建两段文字并包装两层透明页块；edited.ofd更新两段后旋转第一页90度并复制；merged.ofd/pdf再合并源第一页。source.ofd/pdf是源文件。生成器TextCodeEditorTests.Samples在仓库中，内容自生成；字体见[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)及[NOTICE](../../../NOTICE)。

```sh
Ofdrw.Cli inspect-annots source.ofd
Ofdrw.Cli convert-pdf source.ofd reproduced.pdf --flatten-annotations
```

[API/CLI与复现](../../../docs/TEXT-CODE-EDITING.md)。显式多段定位，不是自动换行、混合样式、复杂整形或脱敏。
