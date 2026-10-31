# 中文初始视图样例（4 / 5 / 9 页）

`view.json` 给自生成中文表单设置双列靠左、文档标题、界面提示及适宽缩放；`edit.json` 复制并旋转第二页，再合并成九页。PDF Catalog 包含真实 PageLayout、PageMode、ViewerPreferences 和指向首实际页的 OpenAction 目标数组。原生 PNG 使用显式尺寸，不套用 GUI 缩放。

在仓库根目录使用已有 .NET 10 SDK：

```sh
# 本执行容器还须 source /tmp/ofdrw-env42.sh，保持已有 CLI Home。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-published
python3 scripts/replay_view_sample.py --published /tmp/ofdrw-published --dotnet-root "$DOTNET_ROOT" --work-dir /tmp/ofdrw-view-replay
```

输出目录必须全新；Python 验证需 Pillow、pypdf，产品运行不依赖它们或 Java。`replay.json` 列出九条实际 CLI 命令和九个输出原字节 SHA256。源基底为相邻 `../permissions/source.ofd`，不可遗漏。用发布的 `Ofdrw.Cli inspect-view source.ofd` 可查看原 XML 与有效值；`edit-view {plan.json} {new.ofd} {input.ofd}` 中 `{"viewPreferences":null}` 显式清除 UI 提示，不会清除权限声明。

GUI 是否采用这些提示未实测。UseOutlines 请求侧栏，但本小样没有新造大纲。不是界面强制、DRM、打印计数或权限执行。源码文档的所有受限 Permissions/有效期仍拒绝编辑和转换；带签输入拒绝。

PDF 支持六个布局、None/FullScreen/UseOutlines/UseThumbs/原 OFD 拼写 UseAttatchs（转为 PDF UseAttachments），以及默认/适宽/适高/0.01..64 倍率。UseCustomTags、UseLayers、UseBookmarks 和 FitRect 无已核等价表达，PDF 明确 Unsupported。多个源的视图声明必须都缺省，或都存在且有效值相同；不同或缺省/存在混合时，合并、页导入和多文档 PDF 拒绝，需先明确清除或对齐源声明。

样例、计划及图片由本项目生成，沿仓库 MIT；内嵌 CJK 字体使用 [OFL 许可](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)，实际 Apache 来源的字体集合代码许可/NOTICE 单独保留，见仓库 NOTICE。无个人数据或商业字体。

仅 Debian Linux x64 / SDK10.0.403 / runtime10.0.14 实测。Windows/macOS、GUI、PDF/UA、复杂整形、签章和整库等价未验。原 TIFF/GIF/Splash 等失败与原容差保留。
