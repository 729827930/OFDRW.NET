# 中文双文档的分目录 XML 提交

虚构双文档包，各两页。`source.ofd` 是原始输入；`updated.ofd` 仅修改 First 文档两页的 Size=5 和 DeltaX=5 5 5，根标题和 Second 文档全部原字节保留。测试时 Second 留有未提交的非法 DTD 模型，根标题也待提交；这些缓存内容不会进入输出。

`updated.pdf`、`preview.png` 是真实输出；`edited.ofd` 是第一份文档第一页旋转90度后的文档，`merged.ofd/pdf` 合并该编辑结果和未变第二份文档。资源/字体全部来自仓库测试素材，没有真实业务或个人信息。

字体许可：[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、[来源](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)。

测试 `XmlDirectoryFlushTests.Workflow` 可以重建文件；[功能与命令](../../../docs/DIRECTORY-XML-FLUSH.md)、[实际证据](../../../docs/verification/increment-229-directory-flush.json)。仅原始XML子树缓存提交，不自动修复字号相关排版/引用，不是完整容器等价或脱敏。旧视觉失败与未验边界保持。
