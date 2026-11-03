# 对象顺序样例

两页自生成中文 OFD/PDF，正文红蓝矩形重叠，包含嵌套图文、内部链接、导航、附件和
被动业务 XML。`before` 的蓝矩形在上；`after` 的红矩形在上。第一页面的源文字及
PDF 提取顺序由“中文测试 / OFD 中文”变为“OFD 中文 / 中文测试”，字面内容和位置
不重复、不移动，第二页“中文”不变。

`reverse.json` 用于 `before.ofd`，不能套用到任意文档 ID。
命令及支持边界见 [正文顺序编辑](../../../docs/OBJECT-ORDER-EDITING.md)。
可用 `create-order-sample new.ofd caller-licensed-CJK-font.otf` 重新生成；所用字体为
仓库的 `tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf`，
其 OFL 与版权见该目录真实许可文件。源码 MIT 不替代字体许可。

文件只在本地保存，目前未推送；PDF 可搜索文字不是 PDF/UA 或几何阅读顺序保证。
