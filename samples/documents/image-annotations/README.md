# PNG 图片 Watermark 注释：三页真实样例

`base.ofd` 是本项目自生成的两页中文/图片/矩形注释文档。`corners.png` 是自生成2×3RGBA不对称测试图，无个人内容。正文内嵌已核来源的 OFL CJK 子集，许可随 `FONT-LICENSE.txt` 保存，来源见仓库 `tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json`。新增源码为项目 MIT；字体另遵 OFL。

`source.ofd` 经 `add-plan.json` 增加两个单 PNG `Watermark` 注释，含真实透明像素/整体透明度和直角朝向。`edited.ofd` 再经 `edit-plan.json` 旋转、复制、移动和裁剪为三页；`edited.pdf` 为真实静态展平 PDF，正文可搜索；`preview.png` 来自第一页面独立 Cairo 渲染。PDF 不含交互批注或 OCR，不代表签章。删页/裁剪/隐藏不构成脱敏，未引用资源可仍保留。

从仓库根目录执行，输出放入新的临时目录。需要 .NET10 SDK；`pdftocairo` 仅用于独立测试，成品运行不依赖它。

```sh
mkdir -p artifacts/image-annotation-demo
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-annots samples/documents/image-annotations/add-plan.json artifacts/image-annotation-demo/source.ofd samples/documents/image-annotations/base.ofd samples/documents/image-annotations/corners.png
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect-annots artifacts/image-annotation-demo/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-ofd samples/documents/image-annotations/edit-plan.json artifacts/image-annotation-demo/edited.ofd artifacts/image-annotation-demo/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/image-annotation-demo/edited.ofd artifacts/image-annotation-demo/edited.pdf --flatten-annotations
dotnet run --project samples/Ofdrw.Cli -c Release -- render artifacts/image-annotation-demo/edited.ofd 1 320 400 artifacts/image-annotation-demo/native.png
```

命令生成的 source/edited OFD 和 PDF 与本目录文件字节相同，详见 `manifest.json`。默认保护已有目标，重复运行须使用新输出目录，失败返回非零；不加 `--flatten-annotations` 转换带注释文件会明确失败。

当前仅支持单 PNG ImageObject Watermark、0/90/180/270朝向及单矩形局部视口，不支持 JPEG/任意旋转/通用多对象外观/Text/Stamp/签章。旧 Path-only 读取 API 遇此混合文件明确拒绝；使用 `GetAnnotationAppearances`。字体复杂整形及其余模块尚未完整移植。

**功能测试通过，完整视觉检查未通过。** 新流程 Native/Cairo 全缓冲误差≤1；Splash 在图像边缘/内部像素边界出现单像素偏移，最大通道误差128/160/192超过原容差1，保留 `visualPassed:false`。独立原始 PDF 也复现该边界贡献，不能据此宣布全兼容。宽版富文本 Splash、额外原生 TTF、旧 Cairo 注释误差2和 Java AWT 非零原点差异仍记录为失败。Debian13 linux-x64已运行；Windows/macOS/GUI/PDFUA未验。详见 [第二十二批证据](../../../docs/INCREMENT-22.md)。
