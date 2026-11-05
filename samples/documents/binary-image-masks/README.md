# 中文二值图像蒙版

`masked.ofd` 是原始8位RGBA黑白蒙版输入；`bilevel.ofd` 仅把两个蒙版资源换成独立 Pillow 生成的1位灰度PNG。原图、参考像素及原始文件均保留。`rgba-control.ofd` 用预合成的RGBA图片表示同一外观，不含 ImageMask 图元引用。

两页中文文件包含共享模板、页面资源、两层 Composite、透明源图像、两种蒙版、JPEG原图、对象Alpha、裁剪和剪切。`source.pdf`、`merged-actual.ofd/pdf` 和PNG/SVG展示实际转换与旋转/复制/合并。`dimension.ofd`、`soft.ofd`、`substitution.ofd` 是有意无效或不支持的拒绝样例。`validation.json` 保留50次命令、24组零差对照和独立原始像素检查。

中文字体来自已有 Ofdrw Layout CJK OFL衍生字体，见 `OFL.txt`、`COPYRIGHT.txt`；图像与JPEG平坦灰128数据是本项目原创测试材料，与代码MIT分别记录。没有真实业务资料或凭据。

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
python3 scripts/acceptance_document_image_mask.py --published /path/to/published --dotnet-root /workspace/.toolchains/dotnet --assets samples/documents/binary-image-masks --work-dir /tmp/ofdrw-image-mask-fresh
```

需使用已安装的Pillow、pypdf、Cairo及librsvg测试工具；不调用浏览器、不下载内容。只支持[明确范围](../../../docs/DOCUMENT-IMAGE-MASKS.md)，不代表整库视觉通过或Java全面等价。合并保留字节与引用，不代替对所有图片内容的解码验证。
