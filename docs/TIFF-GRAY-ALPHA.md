# 灰度透明 TIFF 导入与显示

纯.NET解码器支持经典TIFF `PhotometricInterpretation=0/1`、`SamplesPerPixel=2`、两个8位无符号样本、单个 `ExtraSamples=2`、chunky存储的灰度加非关联透明度。黑白解释只作用于灰度，alpha原样保留；灰度沿用既有线性强度到sRGB8的规则，包括alpha为0时的隐藏灰度。没有预乘猜测、除alpha或静默丢通道。

支持既有raw、逐行PackBits、LZW、Deflate、水平预测和8种方向，接入TiffDecoder、Writer图片注册、OFD原生/PDF/SVG及编辑合并。分平面灰度、16位透明、关联alpha、缺失/未知/多个额外通道、ICC、tiles及BigTIFF仍拒绝。DecodeDocument使用同一解码器，但本轮没有新增多页灰度透明文件的独立验收；不扩称完整TIFF或上游等价。

固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的`ofdrw-reader/.../ResourceManage.java:getImage`将普通图片交给ImageIO；本实现补齐纯.NET图片后端的有界能力，不复制Java运行依赖。[LibTIFF字段文档](https://libtiff.gitlab.io/libtiff/functions/TIFFGetField.html)将ExtraSamples定义为数量及类型数组，本实现严格要求一个非关联alpha。

39个自生成样本以独立libTIFF读取原始两通道，逐字节确认后再用Python sRGB公式和独立方向映射产生RGBA对照。Pillow直接RGBA比较另行保留：解码失败或原始灰度码值与线性转换后的显示值不同，不能称所有参考比较通过。中文两页源文件、旋转和合并检查PDF的RGB/SMask原流与文字，Native/RSVG/Cairo以独立PNG控制作同后端零差比较。外部工具仅用于测试，产品运行仅依赖.NET。

```sh
# 先按HANDOFF配置SDK环境，原工作区用env42、已有Home，禁证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-gray-alpha-acceptance
python3 scripts/acceptance_gray_alpha_tiff.py \
 --published /tmp/ofdrw-gray-alpha-acceptance/published \
 --assets /tmp/ofdrw-gray-alpha-acceptance/assets \
 --work-dir /tmp/ofdrw-gray-alpha-reference --dotnet-root /absolute/path/to/dotnet-sdk
# 探针仍以exit1保留Pillow直接比较失败；functionalPassed是独立公式和产品流程的单独判定。
```

[样例](../samples/documents/gray-alpha-tiff/README.md) · [实际验证](verification/increment-247-gray-alpha-tiff.json)。所有既有视觉失败、旧77PDF字节差异、签名NOT_VERIFIED及冷启动/HTML/CI/跨平台未验边界保持。
