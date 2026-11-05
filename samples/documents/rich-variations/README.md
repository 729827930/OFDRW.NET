# 中文异体字富文本表单

`source.ofd`/`source.pdf` 是五页自生成表单：不同字号颜色、下划线、盒式段落、带重复表头的表格及定位富文本。`preview.png` 为第一页。`lines.json` 记录本次布局，`wrapping.json` 是独立 FontTools 换行核对用例。

异体字测试字体是仓库作者自制矩形字形，仅用于区分字形选择/位置，**不是真实汉字字体或IVD注册证明**。中文表头来自已有测试专用 OFL 子集，保留 [OFL.txt](OFL.txt)、[COPYRIGHT.txt](COPYRIGHT.txt)。无私人数据。源代码和自制测试字形使用仓库 MIT 许可。

```sh
# 在仓库根目录，按 HANDOFF.md 配置环境并发布 CLI 后：
Ofdrw.Cli layout-rich samples/documents/rich-variations/plan.json new.ofd \
  tests/Ofdrw.Tests/Fixtures/VariationCmap/variation.ttf
```

该CLI计划演示显式富文本和定位，不包含表格JSON语法。完整五页表单由 [RichVariationTests](../../../tests/Ofdrw.Tests/RichVariationTests.cs) 生成；[独立核验](../../../scripts/acceptance_rich_variations.py)可重建单字形控制、旋转和合并检查，无需保留永久展开副本。
