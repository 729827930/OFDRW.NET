# PDF按页导出

复用已提交的自生成[中文四页源](../archive-reference-clips/source.ofd)，不重复存放字体或大归档。源文档和代码采用根MIT；字体许可及版权见原样例目录和tests/Ofdrw.Tests/Fixtures内对应OFL资产。无需Java服务。

```sh
Ofdrw.Cli convert-pdf ../archive-reference-clips/source.ofd selected.pdf --pages 4,2,1,4
Ofdrw.Cli convert-pdf ../page-selection/navigation.ofd selected-navigation.pdf --pages 3,1,2,3 --flatten-annotations --embed-attachments
```

从该目录执行，输出文件必须不存在。命令页码从1开始；.NET API的PageIndexes从0开始。顺序和重复页均保留，页内链接/书签指向目标页首次导出的位置；缺失目标拒绝整次导出。附加文件只嵌入一次，注释需要明确展平。不是脱敏，不证明原视觉失败已解决，也未验证GUI点击。

独立复现检查（在仓库根执行）：

```sh
python3 tests/reference/pdf_page_selection_probe.py --published /absolute/published --output /new/temporary/output
```

此脚本用pypdf核对文字、页面、命名目的地、重复页链接及附件原字节，并比较同后端选择前后的页面像素。详见[支持范围](../../../docs/INCREMENT-108.md)。
