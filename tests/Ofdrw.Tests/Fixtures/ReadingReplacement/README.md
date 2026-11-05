# 原始边界拒绝样例

初次243展示文件：38mm宽单元格、X=18，反向阅读且垂直字形时更换为`Wi中A文`会越出原边界。原输入保留，期望仍是拒绝。最终展示改为48mm单元格、X=24；这不是放宽边界规则。

输入含自生成中文和项目OFL子集字体，见[OFL](../LayoutFont/OFL.txt)及仓库NOTICE。原失败详情见[243证据](../../../../docs/verification/increment-243-reading-replacement.json)。
