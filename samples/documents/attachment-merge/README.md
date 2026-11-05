# 中文业务文件与附件合并

`first.ofd` 与 `second.ofd` 均有 ID=`1`、显示名=`../中文附件.txt` 的隐藏附件，载荷分别为中文附件一/二。显示名只作元数据，未在文件系统按其路径提取。正文为中文表单1/2，字体来自已跟踪的测试专用 OFL 子集。

`merge.json` 显式开启附件命名空间，选第1、2、1份文件，输出三页和两个附件；`merged.ofd`/`merged.pdf` 保留两份附件原字节，`edited.ofd`/`edited.pdf` 追加第2页副本但仍只有两个附件。`preview.png` 是第一页原生预览。

```sh
Ofdrw.Cli merge-pages merge.json new.ofd first.ofd second.ofd
Ofdrw.Cli convert-pdf new.ofd new.pdf --embed-attachments
```

完整复现来自 [AttachmentMergeTests](../../../tests/Ofdrw.Tests/AttachmentMergeTests.cs) 和 [独立核验脚本](../../../scripts/acceptance_attachment_merge.py)。所有文件是自生成非私人数据，原测试代码为 MIT；字体保留 [OFL.txt](OFL.txt) 和 [COPYRIGHT.txt](COPYRIGHT.txt)。这不是签名验证、OCR、脱敏或所有后端视觉一致保证。
