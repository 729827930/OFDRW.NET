# 显式图片替代资源选择

带 `ImageObject.Substitution` 的 OFD 现在可以显式选择原图或替代图来输出 PDF、静态 SVG 和原生预览。替代图通常用于不同分辨率的输出；本项目不猜测分辨率、用途或哪张图更好。默认仍拒绝该声明，原 API 不静默改变输出。

```csharp
var pdf = PdfExporter.BuildWithOptions(reader,
    new PdfExportOptions { ImageSources = ImageSourceMode.PreferSubstitution });
var svg = SvgPageExporter.Build(reader, 1,
    new SvgPageOptions { ImageSources = ImageSourceMode.Primary });
var rgb = PageRasterizer.RenderWithOptions(reader, 1, 800, 600,
    new PageRasterOptions { ImageSources = ImageSourceMode.PreferSubstitution });
```

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf --image-source substitution
Ofdrw.Cli export-svg source.ofd 1 2 new.svg --image-source primary
Ofdrw.Cli render source.ofd 1 800 600 new.png --image-source substitution
```

`Primary`始终选择ResourceID；`PreferSubstitution`仅在没有Substitution声明时使用ResourceID。有声明却缺失、损坏、不支持或超过预算时直接失败，不退回原图。非法ID即使未选中也拒绝。选择后继续使用原几何、CTM、裁剪、透明度及既有解码/缓存/工作预算，不按源像素数改版面。

支持正文、PageBlock、模板及现有有界Composite中的图片，作用域规则不变。Composite仍预检整个依赖闭包，两种资源声明都必须在定义作用域可见且不被实例作用域遮蔽；不是所有模式都跳过未选资源的结构检查。普通正文显式Primary不解码未选图片。

二值ImageMask不自动缩放或替换，必须匹配实际选中图像的像素尺寸。不同尺寸的高分辨率替代图带旧尺寸蒙版会拒绝。图片批注外观的Substitution仍未开放；HTML和其他图片导出入口尚未提供新选项。并非通用印刷色彩策略或完整Java转换等价。

编辑/复制/旋转/合并保持两个引用及其二进制载荷，并正确重映射资源ID。单host `ReplaceImage` 在存在Substitution时明确拒绝，避免无意保留与新原图不对应的旧替代图；共享资源声明替换仍按既有显式资源选择工作。这不是删除、脱敏或签名保留功能。

## 上游依据与验证

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/src/main/java/org/ofdrw/core/image/CT_Image.java` 明确定义Substitution为可替换图像资源、ImageMask为与图像同尺寸的二值图。本轮把现有Core属性接入实际输出和引用重映射，不宣称复刻所有Java渲染器策略。

遵守[环境设置](handoff/SETUP.md)，原环境env42和已有Home/禁证书生成，新机器用dev-env：

```sh
OFDRW_TEST_ASSET_DIR=/tmp/ofdrw-alt-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/alt-tests.xml --class ImageSubstitutionTests
dotnet publish samples/Ofdrw.Cli -c Release --no-restore -o /tmp/ofdrw-alt-published
python3 scripts/acceptance_image_substitution.py --published /tmp/ofdrw-alt-published --assets /tmp/ofdrw-alt-assets --work-dir /tmp/ofdrw-alt-reference --dotnet-root "$DOTNET_ROOT"
```

DOTNET_ROOT应为实际安装根目录；原环境为`/workspace/.toolchains/dotnet`，env42本身不设置此变量。输出路径应未存在。独立探针用原始XML构建选择控制，并用pypdf核对文字/实际RGB/透明蒙版，用Pillow及RSVG/Cairo逐字节比同后端控制；这些为测试工具，不是产品运行依赖。不是第二AI审查或跨平台验收。

[中文样例](../samples/documents/image-substitution/README.md) · [完整记录](verification/increment-235-image-substitution.json)。LittleCMS原10项失败及其他历史失败继承，本轮不修改、不重跑其无变化隔离实验。
