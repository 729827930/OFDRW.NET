# 16位无符号灰度 TIFF

后续247已支持chunky GrayAlpha8，见[最新范围](TIFF-GRAY-ALPHA.md)；下述历史记录和原失败保留，Gray16透明仍不支持。

纯.NET解码器现在接受经典TIFF的 `PhotometricInterpretation=0/1`、`SamplesPerPixel=1`、`BitsPerSample=16`、无符号全量程样本。用于灰度扫描件的图片导入、OFD内图片显示、PDF/SVG转换及编辑合并。不是完整TIFF或完整上游模块等价。

## 实际语义

- 支持大小端、条带、raw/PackBits/LZW/Deflate8/32946、Orientation1..8，以及显式多页 `--expand-tiff-pages`。不支持单分量平面布局2，沿现有拒绝保持。
- Predictor2仅在LZW/Deflate下接受；按完整16位样本模65536累加，逐行/条带复位，不能按两个独立字节累加。行尺寸和原始条带长度按2字节计算。
- 延续既有灰度策略：原样本是线性强度，MinIsWhite先用65535减去原值；然后按IEC sRGB转移函数并四舍五入到RGBA8，alpha固定255。255个预计算整数阈值使运行时无需浮点幂函数，**不会先丢掉低8位**。
- `Decode`返回RGBA8显示结果；`convert-images`归一化为PNG8。因此不是16位无损输出、医学诊断保真或ICC色彩管理。原始OFD中的TIFF资源及编辑复制仍按已有包语义保留。
- signed/float、RGB16/RGBA16、灰度alpha、ICC/TransferFunction、tiles/BigTIFF等保持明确拒绝，不静默丢额外通道或猜测色彩配置。
- byte/pixel/work/strip/page预算不放宽。新增整数查找和16位读取提前计费；压缩缓冲、预测和方向额外工作照常计费。大图可能先触及工作上限，不能假称像素上限内所有组合都保证接受。

## 使用与复现

```sh
Ofdrw.Cli convert-images scan.ofd scan16.tif --page 210 297 --ppm 4
Ofdrw.Cli convert-images pages.ofd scan16-multipage.tif --expand-tiff-pages
Ofdrw.Cli convert-pdf pages.ofd pages.pdf
```

SDK环境按[交接SETUP](handoff/SETUP.md)，原机器继续env42、既有CLI Home及禁证书生成。所有测试输出使用新的私有目录：

```sh
OFDRW_TEST_ASSET_DIR=/absolute/new-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /absolute/results.xml --class Gray16TiffTests
python3 scripts/acceptance.py --work-dir /absolute/new-acceptance
python3 scripts/acceptance_gray16_tiff.py --published /absolute/new-acceptance/published --assets /absolute/new-acceptance/assets --work-dir /absolute/new-reference --dotnet-root /absolute/dotnet
python3 tests/reference/generate_gray16_tiff.py --output /absolute/new-fixtures
```

独立参考脚本保留全部比较，发现参考拒绝/严格差异会exit1；请分别读取 `productPassed`、`allReferenceComparisonsPassed` 和 `referenceFailures`，不能把exit1改成“全部通过”。

## 依据和边界

固定Java上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-reader/.../ResourceManage.java:getImage` 将普通图片交给ImageIO。本实现是有界纯.NET替代，不承诺与各版本Java解码器所有拒绝/舍入行为相同。[LibTIFF字段和覆盖说明](https://libtiff.gitlab.io/libtiff/specification/coverage.html)是参考入口；16位子集不是该页面列举的Baseline Gray4/8整体等价。

验证使用独立libTIFF原始16位样本、Python浮点公式、Pillow与Java ImageIO分开比较；65536个灰度值均独立核对。中文多页OFD的原生/PDF/SVG、旋转和合并以独立PNG正文图片控制验证，PDF原始RGB流与中文文字亦检查。FontTools/Pillow/libTIFF/Java/pypdf/RSVG/Cairo只是测试工具，不是产品运行依赖。

原始样本参考使用系统libTIFF4.7.0；Pillow12.3.0所链接的libTIFF是4.7.1，两者分开记录。

已测Pillow12.3.0有8份大端MinIsWhite输入打不开，其余36份直接RGBA原零差失败max255；`gray16_pillow_diagnostic.py`实际验证这些公开转换精确符合整数夹值0..255模型（不是Pillow源码证明或所有版本结论）；已测Java版本拒绝22份16位Predictor2输入。保留原输入、错误和零容差结果，不通过换编码使原失败消失。支持范围由独立libTIFF样本与明确转移公式验证，不泛化这些参考限制到所有版本。

[中文样例](../samples/documents/gray16-tiff/README.md) · [紧凑证据](verification/increment-242-gray16-tiff.json)。旧77 PDF字节不等、其他视觉失败、NOT_VERIFIED及平台/冷启动/CI未验均保持。
