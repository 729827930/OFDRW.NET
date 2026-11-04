# 新建中文文档及附件

`form.ofd/pdf`为两页中文/英文文档，含两个同名附件、真实空文件和中文CSV。
`plan.json`按顺序先注册两个同名条目，再默认替换首个，因此最终保留5条附件记录。
ID由writer统一分配；显示名`../中文明细.csv`仅是标签，不能成为磁盘路径。

```sh
Ofdrw.Cli create-attached-document <许可允许且覆盖标签文字的font.otf> plan.json new.ofd first.bin second.bin third.bin empty.txt 明细.csv
Ofdrw.Cli inspect-attachments new.ofd
Ofdrw.Cli convert-pdf new.ofd new.pdf --embed-attachments
```

样例使用仓库`tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`。
其OFL和来源记录见同目录及根`NOTICE`。数据/源码均自生成、MIT，无真实业务数据、密钥或签名。
默认PDF导出拒绝丢失附件，需显式`--embed-attachments`；隐藏声明并非保密或访问控制。

重放：`scripts/acceptance_writer_attachments.py`，原Java控制为`tests/reference/WriterAttachmentOracle.java`。
已用独立pypdf取回每条附件逐字节核对，验证页面编辑/合并后的保留。
两页原生渲染同后端不受附件影响；不等于全图跨后端验收。
旧视觉失败、NOT_VERIFIED及平台/GUI未验范围不变。未推送部署。
