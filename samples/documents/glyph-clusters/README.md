# 合并字符簇的定位修复样例

`adjacent.ofd/pdf`源文字为`ABCD`，AB映射到“中”、CD映射到“文”；
`DeltaX=12 13 14`、`DeltaY=2 7 9`。正确的两个本地字形原点为(0,14)、(12,16)。
旧版第二字形错误使用第三个源字符的位置(25,23)，已保留在历史失败证据中。
`native-1.png`为修复后的原生第一页；第二行是原有英文/字形批量映射回归。
PDF提取仍返回源英文，不把可见中文字形倒推为源文字。

同目录`control.ofd`是独立构造的普通“中文”对照，位置与字形由FontTools/
上游模型及输出序号算术核对。重放入口为
`scripts/acceptance_glyph_cluster_positions.py`，支持的边界见
[GLYPH-CLUSTER-POSITIONS](../../../docs/GLYPH-CLUSTER-POSITIONS.md)。

自生成样例无业务数据。嵌入字体的OFL、版权及来源在
`tests/Ofdrw.Tests/Fixtures/LayoutFont/{OFL.txt,COPYRIGHT.txt,provenance.json}`，
根`NOTICE`保留来源；源码与自生成数据MIT。不是完整整形或全视觉兼容证明。
未推送、未部署。
