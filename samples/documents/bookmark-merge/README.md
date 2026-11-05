# 中文书签合并样例

`a.ofd` / `b.ofd` 各两页，含同名首页/明细/轴向/矩形目的地、嵌套目录、页内链接及同ID附件。`merge.json` 显式同时开启书签与附件命名空间，输出按B2/B1/A1/A2/B1/B2排序。

`merged.ofd`、`merged.pdf`、`preview.png` 为实际测试产物。使用仓库已有OFL中文子集字体，许可见OFL.txt及COPYRIGHT.txt；文本和附件为自生成虚构数据，无真实业务或个人资料。

运行 `merge-pages merge.json new.ofd a.ofd b.ofd` 可复现；PDF须明确 `--embed-attachments`。完整命令和限制见 [功能文档](../../../docs/BOOKMARK-MERGE.md)。独立脚本还检查旋转后的跳转坐标，旋转副本按需再生，不永久积累。
