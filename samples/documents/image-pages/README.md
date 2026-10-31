# 图片分页 OFD / PDF 样例

本目录为自生成中文图片、简单颜色/透明图片与其OFD/PDF输出，无个人资料。chinese.png来源本项目已许可plain-text样例渲染，JPEG由它生成，非可搜索文字。代码及自生成载荷MIT；原中文字体许可见tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt及项目NOTICE及docs/inventory/dependency-licenses.json，不重新分发新字体。

在已发布CLI上运行：

```sh
python3 -B scripts/replay_image_page_sample.py --published /absolute/published --dotnet-root /workspace/.toolchains/dotnet --work-dir /absolute/new/sample
```

12命令/12原始输出hash，source6页、edited7页、merged8页；natural保留默认A4/15PPM。原PNG/JPEG编码载荷原字节保存、双轴等比缩小居中，旋转/复制/合并可重放。PNG/JPEG完整解码与预算验证；不支持的输入明确失败。

样例是图片PDF，不是OCR、可搜索中文或完整图像/Java API兼容。原生/Cairo中文PNG及旋转输出零差；Splash原始PNG和JPEG不同解码器零差观察仍有失败，见docs/INCREMENT-84.md。Windows/macOS/GUI点击/PDFUA未验，完整移植未完成。
