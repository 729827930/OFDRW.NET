# 中文矩形页内跳转样例

自生成，无个人数据。source 为2页，edited 为复制与90/270度旋转后的3页，merged 为合并后的5页。包含 FitR 书签/大纲、正文及复用模板的 CLICK、矩形注释和一个中文 UTF-8 附件。PDF 显式展平已支持的注释并嵌入附件，仍是矢量文字/图形；这不代表通用注释或签章支持。preview.png 是第一页原生渲染。

FitR 的 Left/Top/Right/Bottom 是目标页毫米坐标，缺省轴为0。正面积矩形必须全部落在实际页面区域内，部分裁剪、剪切及退化矩形拒绝。PDF /FitR 是页面区域适配，查看器可能因为窗口宽高比显示更多内容；本轮未验证 GUI 点击。独立 pypdf 已检查目标数组、命中区域到目标关联和附件字节；不表示全库视觉验收通过。

从仓库根目录，先按根 README 构建、运行测试并发布 CLI，再在全新的工作目录运行：

```sh
python3 scripts/replay_rectangle_sample.py --published /absolute/published --dotnet-root /absolute/dotnet-runtime-root --work-dir /absolute/new-work
```

脚本实际运行 replay.json 的9条 CLI 命令，并比较9个输出的原始 SHA256。中间 base.ofd/second.ofd 可由命令重建，无需单独跟踪；6个代表性 OFD/PDF 及预览保存在本目录。不能把删除页面、裁剪或删附件引用当脱敏。

这些文件沿用项目 MIT；内嵌的 OfdrwLayoutCJK-Regular.otf 是 tests/Ofdrw.Tests/Fixtures/LayoutFont 中已核实的 SIL OFL 1.1 测试字体，来源、修改说明及许可证保留在该目录及 THIRD-PARTY-NOTICES.md。未复制系统字体，未采用自动字体替代。详见 docs/INCREMENT-67.md。
