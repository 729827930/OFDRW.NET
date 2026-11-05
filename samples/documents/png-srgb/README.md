# 带标准 sRGB 元数据的 PNG 表单

自生成两页中文表单含图片、模板、裁剪、透明度和图片注释。
`source.ofd`中的PNG带显式sRGB及标准gAMA/cHRM；`control.ofd`保留相同像素、
不带这三个色彩块。`merged-actual.ofd`是实际CLI编辑/合并的5页结果。

```sh
Ofdrw.Cli convert-images new.ofd rgba8.png
Ofdrw.Cli convert-pdf source.ofd new.pdf --flatten-annotations
Ofdrw.Cli export-svg source.ofd 1 2 new.svg --flatten-annotations
Ofdrw.Cli render source.ofd 1 160 120 new.png
```

目标必须不存在。默认导入保存原始PNG字节；显式`--normalize-png`保留RGBA8
样本值并去除源元数据。不代表ICC转换、打印机色域/渲染意图处理或完整色彩管理。
`empty-srgb.png`为非法空sRGB块的回归输入，当前必须拒绝。

本轮20组Pillow/JDK元数据前后对照及30组Native/RSVG/Cairo同后端页面对照均零差。
旧PNG、JPEG、SVG等严格视觉失败未改判。详见
[PNG-SRGB](../../../docs/PNG-SRGB.md)。

数据自生成，无业务资料；代码/生成数据MIT，嵌入字体单独适用
[OFL.txt](OFL.txt)及[COPYRIGHT.txt](COPYRIGHT.txt)。
