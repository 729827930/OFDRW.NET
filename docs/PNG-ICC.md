# PNG 内嵌 RGB ICC 配置

`PngImage.Decode` 现在读取 PNG 的 `iCCP`，复用纯 .NET `IccRgbProfile`，将受支持的输入颜色转换到 sRGB。以往所有带 iCCP 的 PNG 均拒绝。本实现用于带颜色配置的图标/照片导入及 OFD 图片显示，不是完整色彩管理引擎。

支持 RGB/RGBA 8位、索引色1/2/4/8位，以及其 Adam7 变体。配置仅限 ICC v2/v4、RGB输入/显示类、D50 XYZ、矩阵/TRC，并要求配置声明相对色度意图1。先判断源样本透明键/索引透明度，再转换RGB，alpha不变。图像仍受现有4M像素/32MiB输入上限约束。

压缩配置限制为1MiB+64KiB，解压配置132字节至1MiB，严格校验单一zlib流的长度、Adler校验和及结束位置；拒绝尾随/拼接流。独立DEFLATE工作计费上限64Mi，不能以ICC头长度隐瞒额外输出。关键词和chunk顺序/重复/CRC均检查。仅读取配置，不访问外部文件或网络。

已接受的ICC优先于结构有效的gAMA/cHRM，不将fallback再转换一次；iCCP与sRGB冲突拒绝。没有ICC时，原先仅显式sRGB和规范伴随值的策略保持。依据 [PNG3 2025-06-24 §11.3.2.3](https://www.w3.org/TR/2025/REC-png-3-20250624/#11iCCP) 的配置封装、RGB类型关联及颜色元数据优先级。固定Java上游 `ofdrw-converter/.../PdfboxMaker.java` 的图片路径使用ImageIO；本实现为纯.NET有界替代，不声明Java完整CMM等价。

仍拒绝灰度ICC、16位ICC、LUT/CMYK/HDR/校准配置、其他渲染意图和APNG。无黑点补偿、感知/饱和度/绝对色度、通用ICC输出或跨平台色彩一致保证。原无ICC的16位支持保持。

默认 `convert-images` 保留输入PNG原字节；`--normalize-png` 将转换后的样本写为无ICC的PNG，防止后续再次应用。读取、原生渲染、SVG、PDF、Canvas和编辑合并复用同一解码器。PDF输出转换后的DeviceRGB和独立透明蒙版，不嵌入原ICC。

## 验证和复现

先遵守 [环境设置](handoff/SETUP.md)；原管理环境使用env42和既有Home，新机器使用仓库dev-env，禁生成证书。运行：

```sh
OFDRW_TEST_ASSET_DIR=/tmp/ofdrw-icc-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/icc-tests.xml --class PngIccTests
dotnet publish samples/Ofdrw.Cli -c Release --no-restore -o /tmp/ofdrw-icc-published
python3 scripts/acceptance_png_icc.py --published /tmp/ofdrw-icc-published --assets /tmp/ofdrw-icc-assets --work-dir /tmp/ofdrw-icc-reference --dotnet-root "$DOTNET_ROOT"
```

`DOTNET_ROOT`需显式设为实际SDK/运行时安装根目录；原环境为`/workspace/.toolchains/dotnet`，env42本身不设置该变量。目标目录应选未存在的私有临时路径。独立探针需要Pillow/LittleCMS、pypdf、既有SVG参考依赖和pdftocairo；它们不属于产品运行依赖。无浏览器/网络调用。原始LittleCMS严格零差结果单独记录，不把同后端一致等同跨后端一致。

[中文样例](../samples/documents/png-icc/README.md) · [本轮原始判定](verification/increment-234-png-icc.json)。完整移植和整库视觉验收仍未完成。
