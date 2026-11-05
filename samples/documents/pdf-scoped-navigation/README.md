# 中文多文档PDF导航样例

`multi.ofd`是自生成的两文档、每文档两页中文表单，两组首页/明细/横向/纵向/范围书签同名，目录和页内链接分属各自文档。`a.ofd/b.ofd`为两个单独对照。无真实业务资料。

`multi.pdf`使用显式NamespaceBookmarks导出整包；`selected.pdf`只导出第二文档，页面顺序2,1,2。命名目的地分别用doc1/和doc2/前缀，源标题不改。原默认导出multi.ofd仍拒绝同名冲突，原输入和实际拒绝记录已保留。

字体来自仓库OFL中文子集，许可见OFL.txt/COPYRIGHT.txt。[复现步骤与边界](../../../docs/PDF-SCOPED-NAVIGATION.md)、[独立记录](../../../docs/verification/increment-223-pdf-scoped-navigation.json)。测试类还能再生长Unicode名、合并及旋转样例，不永久保存重复完整工作树。
