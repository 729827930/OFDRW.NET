# 透明 RGB TIFF

后续247已支持chunky GrayAlpha8，见[最新范围](TIFF-GRAY-ALPHA.md)；下述历史记录和原失败保留，Gray16透明仍不支持。

现有纯.NET TIFF 管线支持经典 TIFF 的 **RGB8＋一个非预乘 alpha**：`PhotometricInterpretation=2`、`SamplesPerPixel=4`、四个 `BitsPerSample=8`、一个 SHORT `ExtraSamples=2`。颜色码值和 alpha 原样保留，包括 alpha=0 时的隐藏 RGB；不猜测预乘关系，不做除 alpha 的舍入。

适用于 `TiffDecoder.Decode`、显式 `DecodeDocument`、Writer/Flow/Canvas 的现有 TIFF 图片入口、`convert-images`，以及 OFD 内 TIFF 的原生预览、SVG/PDF、编辑合并。没有新引入平台图像库或产品NuGet依赖。

- 大小端、交错/四分量平面条带；raw、PackBits、LZW、zlib Deflate（8/32946）。LZW/Deflate 的水平预测按4字节交错间距或单平面间距恢复，逐行/条带复位。
- Orientation 1..8 沿已有完整 RGBA 置换处理；第四平面不会被旧的固定255填充覆盖。重复页/编辑/合并保留透明资源。
- 多页仍须明确 `--expand-tiff-pages`；坏尾页整份拒绝。单IFD接口不悄悄只取第一页。
- **仍不支持**关联/预乘 alpha（ExtraSamples=1）、未指定第四通道（0/缺失）、多个额外通道、灰度＋alpha、16位RGBA、TIFF ICC、tiles、BigTIFF及任意TIFF子集。已有未知语义拒绝保持。
- 原始 byte/pixel/work/strip/IFD 预算不放宽。条带数和行长度包含第四分量；在分配/解码前检查，预测和方向额外工作继续计费。默认单图4M像素、64Mi工作单位，调用方/入口可能有更小预算。

## 使用

```bash
Ofdrw.Cli convert-images output.ofd rgba.tif --page 210 297 --ppm 4
Ofdrw.Cli convert-images pages.ofd rgba-multipage.tif --expand-tiff-pages
Ofdrw.Cli convert-pdf output.ofd output.pdf
```

输出须不存在；PNG转码保留解码后的RGBA，不保留TIFF原编码/所有元数据。不是OCR、色彩管理或完整上游转换等价。

## 依据与验证

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-converter/.../PdfboxMaker.java` 调用 `ofdrw-reader/.../ResourceManage.java` 的 `getImage`，普通图片由 Java ImageIO 读取；本产品以纯.NET有界解码替代这一运行依赖。[LibTIFF字段说明](https://libtiff.gitlab.io/libtiff/functions/TIFFGetField.html)将ExtraSamples作为数量和类型数组；当前只接受明确的单个非关联alpha，Pillow/libTIFF和JDK实际解码另作独立对照。

```bash
# 先按handoff/SETUP.md配置SDK；原环境必须env42、既有Home和禁证书生成。
OFDRW_TEST_ASSET_DIR=/tmp/rgba-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/rgba-tests.xml --class RgbaTiffTests
python3 scripts/acceptance.py --work-dir /tmp/rgba-acceptance
python3 scripts/acceptance_rgba_tiff.py --published /tmp/rgba-acceptance/published --assets /tmp/rgba-acceptance/assets --work-dir /tmp/rgba-independent --dotnet-root /actual/dotnet/root
python3 tests/reference/generate_rgba_tiff.py --output /tmp/fresh-rgba-fixtures
```

所有输出目录必须是新路径。验证工具Pillow/libTIFF、pypdf、Java、RSVG/Cairo不是产品依赖。新对照不覆盖或抹去旧灰度TIFF、PackBits、JPEG、GIF、LittleCMS等严格失败；同后端零差不等于跨后端一致。[中文样例](../samples/documents/rgba-tiff/README.md)、[紧凑证据](verification/increment-239-rgba-tiff.json)。
