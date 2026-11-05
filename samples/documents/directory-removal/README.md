# 中文包草稿目录删除样例

`baseline.ofd` 是两页中文表单。`source.ofd` 增加未被正文引用的“废弃资源”子树及“废弃资源2”相邻子树；`updated.ofd` 仅删除前者，后者及全部原正文部件字节保留。`edited.ofd` 旋转第一页，`merged.ofd` 合并编辑结果和原更新文档。PDF与预览由本轮产品生成。

这是低级包操作，不自动修复引用、做资源垃圾收集或脱敏。示例删除的额外目录没有正文引用；不能据此安全删除任意真实文档的资源。

生成：`DraftDirectoryRemovalTests.Workflow`；独立验证：`scripts/acceptance_directory_removal.py`。字体来自[已跟踪OFL样例字体](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)，另见项目[NOTICE](../../../NOTICE)。

[范围与复现](../../../docs/DRAFT-DIRECTORY-REMOVAL.md) · [紧凑证据](../../../docs/verification/increment-240-directory-removal.json)。
