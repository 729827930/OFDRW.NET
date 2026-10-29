# 有界嵌套 PageBlock：真实文件与复现

这些自生成文件包含中文、PNG、可复用矢量，以及矩形注释、内部链接、书签/大纲和两个附件（含空文件）。中文字体在每份需要它的OFD中嵌入，使用已核查OFL资产，见 `FONT-LICENSE.txt`；无个人数据。`source.ofd/pdf` 两页，`edited.ofd/pdf` 三页；`simple.ofd/pdf` 是无字体CLI生成样例。`second.ofd` 已显式调整附件ID和书签名，可与source合并。

PageBlock只保留次序和结构，**不增加坐标、样式、透明度或资源作用域**。子对象位置仍为页面毫米坐标，图层DrawParam继续作用于叶对象。支持page/template内最多8层、1024块及有限XML/对象预算；vector Content、注释Appearance内嵌套块和组变换/样式仍拒绝。

在仓库根目录、已安装.NET10的终端运行。所有 `new-*` 输出须尚不存在：

```bash
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect-blocks samples/documents/page-blocks/source.ofd --strict-blocks
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf samples/documents/page-blocks/source.ofd new-source.pdf --flatten-annotations --embed-attachments
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-ofd samples/documents/page-blocks/page-plan.json new-edited.ofd samples/documents/page-blocks/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf new-edited.ofd new-edited.pdf --flatten-annotations --embed-attachments
dotnet run --project samples/Ofdrw.Cli -c Release -- merge-ofd new-merged.ofd samples/documents/page-blocks/source.ofd samples/documents/page-blocks/second.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf new-merged.ofd new-merged.pdf --flatten-annotations --embed-attachments
dotnet run --project samples/Ofdrw.Cli -c Release -- create-block-sample new-simple.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf new-simple.ofd new-simple.pdf
dotnet run --project samples/Ofdrw.Cli -c Release -- render samples/documents/page-blocks/source.ofd 1 300 240 new-preview.png
```

`inspect-blocks` 给出独立结构路径/ID及计费摘要。默认读取明确兼容旧匿名块；`--strict-blocks` 要求标准ID。新writer始终生成ID。C#可用 `page.AddBlock(b => b.AddBlock(c => c.AddPath(...)))`，通过只读 `PageLayer.Entries` 访问结构，通过既有 `Objects` 获取稳定的深度优先叶序。页旋转、复制、裁剪和按叶ID改字/外观会保留有效分组层级并分配新ID；组合物化不保留组上的非语义注释/处理指令。没有组变换/透明度编辑API。

透明容器展开对照的PDF字节和Native像素相同，独立读取器实际取回附件并校验导航、Unicode；该证明不排除两份PDF共用已有裁剪器造成的共同误差。Composite裁剪四项Splash29>1、已有公共样例Splash18/Cairo2等失败继续保留。新增无字体Java参考中，AWT第一页面图片过渡区域仍有max109差异，原因未进一步确认；PDFBox两页对Native在该例为max0。这些文件**不代表全视觉/完整OFD兼容通过**。Windows/macOS/OFD GUI/PDFUA/复杂整形/签章未验；删页/裁剪/展平不是脱敏。详见[第三十三批证据与范围](../../../docs/INCREMENT-33.md)。
