# 多段定位中文文字批注样例

`source.ofd` 两页中文正文，各有一个同字体/样式、三个显式 TextCode 的文字外观；第二页含透明 PageBlock 包装。`control.ofd` 是逐段普通正文对象控制。`edited.ofd` 等比放大第一页并旋转第二页；`merged.ofd` 是四页合并结果。PDF为显式扁平化，PNG/SVG为第一页预览。

生成：`MultiCodeAnnotationTests.Fixtures`，运行独立测试程序时设置 `OFDRW_TEST_ASSET_DIR` 保存样例。独立对照命令见 [功能范围](../../../docs/MULTI-CODE-TEXT-ANNOTATIONS.md)及脚本 `scripts/acceptance_multi_code_annotations.py`。

支持2..32段、总4096 UTF16单位、显式基线/DeltaX、同字体样式；无自动排版/混合样式/复杂整形。旧高层 AddText/UpdateText仍单段，多段 UpdateText拒绝。不是完整批注或Java等价。

内嵌字体来自仓库 [OFL字体许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)，另见 [NOTICE](../../../NOTICE)。仅生成的测试内容，无用户业务数据。

本轮原Cairo678/max116、RSVG2/max1失败已冻结在[PreFix](../../../tests/Ofdrw.Tests/Fixtures/MultiCodeAnnotations/PreFix/README.md)。修复后本样例24同后端零差；不是所有视觉失败已解决。旧77 PDF原字节差异继续保留。
