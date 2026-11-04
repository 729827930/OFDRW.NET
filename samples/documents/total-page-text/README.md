# 中文总页数表单

`form.json/ofd/pdf`为14页、41条正文数据并重复表头的真实样例。
页眉是`中文表单 {pages}`，页脚是`页 {page}/{pages}`；最终分别生成真实页码和总页数。
`native-1.png`为原生渲染第一页。

```sh
Ofdrw.Cli layout-table form.json new.ofd <明确许可且覆盖这些文字的font.otf>
Ofdrw.Cli convert-pdf new.ofd new.pdf
```

样例字体来自仓库`tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`，
OFL及来源见同目录与根`NOTICE`。源码/生成数据为MIT，无真实业务资料或签名。

总页数模式的页眉页脚在Background模板中；直接宿主页源文字提取不包含模板，须显式展开。
编辑、旋转、复制及合并保留原字面数字，不自动重编号。
最终文字放不下会拒绝，不缩小字体或重排正文。`{{pages}}`仍是字面值。

重放入口：`scripts/acceptance_total_page_text.py`，独立几何参考为FontTools普通页前缀。
原生4组和PDF两个后端8组同控制对照零差，仅证明这些样例，不代替旧全库视觉验收。
旧视觉失败、NOT_VERIFIED及跨平台/GUI未验范围保持。未推送部署。
