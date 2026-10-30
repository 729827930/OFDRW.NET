# 中文表单中的有界 TIFF 图片

`image.tif` 是项目自生成的3×2RGB测试图，无个人数据。`source.ofd/pdf`
是自动分页表单，`edited` 复制并旋转第一页，`merged` 合并编辑稿和原稿。
`decoded.png`/`preview.png` 可直接查看。本样例不是全页位图PDF，中文文字
仍可提取；字体采用仓库已核许可的重命名CJK子集并保留OFL。

在仓库根目录发布并复现全部九条命令、九个原始哈希：

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/published
python3 scripts/replay_tiff_sample.py --published artifacts/published \
  --dotnet-root /path/to/dotnet --work-dir /tmp/ofdrw-tiff-sample
```

使用SDK10.0.403和Python pypdf，工作目录必须不存在。`replay.json`保存
实际命令和SHA256；单独解码可用 `Ofdrw.Cli decode-tiff image.tif new.png`。
在当前执行环境，每个SDK调用还必须source `/tmp/ofdrw-env42.sh`、显式
`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`并使用已有CLI Home。

仅支持单IFD、未压缩、8位灰度或RGB、chunky/top-left strips及两种字节序。
灰度按规范从线性值转为sRGB；ICC、压缩、多页等明确失败，不静默首帧。
Magick显示路径仍有14个零差失败，不能据此样例声称完整视觉验收。
页眉页脚/Integrity范围保持，复制合并保留原文字而不重新排版或重编号。
范围和独立验证见[本轮说明](../../../docs/INCREMENT-72.md)。

源码和原创图像见根 [MIT LICENSE](../../../LICENSE)，第三方来源见
[NOTICE](../../../NOTICE)。内嵌字体子集源为
`tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`，版权与
SIL OFL1.1见该目录 `COPYRIGHT.txt`、`OFL.txt`；未另复制重复字体。
